using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using HeBtcd.EditorSimulator.Core;

namespace HeBtcd.EditorSimulator.CoreE2E
{
    public static class Program
    {
        static int _checks;

        public static int Main(string[] args)
        {
            string emitDir = null;
            if (args.Length == 2 && args[0] == "--emit-walk")
            {
                emitDir = args[1];
                if (string.IsNullOrWhiteSpace(emitDir))
                {
                    Console.Error.WriteLine("core-e2e: --emit-walk requires a non-empty directory");
                    return 2;
                }
            }
            else if (args.Length != 0)
            {
                Console.Error.WriteLine("core-e2e: usage: CoreE2E [--emit-walk <directory>]");
                return 2;
            }

            try
            {
                RunCanonicalJsonContract();
                RunProtocolContract();
                RunGateMathContract();
                RunInteractionContract();
                RunChannelLogContract();
                RunWalkTickContract();
                if (emitDir != null)
                {
                    EmitWalkthrough(emitDir);
                    Console.WriteLine("core-e2e: emitted deterministic walkthrough");
                }
                Console.WriteLine("core-e2e: ok checks=" + _checks);
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("core-e2e: fail: " + ex.Message);
                return 1;
            }
        }

        static void Check(bool condition, string name)
        {
            _checks++;
            if (!condition) throw new InvalidOperationException(name);
        }

        static void Equal<T>(T expected, T actual, string name)
        {
            _checks++;
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
                throw new InvalidOperationException(name + " expected=" + expected + " actual=" + actual);
        }

        static void RunCanonicalJsonContract()
        {
            var value = CanonicalJson.Parse("{\"z\":1,\"a\":-0,\"s\":\"x\\n\"}");
            Equal("{\"a\":0,\"s\":\"x\\n\",\"z\":1}", CanonicalJson.Write(value), "canonical object ordering and negative zero");

            var array = CanonicalJson.Parse("[true,null,-0.0,1.5]");
            Equal("[true,null,0,1.5]", CanonicalJson.Write(array), "canonical array numbers");

            Check(!CanonicalJson.TryParse("{\"a\":1,\"a\":2}", out _, out var duplicateError), "duplicate keys rejected");
            Equal("duplicate_key", duplicateError.Code, "duplicate key code");
            Check(!CanonicalJson.TryParse("{\"a\":01}", out _, out var zeroError), "leading zero rejected");
            Equal("leading_zero", zeroError.Code, "leading zero code");
            Check(!CanonicalJson.TryParse("{\"a\":1e9999}", out _, out var overflowError), "number overflow rejected");
            Equal("number_overflow", overflowError.Code, "number overflow code");

            var built = new JsonObjectBuilder()
                .Set("b", JsonValue.FromDouble(-0.0))
                .Set("a", JsonValue.FromArray(new[] { JsonValue.FromString("x"), JsonValue.Null }))
                .Build();
            Equal("{\"a\":[\"x\",null],\"b\":0}", built.ToCanonicalJson(), "builder canonical output");
        }

        static void RunProtocolContract()
        {
            var cases = new[]
            {
                Tuple.Create("{\"op\":\"find\"}", RequestOp.Find),
                Tuple.Create("{\"op\":\"items\",\"at\":\"0\"}", RequestOp.Items),
                Tuple.Create("{\"op\":\"scroll\",\"at\":\"0\",\"index\":2}", RequestOp.Scroll),
                Tuple.Create("{\"op\":\"pick\",\"at\":\"0\",\"index\":2}", RequestOp.Pick),
                Tuple.Create("{\"op\":\"select\",\"gid\":\"gid-1\",\"at\":\"0\"}", RequestOp.Select),
                Tuple.Create("{\"op\":\"carry\",\"data\":[\"payload\"],\"at\":\"0\"}", RequestOp.Carry),
                Tuple.Create("{\"op\":\"event\",\"at\":\"0\",\"type\":\"click\"}", RequestOp.Event),
                Tuple.Create("{\"op\":\"menu\",\"at\":\"0\",\"item\":\"Open\"}", RequestOp.Menu),
                Tuple.Create("{\"op\":\"hierarchy\",\"gid\":\"gid-1\",\"perform\":false}", RequestOp.Hierarchy),
                Tuple.Create("{\"op\":\"project\",\"path\":\"Assets/A.asset\",\"perform\":true}", RequestOp.Project),
                Tuple.Create("{\"op\":\"release\"}", RequestOp.Release),
                Tuple.Create("{\"op\":\"repaint\"}", RequestOp.Repaint),
                Tuple.Create("{\"op\":\"record.start\",\"dir\":\"recording\"}", RequestOp.RecordStart),
                Tuple.Create("{\"op\":\"record.settle\"}", RequestOp.RecordSettle),
                Tuple.Create("{\"op\":\"record.stop\"}", RequestOp.RecordStop),
                Tuple.Create("{\"op\":\"snapshot\",\"path\":\"snapshot.png\",\"includeElements\":true}", RequestOp.Snapshot),
                Tuple.Create("{\"op\":\"resize\",\"width\":640,\"height\":480}", RequestOp.Resize),
                Tuple.Create("{\"op\":\"focus\",\"at\":\"\"}", RequestOp.Focus),
                Tuple.Create("{\"op\":\"settle\"}", RequestOp.Settle),
                Tuple.Create("{\"op\":\"lifecycle\",\"action\":\"exit\"}", RequestOp.Lifecycle),
            };

            for (var i = 0; i < cases.Length; i++)
            {
                var parsed = Protocol.ParseRequest(cases[i].Item1);
                Check(parsed.IsOk, "parse op " + cases[i].Item2 + ": " + parsed.ErrorMessage);
                Equal(cases[i].Item2, parsed.Value.Op, "op kind " + i);
            }

            var settleParsed = Protocol.ParseRequest("{\"op\":\"settle\",\"timeoutMs\":1500,\"minMs\":300,\"quietFrames\":4,\"hitchThresholdMs\":40,\"watch\":[\"spin\"],\"watchData\":[\"root\"]}");
            Check(settleParsed.IsOk, "settle full parse");
            var settleReq = (SettleRequest)settleParsed.Value;
            Equal(1500.0, settleReq.TimeoutMs, "settle timeoutMs");
            Equal(300.0, settleReq.MinMs, "settle minMs");
            Equal(4, settleReq.QuietFrames, "settle quietFrames");
            Equal(40.0, settleReq.HitchThresholdMs, "settle hitchThresholdMs");
            Equal(1, settleReq.Watch.Count, "settle watch count");
            Equal("spin", settleReq.Watch[0], "settle watch item");
            Equal("root", settleReq.WatchData[0], "settle watchData item");

            Check(!Protocol.ParseRequest("{\"op\":\"settle\",\"minMs\":500,\"timeoutMs\":100}").IsOk, "settle minMs > timeoutMs rejected");
            Check(!Protocol.ParseRequest("{\"op\":\"settle\",\"quietFrames\":0}").IsOk, "settle quietFrames < 1 rejected");
            Check(!Protocol.ParseRequest("{\"op\":\"settle\",\"watch\":[\"\"]}").IsOk, "settle empty watch item rejected");
            Check(!Protocol.ParseRequest("{\"op\":\"lifecycle\",\"action\":\"bogus\"}").IsOk, "invalid lifecycle action rejected");

            var lcSave = Protocol.ParseRequest("{\"op\":\"lifecycle\",\"action\":\"save_changes\"}");
            Check(lcSave.IsOk && ((LifecycleRequest)lcSave.Value).Action == LifecycleAction.SaveChanges, "lifecycle save_changes");
            var lcClose = Protocol.ParseRequest("{\"op\":\"lifecycle\",\"action\":\"close_window\"}");
            Check(lcClose.IsOk && ((LifecycleRequest)lcClose.Value).Action == LifecycleAction.CloseWindow, "lifecycle close_window");

            var click = Protocol.ParseRequest("{\"id\":\"click-1\",\"op\":\"event\",\"at\":\"0.1\",\"type\":\"click\",\"point\":[20,30],\"mods\":[\"ctrl\",\"shift\"],\"button\":1,\"clickCount\":2}");
            Check(click.IsOk, "click parse");
            var clickReq = (EventRequest)click.Value;
            Equal(EventKind.Click, clickReq.EventType, "click event kind");
            Equal("0.1", clickReq.At.Raw, "click address");
            Equal(new Vec2F(20f, 30f), clickReq.Point.Value, "click point");
            Equal(InputModifiers.Control | InputModifiers.Shift, clickReq.Mods, "click modifiers");
            Equal(1, clickReq.Button, "click button");
            Equal(2, clickReq.ClickCount, "click count");
            Equal("click-1", clickReq.Id.StringValue, "request id");

            Check(!Protocol.ParseRequest("{\"op\":\"event\",\"at\":\"0\",\"type\":\"wheel\",\"dx\":0,\"dy\":0}").IsOk, "zero wheel rejected");
            Check(!Protocol.ParseRequest("{\"op\":\"event\",\"at\":\"0\",\"type\":\"click\",\"point\":[1,2],\"localPoint\":[1,2]}").IsOk, "conflicting points rejected");
            Check(!Protocol.ParseRequest("{\"op\":\"find\",\"surprise\":true}").IsOk, "unknown field rejected");
            Check(!Protocol.ParseRequest("{\"op\":\"event\",\"at\":\"x\",\"type\":\"click\"}").IsOk, "invalid address rejected");
            Check(!Protocol.ParseRequest("{\"op\":\"unknown\"}").IsOk, "unknown op rejected");
            Check(!Protocol.ParseRequest("{\"op\":\"resize\",\"width\":0,\"height\":100}").IsOk, "non-positive resize width rejected");
            Check(!Protocol.ParseRequest("{\"op\":\"focus\",\"at\":\"bad\"}").IsOk, "invalid focus address rejected");

            var resizeParsed = Protocol.ParseRequest("{\"op\":\"resize\",\"width\":800,\"height\":600,\"x\":10,\"y\":20}");
            Check(resizeParsed.IsOk, "resize parse");
            var resizeReq = (ResizeRequest)resizeParsed.Value;
            Equal(800f, resizeReq.Width, "resize width");
            Equal(600f, resizeReq.Height, "resize height");
            Equal(10f, resizeReq.X.Value, "resize x");
            Equal(20f, resizeReq.Y.Value, "resize y");
        }

        static VisibilityInput VisibleInput(bool enabled)
        {
            return new VisibilityInput(
                true,
                Array.Empty<VisibilityAncestor>(),
                new RectF(40f, 10f, 20f, 30f),
                Array.Empty<RectF>(),
                null,
                enabled);
        }

        static void RunGateMathContract()
        {
            var visible = GateMath.CheckVisibility(VisibleInput(true));
            Check(visible.IsOk, "visible target admitted");
            Equal(new Vec2F(50f, 25f), visible.ResolvedPoint, "visible target center");
            Equal(new RectF(40f, 10f, 20f, 30f), visible.VisibleRect, "visible rect");

            var disabled = GateMath.CheckVisibility(VisibleInput(false));
            Check(!disabled.IsOk, "disabled target refused");
            Equal(RefusalReason.Disabled, disabled.Refusal.Reason, "disabled refusal reason");

            var hidden = new VisibilityInput(
                true,
                new[] { new VisibilityAncestor(true, false, 1f) },
                new RectF(0f, 0f, 10f, 10f),
                Array.Empty<RectF>(),
                null,
                true);
            Equal(RefusalReason.Hidden, GateMath.CheckVisibility(hidden).Refusal.Reason, "hidden refusal reason");

            var clipped = new VisibilityInput(
                true,
                Array.Empty<VisibilityAncestor>(),
                new RectF(0f, 0f, 10f, 10f),
                new[] { new RectF(20f, 20f, 10f, 10f) },
                null,
                true);
            Equal(RefusalReason.Outside, GateMath.CheckVisibility(clipped).Refusal.Reason, "clipped refusal reason");

            var hitRefusal = GateMath.CheckHitAndFocus(new Vec2F(5f, 5f), true, false, "0.2", "VisualElement", false, true);
            Equal(RefusalReason.Covered, hitRefusal.Reason, "covered hit refusal");
            Equal("0.2", hitRefusal.Hit, "covered hit address");

            var focusRefusal = GateMath.CheckHitAndFocus(new Vec2F(5f, 5f), true, true, null, null, true, false);
            Equal(RefusalReason.Unfocused, focusRefusal.Reason, "unfocused refusal");

            var clickReq = (EventRequest)Protocol.ParseRequest("{\"op\":\"event\",\"at\":\"0\",\"type\":\"click\"}").Value;
            var dragReq = (EventRequest)Protocol.ParseRequest("{\"op\":\"event\",\"at\":\"0\",\"type\":\"dragperform\"}").Value;
            Equal(SessionFamily.Pointer, GateMath.FamilyOf(clickReq), "click session family");
            Equal(SessionFamily.Drag, GateMath.FamilyOf(dragReq), "drag session family");
            var sessionRefusal = GateMath.CheckSession(clickReq, new SessionState(true, false, null, false));
            Equal(RefusalReason.SessionActive, sessionRefusal.Reason, "session exclusivity refusal");
        }

        static void RunInteractionContract()
        {
            var req = (EventRequest)Protocol.ParseRequest("{\"op\":\"event\",\"at\":\"0.1\",\"type\":\"click\",\"clickCount\":2}").Value;
            var obs = new EventObservation(
                SessionState.Empty,
                null,
                VisibleInput(true),
                true,
                true,
                "0.1",
                null,
                true);
            var decision = Kernel.DecideEvent(req, obs);
            var admit = decision as AdmitDecision;
            Check(admit != null, "click admitted");
            Equal(3, admit.Effects.Count, "click lowered effect count");
            Equal(EffectKind.PointerDown, admit.Effects[0].Kind, "click first effect");
            Equal(EffectKind.PointerUp, admit.Effects[1].Kind, "click second effect");
            Equal(EffectKind.Click, admit.Effects[2].Kind, "click final effect");
            Equal(new Vec2F(50f, 25f), admit.Effects[0].Point, "click lowered point");

            var receipts = new List<EffectReceipt>();
            for (var i = 0; i < admit.Effects.Count; i++) receipts.Add(EffectReceipt.Performed(admit.Effects[i]));
            var evidence = new InteractionEvidence(req, SessionState.Empty, decision, receipts, SessionState.Empty);
            var response = Kernel.ProjectEventResponse(evidence) as SimulatorResponse.OkResponse;
            Check(response != null, "click response projected");
            var at = response.Data["at"].ArrayValue;
            Equal(50.0, at[0].NumberValue, "click response x");
            Equal(25.0, at[1].NumberValue, "click response y");

            var disabledObs = new EventObservation(
                SessionState.Empty,
                null,
                VisibleInput(false),
                true,
                true,
                "0.1",
                null,
                true);
            var refusalDecision = Kernel.DecideEvent(req, disabledObs) as RefusalDecision;
            Check(refusalDecision != null, "disabled click refused by kernel");
            Equal(RefusalReason.Disabled, refusalDecision.Refusal.Reason, "kernel disabled refusal reason");

            var releaseReq = (ReleaseRequest)Protocol.ParseRequest("{\"op\":\"release\"}").Value;
            var releaseObs = new ReleaseObservation(true, new[] { 2, 0 }, true, "0.1", true);
            var releaseDecision = Kernel.DecideRelease(releaseReq, releaseObs) as AdmitDecision;
            Check(releaseDecision != null, "release admitted");
            Equal(5, releaseDecision.Effects.Count, "release effect count");
            var releaseReceipts = new List<EffectReceipt>();
            for (var i = 0; i < releaseDecision.Effects.Count; i++) releaseReceipts.Add(EffectReceipt.Performed(releaseDecision.Effects[i]));
            var releaseEvidence = new InteractionEvidence(releaseReq, SessionState.Empty, releaseDecision, releaseReceipts, SessionState.Empty);
            var releaseJson = Kernel.ProjectReleaseResponse(releaseEvidence).ToCanonicalJson();
            Check(releaseJson.Contains("\"released\":[\"drag\",\"button:0\",\"button:2\",\"pointer@0.1\",\"imgui\"]"), "release projection canonical order");
        }

        static void RunChannelLogContract()
        {
            var firstLine = "{\"id\":1,\"op\":\"release\"}";
            var bytes = Encoding.UTF8.GetBytes(firstLine + "\n{\"id\":2,\"op\":\"event\"");
            var frame = ChannelLog.FrameCompleteLines(bytes, 0L);
            Check(frame.IsOk, "channel framing succeeds");
            Equal(1, frame.Batch.Lines.Count, "complete line count");
            Check(frame.Batch.HasIncompleteTrailingBytes, "incomplete trailing bytes retained");
            Equal((long)(firstLine.Length + 1), frame.Batch.NextByteOffset, "next byte offset");
            Equal(firstLine, frame.Batch.Lines[0].RawLine, "raw line bytes");

            var evaluation = ChannelLog.EvaluateLine(frame.Batch.Lines[0], ChannelCursor.Initial);
            Equal(ChannelLineDisposition.Dispatch, evaluation.Disposition, "line dispatch disposition");
            Equal(RequestOp.Release, evaluation.Request.Op, "line request op");
            Check(evaluation.NextCursor.HasProcessedId("n:1"), "cursor records numeric id");

            var duplicate = ChannelLog.EvaluateLine(frame.Batch.Lines[0], evaluation.NextCursor);
            Equal(ChannelLineDisposition.DuplicateIgnored, duplicate.Disposition, "duplicate id ignored");

            var roundTrip = ChannelCursor.Parse(evaluation.NextCursor.ToCanonicalJson());
            Check(roundTrip.IsOk, "cursor round trip parses");
            Equal(evaluation.NextCursor.ByteOffset, roundTrip.Value.ByteOffset, "cursor offset round trip");
            Check(roundTrip.Value.HasProcessedId("n:1"), "cursor id round trip");

            var invalidUtf8 = ChannelLog.FrameCompleteLines(new byte[] { 0xff, 0x0a }, 0L);
            Check(!invalidUtf8.IsOk, "invalid utf8 rejected");
            Equal("invalid_utf8", invalidUtf8.ErrorCode, "invalid utf8 code");

            var outLine = ChannelLog.FormatOutLine(JsonValue.FromInt(1), SimulatorResponse.Ok(new Dictionary<string, JsonValue>(), SessionState.Empty));
            var parsedOut = CanonicalJson.Parse(outLine);
            Check(parsedOut.TryGetProperty("id", out var outId) && outId.IntegralValue == 1, "output envelope id");
            Check(parsedOut.TryGetProperty("result", out var outResult) && outResult.TryGetProperty("status", out var status) && status.StringValue == "ok", "output envelope result");
        }

        static void RunWalkTickContract()
        {
            var tick = MakeTick(0, "{\"op\":\"event\",\"at\":\"0.1\",\"type\":\"click\"}", OkAtResponse(0, 168f, 64f), new RectF(136f, 48f, 64f, 32f), false);
            var line = tick.ToCanonicalJson();
            var parsed = CanonicalJson.Parse(line);
            Equal(WalkTick.ProtocolName, parsed.ObjectValue["protocol"].StringValue, "walk protocol");
            Equal(0L, parsed.ObjectValue["tick"].IntegralValue, "walk tick index");
            Check(parsed.ObjectValue["frame"].ObjectValue["width"].IntegralValue == 320, "walk frame width");
            Check(parsed.ObjectValue["geometry"].ObjectValue["targetRect"].ObjectValue["width"].NumberValue == 64.0, "walk target width");
            Check(line.IndexOf("\"protocol\":\"unity-editor-simulator.walk\"") >= 0, "walk line canonical protocol");

            var timedResp = SimulatorResponse.Ok(new Dictionary<string, JsonValue>(), SessionState.Empty).WithElapsedMs(12.3456);
            var timedTick = new WalkTick(1, CanonicalJson.Parse("{\"op\":\"focus\",\"at\":\"\"}"), timedResp.ToJson(), new FrameFact("frames/000001.png", 320, 180), MakeGeometry(null, false), 1700000000000L);
            var timedParsed = CanonicalJson.Parse(timedTick.ToCanonicalJson());
            Equal(1700000000000L, timedParsed.ObjectValue["ts"].IntegralValue, "walk tick timestamp");
            Check(Math.Abs(timedParsed.ObjectValue["answer"].ObjectValue["elapsedMs"].NumberValue - 12.346) < 0.001, "response elapsedMs");

            var ef = new ElementFact("0", "el", "Label", new[] { "c" }, new RectF(0, 0, 50, 20), true, "Flex", 1f, true, "Position", false, false, text: "abc", image: "Linked", textTruncated: true);
            var efJson = ef.ToJson();
            Equal("Linked", efJson.ObjectValue["image"].StringValue, "element image fact");
            Check(efJson.ObjectValue["textTruncated"].BoolValue, "element textTruncated fact");
        }

        static SimulatorResponse OkAtResponse(int tick, float x, float y)
        {
            var data = new Dictionary<string, JsonValue>(StringComparer.Ordinal);
            data["at"] = new Vec2F(x, y).ToJson();
            return SimulatorResponse.Ok(data, SessionState.Empty, tick);
        }

        static WalkGeometry MakeGeometry(RectF? targetRect, bool includeExternal)
        {
            return new WalkGeometry(
                new RectF(100f, 80f, 320f, 180f),
                new RectF(100f, 100f, 320f, 180f),
                20f,
                1f,
                targetRect,
                includeExternal ? new ExternalWindowRects(new RectF(330f, 170f, 70f, 50f), null) : null);
        }

        static WalkTick MakeTick(int tick, string requestJson, SimulatorResponse response, RectF? targetRect, bool includeExternal)
        {
            return new WalkTick(
                tick,
                CanonicalJson.Parse(requestJson),
                response.ToJson(),
                new FrameFact("frames/" + tick.ToString("D6") + ".png", 320, 180),
                MakeGeometry(targetRect, includeExternal));
        }

        static void EmitWalkthrough(string outputDir)
        {
            Directory.CreateDirectory(outputDir);
            var framesDir = Path.Combine(outputDir, "frames");
            Directory.CreateDirectory(framesDir);

            var findData = new Dictionary<string, JsonValue>(StringComparer.Ordinal);
            findData["els"] = JsonValue.EmptyArray;

            var ticks = new[]
            {
                MakeTick(0, "{\"id\":1,\"op\":\"find\",\"name\":\"run-button\"}", SimulatorResponse.Ok(findData, SessionState.Empty, 0), null, false),
                MakeTick(1, "{\"id\":2,\"op\":\"event\",\"at\":\"0.1\",\"type\":\"click\"}", OkAtResponse(1, 168f, 64f), new RectF(136f, 48f, 64f, 32f), false),
                MakeTick(2, "{\"id\":3,\"op\":\"event\",\"at\":\"0.2\",\"type\":\"click\"}", SimulatorResponse.Refused(new GateRefusal(RefusalReason.Disabled, at: new Vec2F(248f, 64f), hasHit: true, hit: null), SessionState.Empty, 2), new RectF(216f, 48f, 64f, 32f), false),
                MakeTick(3, "{\"id\":4,\"op\":\"event\",\"at\":\"0.3\",\"type\":\"wheel\",\"dy\":4}", OkAtResponse(3, 64f, 100f), new RectF(24f, 88f, 88f, 60f), false),
                MakeTick(4, "{\"id\":5,\"op\":\"carry\",\"data\":[\"asset\"],\"at\":\"0.4\"}", OkAtResponse(4, 64f, 139f), new RectF(42f, 124f, 44f, 30f), false),
                MakeTick(5, "{\"id\":6,\"op\":\"hierarchy\",\"gid\":\"asset\",\"perform\":false}", OkAtResponse(5, 265f, 135f), null, true),
                MakeTick(6, "{\"id\":7,\"op\":\"hierarchy\",\"gid\":\"asset\",\"perform\":true}", OkAtResponse(6, 265f, 135f), null, true),
                MakeTick(7, "{\"id\":8,\"op\":\"release\"}", SimulatorResponse.Ok(new Dictionary<string, JsonValue>(StringComparer.Ordinal), SessionState.Empty, 7), null, false),
            };

            var sb = new StringBuilder();
            for (var i = 0; i < ticks.Length; i++)
            {
                sb.Append(ticks[i].ToCanonicalJson());
                sb.Append('\n');
                var png = RenderFrame(i).EncodePng();
                File.WriteAllBytes(Path.Combine(framesDir, i.ToString("D6") + ".png"), png);
            }

            var utf8 = new UTF8Encoding(false);
            File.WriteAllText(Path.Combine(outputDir, "walk.jsonl"), sb.ToString(), utf8);
        }

        static Bitmap RenderFrame(int state)
        {
            var bmp = new Bitmap(320, 180, 18, 20, 25);
            bmp.FillRect(16, 16, 288, 148, 35, 38, 46);
            bmp.StrokeRect(16, 16, 288, 148, 72, 78, 92);
            bmp.FillRect(16, 16, 288, 18, 27, 29, 35);
            bmp.FillRect(24, 42, 88, 106, 28, 31, 38);
            bmp.StrokeRect(24, 42, 88, 106, 61, 66, 78);
            bmp.FillRect(120, 42, 176, 106, 41, 45, 54);
            bmp.StrokeRect(120, 42, 176, 106, 74, 80, 94);

            var enabledR = state == 1 ? 86 : 48;
            var enabledG = state == 1 ? 176 : 112;
            var enabledB = state == 1 ? 112 : 194;
            bmp.FillRect(136, 48, 64, 32, enabledR, enabledG, enabledB);
            bmp.StrokeRect(136, 48, 64, 32, 145, 183, 255);
            bmp.FillRect(216, 48, 64, 32, 48, 51, 60);
            bmp.StrokeRect(216, 48, 64, 32, state == 2 ? 225 : 91, state == 2 ? 82 : 96, state == 2 ? 82 : 108);

            var rowShift = state >= 3 ? 14 : 0;
            for (var i = 0; i < 5; i++)
            {
                var y = 94 + i * 12 - rowShift;
                bmp.FillRect(30, y, 76, 8, 52 + i * 8, 58 + i * 8, 70 + i * 8);
            }

            bmp.FillRect(230, 110, 70, 50, 31, 38, 35);
            bmp.StrokeRect(230, 110, 70, 50, 82, 132, 100);
            bmp.FillRect(236, 118, 58, 8, 48, 70, 57);
            bmp.FillRect(236, 132, 58, 8, 48, 70, 57);

            int objX;
            int objY;
            if (state < 4)
            {
                objX = 42;
                objY = 124;
            }
            else if (state == 4)
            {
                objX = 64;
                objY = 139;
            }
            else if (state == 5)
            {
                objX = 170;
                objY = 135;
            }
            else
            {
                objX = 265;
                objY = 135;
            }
            bmp.FillRect(objX - 11, objY - 8, 22, 16, state >= 4 ? 216 : 142, state >= 4 ? 154 : 104, state >= 4 ? 72 : 184);
            bmp.StrokeRect(objX - 11, objY - 8, 22, 16, 245, 213, 122);
            return bmp;
        }

        sealed class Bitmap
        {
            readonly byte[] _pixels;

            public int Width { get; }
            public int Height { get; }

            public Bitmap(int width, int height, byte r, byte g, byte b)
            {
                Width = width;
                Height = height;
                _pixels = new byte[width * height * 4];
                for (var i = 0; i < width * height; i++)
                {
                    var p = i * 4;
                    _pixels[p] = r;
                    _pixels[p + 1] = g;
                    _pixels[p + 2] = b;
                    _pixels[p + 3] = 255;
                }
            }

            public void FillRect(int x, int y, int w, int h, int r, int g, int b)
            {
                var x0 = Math.Max(0, x);
                var y0 = Math.Max(0, y);
                var x1 = Math.Min(Width, x + w);
                var y1 = Math.Min(Height, y + h);
                for (var yy = y0; yy < y1; yy++)
                {
                    for (var xx = x0; xx < x1; xx++)
                    {
                        var p = (yy * Width + xx) * 4;
                        _pixels[p] = (byte)r;
                        _pixels[p + 1] = (byte)g;
                        _pixels[p + 2] = (byte)b;
                        _pixels[p + 3] = 255;
                    }
                }
            }

            public void StrokeRect(int x, int y, int w, int h, int r, int g, int b)
            {
                FillRect(x, y, w, 1, r, g, b);
                FillRect(x, y + h - 1, w, 1, r, g, b);
                FillRect(x, y, 1, h, r, g, b);
                FillRect(x + w - 1, y, 1, h, r, g, b);
            }

            public byte[] EncodePng()
            {
                var stride = Width * 4;
                var raw = new byte[(stride + 1) * Height];
                for (var y = 0; y < Height; y++)
                {
                    var row = y * (stride + 1);
                    raw[row] = 0;
                    Buffer.BlockCopy(_pixels, y * stride, raw, row + 1, stride);
                }

                byte[] compressed;
                using (var compressedStream = new MemoryStream())
                {
                    using (var zlib = new ZLibStream(compressedStream, CompressionLevel.Optimal, true))
                    {
                        zlib.Write(raw, 0, raw.Length);
                    }
                    compressed = compressedStream.ToArray();
                }

                using (var output = new MemoryStream())
                {
                    output.WriteByte(137);
                    output.WriteByte(80);
                    output.WriteByte(78);
                    output.WriteByte(71);
                    output.WriteByte(13);
                    output.WriteByte(10);
                    output.WriteByte(26);
                    output.WriteByte(10);

                    var ihdr = new byte[13];
                    WriteUInt32(ihdr, 0, (uint)Width);
                    WriteUInt32(ihdr, 4, (uint)Height);
                    ihdr[8] = 8;
                    ihdr[9] = 6;
                    ihdr[10] = 0;
                    ihdr[11] = 0;
                    ihdr[12] = 0;
                    WriteChunk(output, "IHDR", ihdr);
                    WriteChunk(output, "IDAT", compressed);
                    WriteChunk(output, "IEND", Array.Empty<byte>());
                    return output.ToArray();
                }
            }

            static void WriteUInt32(byte[] target, int offset, uint value)
            {
                target[offset] = (byte)(value >> 24);
                target[offset + 1] = (byte)(value >> 16);
                target[offset + 2] = (byte)(value >> 8);
                target[offset + 3] = (byte)value;
            }

            static void WriteChunk(Stream output, string type, byte[] data)
            {
                var length = new byte[4];
                WriteUInt32(length, 0, (uint)data.Length);
                output.Write(length, 0, length.Length);
                var typeBytes = Encoding.ASCII.GetBytes(type);
                output.Write(typeBytes, 0, typeBytes.Length);
                output.Write(data, 0, data.Length);
                var crc = Crc32(typeBytes, data);
                var crcBytes = new byte[4];
                WriteUInt32(crcBytes, 0, crc);
                output.Write(crcBytes, 0, crcBytes.Length);
            }

            static uint Crc32(byte[] typeBytes, byte[] data)
            {
                uint crc = 0xffffffff;
                for (var i = 0; i < typeBytes.Length; i++) crc = UpdateCrc(crc, typeBytes[i]);
                for (var i = 0; i < data.Length; i++) crc = UpdateCrc(crc, data[i]);
                return crc ^ 0xffffffff;
            }

            static uint UpdateCrc(uint crc, byte value)
            {
                crc ^= value;
                for (var bit = 0; bit < 8; bit++)
                {
                    var mask = (uint)-(int)(crc & 1);
                    crc = (crc >> 1) ^ (0xedb88320 & mask);
                }
                return crc;
            }
        }
    }
}
