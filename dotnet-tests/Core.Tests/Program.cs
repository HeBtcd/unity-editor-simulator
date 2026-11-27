using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using HeBtcd.EditorSimulator.Core;

namespace HeBtcd.EditorSimulator.Core.Tests
{
    static class Program
    {
        static int _passed;
        static int _failed;
        static readonly List<string> Failures = new List<string>();

        static int Main()
        {
            Run("CanonicalJson_SortedKeysAndDeterminism", CanonicalJson_SortedKeysAndDeterminism);
            Run("CanonicalJson_EscapingAndNumbers", CanonicalJson_EscapingAndNumbers);
            Run("CanonicalJson_RejectsNonFinite", CanonicalJson_RejectsNonFinite);
            Run("CanonicalJson_StrictParserRejections", CanonicalJson_StrictParserRejections);
            Run("Protocol_All15OpsValid", Protocol_All15OpsValid);
            Run("Protocol_All10EventTypesValid", Protocol_All10EventTypesValid);
            Run("Protocol_RejectsUnknownFieldsAndBadTypes", Protocol_RejectsUnknownFieldsAndBadTypes);
            Run("Protocol_RejectsZeroDeltaWheelExplicitly", Protocol_RejectsZeroDeltaWheelExplicitly);
            Run("Protocol_RejectsInvalidAddressesAndRanges", Protocol_RejectsInvalidAddressesAndRanges);
            Run("Protocol_RejectsConflictingPoints", Protocol_RejectsConflictingPoints);
            Run("Model_ResponsesAndWalkTickCanonical", Model_ResponsesAndWalkTickCanonical);
            Run("Model_ElementFactHasAll16RawFields", Model_ElementFactHasAll16RawFields);
            Run("GateMath_IntersectAndClipChain", GateMath_IntersectAndClipChain);
            Run("GateMath_VisibilityPrecedenceLaws", GateMath_VisibilityPrecedenceLaws);
            Run("GateMath_HitAndFocusPrecedenceLaws", GateMath_HitAndFocusPrecedenceLaws);
            Run("GateMath_SessionFamilyEnforcement", GateMath_SessionFamilyEnforcement);
            Run("ChannelLog_IncompleteTrailingLineWaits", ChannelLog_IncompleteTrailingLineWaits);
            Run("ChannelLog_DomainReloadIdempotencyAndCursor", ChannelLog_DomainReloadIdempotencyAndCursor);
            Run("ChannelLog_Utf8ByteOffsetsAndCrlf", ChannelLog_Utf8ByteOffsetsAndCrlf);
            Run("ChannelLog_ErrorHandlingAndTruncation", ChannelLog_ErrorHandlingAndTruncation);
            Run("Contracts_SchemasValidJsonAndClean", Contracts_SchemasValidJsonAndClean);

            Console.WriteLine("Core.Tests summary: " + _passed + " passed, " + _failed + " failed.");
            if (_failed > 0)
            {
                foreach (var f in Failures) Console.Error.WriteLine("FAIL: " + f);
                return 1;
            }
            return 0;
        }

        static void Run(string name, Action test)
        {
            try
            {
                test();
                _passed++;
                Console.WriteLine("PASS " + name);
            }
            catch (Exception ex)
            {
                _failed++;
                Failures.Add(name + ": " + ex.Message);
                Console.Error.WriteLine("FAIL " + name + " -> " + ex.Message);
            }
        }

        static void Assert(bool cond, string message)
        {
            if (!cond) throw new Exception(message);
        }

        static void AssertEqual<T>(T expected, T actual, string label)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
                throw new Exception(label + ": expected <" + expected + "> but got <" + actual + ">");
        }

        static string Sha256Hex(string text)
        {
            using (var sha = SHA256.Create())
            {
                var bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(text));
                var sb = new StringBuilder(bytes.Length * 2);
                for (var i = 0; i < bytes.Length; i++) sb.Append(bytes[i].ToString("x2"));
                return sb.ToString();
            }
        }

        static void CanonicalJson_SortedKeysAndDeterminism()
        {
            var a = CanonicalJson.Parse("{\"z\":1,\"a\":2,\"m\":{\"b\":true,\"a\":null}}");
            var b = CanonicalJson.Parse("{\"m\":{\"a\":null,\"b\":true},\"a\":2,\"z\":1}");
            var wa = CanonicalJson.Write(a);
            var wb = CanonicalJson.Write(b);
            AssertEqual("{\"a\":2,\"m\":{\"a\":null,\"b\":true},\"z\":1}", wa, "canonical sorted keys");
            AssertEqual(wa, wb, "order-independent canonical JSON");
            AssertEqual(Sha256Hex(wa), Sha256Hex(wb), "identical SHA-256");

            var roundTrip = CanonicalJson.Write(CanonicalJson.Parse(wa));
            AssertEqual(wa, roundTrip, "round-trip idempotency");
        }

        static void CanonicalJson_EscapingAndNumbers()
        {
            var obj = new JsonObjectBuilder()
                .Set("str", "a\"b\\c\nd\re\tf\b\f\u0001")
                .Set("negZero", -0.0)
                .Set("wholeDouble", 42.0)
                .Set("frac", 0.25)
                .Set("intVal", -7)
                .Build();
            var written = CanonicalJson.Write(obj);
            AssertEqual("{\"frac\":0.25,\"intVal\":-7,\"negZero\":0,\"str\":\"a\\\"b\\\\c\\nd\\re\\tf\\b\\f\\u0001\",\"wholeDouble\":42}", written, "escaping and numbers");

            var parsed = CanonicalJson.Parse(written);
            AssertEqual("a\"b\\c\nd\re\tf\b\f\u0001", parsed.ObjectValue["str"].StringValue, "string round-trip");
            AssertEqual(0L, parsed.ObjectValue["negZero"].IntegralValue, "-0 normalized to 0");
            AssertEqual(42L, parsed.ObjectValue["wholeDouble"].IntegralValue, "42.0 integral");
            AssertEqual(0.25, parsed.ObjectValue["frac"].NumberValue, "fractional number");

            var uni = CanonicalJson.Parse("\"\\u0041\\u4e2d\"");
            AssertEqual("A\u4e2d", uni.StringValue, "unicode escape");
        }

        static void CanonicalJson_RejectsNonFinite()
        {
            var threw = false;
            try { JsonValue.FromDouble(double.NaN); } catch (JsonException ex) { threw = ex.Code == "non_finite_number"; }
            Assert(threw, "NaN double must throw JsonException");

            threw = false;
            try { JsonValue.FromDouble(double.PositiveInfinity); } catch (JsonException ex) { threw = ex.Code == "non_finite_number"; }
            Assert(threw, "+Inf double must throw JsonException");

            threw = false;
            try { JsonValue.FromFloat(float.NegativeInfinity); } catch (JsonException ex) { threw = ex.Code == "non_finite_number"; }
            Assert(threw, "-Inf float must throw JsonException");

            threw = false;
            try { JsonValue.FromFloat(float.NaN); } catch (JsonException ex) { threw = ex.Code == "non_finite_number"; }
            Assert(threw, "NaN float must throw JsonException");
        }

        static void CanonicalJson_StrictParserRejections()
        {
            var badInputs = new[]
            {
                "",
                "   ",
                "{",
                "{\"a\":1,}",
                "[1,2,]",
                "{\"a\":1,\"a\":2}",
                "01",
                "-01",
                "+1",
                "1.",
                ".5",
                "1e",
                "1e999",
                "NaN",
                "Infinity",
                "\"raw\nnewline\"",
                "\"\\a\"",
                "\"\\u12\"",
                "\"\\u123g\"",
                "{\"a\":1} trailing",
                "{\"a\" 1}",
                "[1 2]"
            };

            for (var i = 0; i < badInputs.Length; i++)
            {
                Assert(!CanonicalJson.TryParse(badInputs[i], out _, out var err),
                    "Should reject malformed JSON: " + badInputs[i]);
                Assert(err != null && !string.IsNullOrEmpty(err.Code), "Error code expected for: " + badInputs[i]);
            }

            Assert(!CanonicalJson.TryParse("{\"k\":1,\"k\":2}", out _, out var dupErr), "duplicate key rejected");
            AssertEqual("duplicate_key", dupErr.Code, "duplicate_key code");

            var deep = new string('[', 140) + new string(']', 140);
            Assert(!CanonicalJson.TryParse(deep, out _, out var depthErr), "deep nesting rejected");
            AssertEqual("max_depth_exceeded", depthErr.Code, "max_depth_exceeded code");
        }

        static void Protocol_All15OpsValid()
        {
            var validJson = new[]
            {
                "{\"op\":\"find\"}",
                "{\"id\":1,\"op\":\"find\",\"cls\":\"btn\",\"type\":\"Button\",\"name\":\"okBtn\",\"data\":\"x\",\"under\":\"0.1\"}",
                "{\"op\":\"items\",\"at\":\"0.2\"}",
                "{\"op\":\"scroll\",\"at\":\"0.2\",\"index\":0}",
                "{\"op\":\"pick\",\"at\":\"0.2\",\"index\":3}",
                "{\"op\":\"select\",\"gid\":\"GlobalObjectId_V1-2-abc\",\"at\":\"0\"}",
                "{\"op\":\"select\",\"gid\":\"GlobalObjectId_V1-2-abc\"}",
                "{\"op\":\"carry\",\"data\":[\"kind\",\"v1\"],\"at\":\"0.1\"}",
                "{\"op\":\"carry\",\"gids\":[\"gid-1\"]}",
                "{\"op\":\"carry\",\"paths\":[\"Assets/A.prefab\"]}",
                "{\"op\":\"event\",\"at\":\"0\",\"type\":\"click\"}",
                "{\"op\":\"menu\",\"at\":\"0.1\"}",
                "{\"op\":\"menu\",\"at\":\"0.1\",\"item\":\"Delete\",\"localPoint\":[5,6]}",
                "{\"op\":\"hierarchy\",\"perform\":false}",
                "{\"op\":\"hierarchy\",\"gid\":\"gid-1\",\"perform\":true}",
                "{\"op\":\"project\",\"path\":\"Assets/Foo\",\"perform\":true}",
                "{\"op\":\"release\"}",
                "{\"op\":\"repaint\"}",
                "{\"op\":\"record.start\",\"dir\":\"C:/tmp/walk\"}",
                "{\"op\":\"record.stop\"}",
                "{\"op\":\"snapshot\"}",
                "{\"id\":\"snap-1\",\"op\":\"snapshot\",\"path\":\"C:/tmp/s.png\",\"includeElements\":true}"
            };

            for (var i = 0; i < validJson.Length; i++)
            {
                var res = Protocol.ParseRequest(validJson[i]);
                Assert(res.IsOk, "Expected valid request #" + i + " (" + validJson[i] + "), got: " + res.ErrorCode + " " + res.ErrorMessage);
            }

            Assert(Protocol.IsRecordedOp(RequestOp.Event), "event is recorded");
            Assert(Protocol.IsRecordedOp(RequestOp.Release), "release is recorded");
            Assert(!Protocol.IsRecordedOp(RequestOp.Find), "find is not recorded");
            Assert(!Protocol.IsRecordedOp(RequestOp.Repaint), "repaint is not recorded");
            Assert(!Protocol.IsRecordedOp(RequestOp.Snapshot), "snapshot is not recorded");
        }

        static void Protocol_All10EventTypesValid()
        {
            var cases = new[]
            {
                ("{\"op\":\"event\",\"at\":\"\",\"type\":\"click\",\"button\":1,\"clickCount\":2,\"mods\":[\"ctrl\",\"shift\"]}", EventKind.Click),
                ("{\"op\":\"event\",\"at\":\"0\",\"type\":\"down\",\"button\":0,\"point\":[10,20]}", EventKind.Down),
                ("{\"op\":\"event\",\"at\":\"0\",\"type\":\"up\",\"button\":0}", EventKind.Up),
                ("{\"op\":\"event\",\"at\":\"0\",\"type\":\"key\",\"key\":\"Return\",\"mods\":[\"alt\",\"cmd\"]}", EventKind.Key),
                ("{\"op\":\"event\",\"at\":\"0\",\"type\":\"text\",\"text\":\"hello\"}", EventKind.Text),
                ("{\"op\":\"event\",\"at\":\"0\",\"type\":\"wheel\",\"dx\":-1.5,\"dy\":3.25}", EventKind.Wheel),
                ("{\"op\":\"event\",\"at\":\"0\",\"type\":\"wheel\",\"dy\":-4}", EventKind.Wheel),
                ("{\"op\":\"event\",\"at\":\"0\",\"type\":\"hover\",\"localPoint\":[1,2]}", EventKind.Hover),
                ("{\"op\":\"event\",\"at\":\"0\",\"type\":\"move\"}", EventKind.Move),
                ("{\"op\":\"event\",\"at\":\"0\",\"type\":\"dragupdated\"}", EventKind.DragUpdated),
                ("{\"op\":\"event\",\"at\":\"0\",\"type\":\"dragperform\"}", EventKind.DragPerform)
            };

            for (var i = 0; i < cases.Length; i++)
            {
                var res = Protocol.ParseRequest(cases[i].Item1);
                Assert(res.IsOk, "Event case #" + i + " failed: " + res.ErrorMessage);
                var ev = res.Value as EventRequest;
                Assert(ev != null, "Expected EventRequest");
                AssertEqual(cases[i].Item2, ev.EventType, "EventKind");
            }

            var wheel = (EventRequest)Protocol.ParseRequest("{\"op\":\"event\",\"at\":\"0\",\"type\":\"wheel\",\"dx\":-1.5,\"dy\":3.25}").Value;
            AssertEqual(-1.5f, wheel.Dx, "wheel dx");
            AssertEqual(3.25f, wheel.Dy, "wheel dy");
        }

        static void Protocol_RejectsUnknownFieldsAndBadTypes()
        {
            var bad = new[]
            {
                "[]",
                "{}",
                "{\"op\":\"record\",\"dir\":\"x\"}",
                "{\"op\":\"record.start\",\"dir\":\"x\",\"extra\":1}",
                "{\"op\":\"find\",\"unknown\":true}",
                "{\"op\":\"release\",\"extra\":1}",
                "{\"op\":\"repaint\",\"at\":\"0\"}",
                "{\"op\":\"event\",\"at\":\"0\",\"type\":\"click\",\"dx\":1}",
                "{\"op\":\"event\",\"at\":\"0\",\"type\":\"down\",\"clickCount\":2}",
                "{\"op\":\"event\",\"at\":\"0\",\"type\":\"key\"}",
                "{\"op\":\"event\",\"at\":\"0\",\"type\":\"key\",\"key\":\"\"}",
                "{\"op\":\"event\",\"at\":\"0\",\"type\":\"text\"}",
                "{\"op\":\"event\",\"at\":\"0\",\"type\":\"text\",\"text\":\"\"}",
                "{\"op\":\"event\",\"at\":\"0\",\"type\":\"unknown\"}",
                "{\"op\":\"event\",\"at\":\"0\",\"type\":\"click\",\"mods\":[\"meta\"]}",
                "{\"op\":\"hierarchy\"}",
                "{\"op\":\"hierarchy\",\"perform\":\"true\"}",
                "{\"op\":\"project\",\"perform\":true}",
                "{\"op\":\"carry\"}",
                "{\"op\":\"carry\",\"data\":[],\"gids\":[],\"paths\":[]}",
                "{\"op\":\"scroll\",\"at\":\"0\",\"index\":1.5}",
                "{\"op\":\"pick\",\"at\":\"0\",\"index\":\"0\"}",
                "{\"id\":\"\",\"op\":\"release\"}",
                "{\"id\":true,\"op\":\"release\"}",
                "{\"id\":1.5,\"op\":\"release\"}",
                "{\"id\":null,\"op\":\"release\"}"
            };

            for (var i = 0; i < bad.Length; i++)
            {
                var res = Protocol.ParseRequest(bad[i]);
                Assert(!res.IsOk, "Should reject invalid request: " + bad[i]);
                var resp = res.ToParseErrorResponse();
                AssertEqual(SimulatorResponseKind.ParseError, resp.Kind, "ParseError response kind");
                Assert(!resp.IsOk, "ParseError IsOk is false");
            }
        }

        static void Protocol_RejectsZeroDeltaWheelExplicitly()
        {
            var missing = Protocol.ParseRequest("{\"op\":\"event\",\"at\":\"0\",\"type\":\"wheel\"}");
            Assert(!missing.IsOk, "wheel without dx/dy rejected");
            AssertEqual("missing_wheel_delta", missing.ErrorCode, "missing_wheel_delta code");

            var zeroBoth = Protocol.ParseRequest("{\"op\":\"event\",\"at\":\"0\",\"type\":\"wheel\",\"dx\":0,\"dy\":0}");
            Assert(!zeroBoth.IsOk, "wheel dx=0,dy=0 rejected");
            AssertEqual("zero_wheel_delta", zeroBoth.ErrorCode, "zero_wheel_delta code");

            var zeroDxOnly = Protocol.ParseRequest("{\"op\":\"event\",\"at\":\"0\",\"type\":\"wheel\",\"dx\":0}");
            Assert(!zeroDxOnly.IsOk, "wheel dx=0 only rejected");
            AssertEqual("zero_wheel_delta", zeroDxOnly.ErrorCode, "zero_wheel_delta code for dx=0");

            var zeroDyOnly = Protocol.ParseRequest("{\"op\":\"event\",\"at\":\"0\",\"type\":\"wheel\",\"dy\":0}");
            Assert(!zeroDyOnly.IsOk, "wheel dy=0 only rejected");
            AssertEqual("zero_wheel_delta", zeroDyOnly.ErrorCode, "zero_wheel_delta code for dy=0");
        }

        static void Protocol_RejectsInvalidAddressesAndRanges()
        {
            var badAddresses = new[] { "-1", "0.-1", "a", "0.a", ".0", "0.", "0..1", " 0", "0 " };
            for (var i = 0; i < badAddresses.Length; i++)
            {
                Assert(!ElementAddress.TryParse(badAddresses[i], out _, out _), "Bad address should fail: " + badAddresses[i]);
                var res = Protocol.ParseRequest("{\"op\":\"items\",\"at\":\"" + badAddresses[i] + "\"}");
                Assert(!res.IsOk, "Request with bad address should fail: " + badAddresses[i]);
                AssertEqual("invalid_address_syntax", res.ErrorCode, "invalid_address_syntax");
            }

            Assert(ElementAddress.TryParse("", out var rootAddr, out _) && rootAddr.IsRoot, "empty string is root");
            Assert(ElementAddress.TryParse("0.12.3", out var deepAddr, out _) && deepAddr.Segments.Count == 3 && deepAddr.Segments[1] == 12, "nested address");

            Assert(!Protocol.ParseRequest("{\"op\":\"scroll\",\"at\":\"0\",\"index\":-1}").IsOk, "negative scroll index");
            Assert(!Protocol.ParseRequest("{\"op\":\"pick\",\"at\":\"0\",\"index\":-2}").IsOk, "negative pick index");
            Assert(!Protocol.ParseRequest("{\"op\":\"event\",\"at\":\"0\",\"type\":\"click\",\"button\":-1}").IsOk, "negative button");
            Assert(!Protocol.ParseRequest("{\"op\":\"event\",\"at\":\"0\",\"type\":\"click\",\"button\":5}").IsOk, "button > 4");
            Assert(!Protocol.ParseRequest("{\"op\":\"event\",\"at\":\"0\",\"type\":\"click\",\"clickCount\":0}").IsOk, "clickCount < 1");
        }

        static void Protocol_RejectsConflictingPoints()
        {
            var evRes = Protocol.ParseRequest("{\"op\":\"event\",\"at\":\"0\",\"type\":\"click\",\"point\":[1,2],\"localPoint\":[3,4]}");
            Assert(!evRes.IsOk, "event with both point and localPoint rejected");
            AssertEqual("conflicting_fields", evRes.ErrorCode, "conflicting_fields");

            var menuRes = Protocol.ParseRequest("{\"op\":\"menu\",\"at\":\"0\",\"point\":[1,2],\"localPoint\":[3,4]}");
            Assert(!menuRes.IsOk, "menu with both point and localPoint rejected");
            AssertEqual("conflicting_fields", menuRes.ErrorCode, "conflicting_fields menu");
        }

        static void Model_ResponsesAndWalkTickCanonical()
        {
            var ok = SimulatorResponse.Ok(
                new JsonObjectBuilder().Set("at", new Vec2F(12.5f, 34f).ToJson()).BuildDictionary(),
                SessionState.Empty);
            var okWithTick = ok.WithTick(0);
            Assert(!ok.Tick.HasValue, "original response immutable");
            AssertEqual(0, okWithTick.Tick.Value, "WithTick sets tick");
            AssertEqual(
                "{\"data\":{\"at\":[12.5,34]},\"ok\":true,\"session\":{\"drag\":false,\"imgui\":false,\"pointer\":false,\"pointerTarget\":null},\"status\":\"ok\",\"tick\":0}",
                okWithTick.ToCanonicalJson(),
                "canonical OkResponse");

            var refused = SimulatorResponse.Refused(
                new GateRefusal(RefusalReason.Covered, at: new Vec2F(5f, 6f), hasHit: true, hit: "0.1"),
                SessionState.Empty,
                tick: 1);
            AssertEqual(
                "{\"ok\":false,\"refused\":{\"at\":[5,6],\"hit\":\"0.1\",\"reason\":\"covered\"},\"session\":{\"drag\":false,\"imgui\":false,\"pointer\":false,\"pointerTarget\":null},\"status\":\"refused\",\"tick\":1}",
                refused.ToCanonicalJson(),
                "canonical RefusedResponse");

            var rtErr = SimulatorResponse.RuntimeError("reflection_missing", "MissingMethodException", "Method not found", SessionState.Empty);
            AssertEqual(SimulatorResponseKind.RuntimeError, rtErr.Kind, "RuntimeError kind");

            var req = Protocol.ParseRequest("{\"op\":\"event\",\"at\":\"0\",\"type\":\"click\"}").Value;
            var tick = new WalkTick(
                0,
                req.RawJson,
                ok.ToJson(),
                new FrameFact("frames/000000.png", 800, 640),
                new WalkGeometry(
                    new RectF(60f, 60f, 400f, 300f),
                    new RectF(60f, 40f, 400f, 320f),
                    20f,
                    2f,
                    targetRect: new RectF(10f, 10f, 100f, 30f),
                    externalWindowRects: new ExternalWindowRects(hierarchy: new RectF(460f, 60f, 300f, 400f))));
            var tickJson = tick.ToCanonicalJson();
            var parsedTick = CanonicalJson.Parse(tickJson).ObjectValue;
            AssertEqual("unity-editor-simulator.walk", parsedTick["protocol"].StringValue, "walk protocol");
            AssertEqual(0L, parsedTick["tick"].IntegralValue, "walk tick");
            AssertEqual(800L, parsedTick["frame"].ObjectValue["width"].IntegralValue, "frame width");
            AssertEqual(20L, parsedTick["geometry"].ObjectValue["tabOffsetY"].IntegralValue, "tabOffsetY");
            Assert(parsedTick["geometry"].ObjectValue.ContainsKey("targetRect"), "targetRect present");
            Assert(parsedTick["geometry"].ObjectValue["externalWindowRects"].ObjectValue.ContainsKey("hierarchy"), "hierarchy external rect present");
        }

        static void Model_ElementFactHasAll16RawFields()
        {
            var fact = new ElementFact(
                at: "0.1",
                name: "submit-btn",
                type: "Button",
                cls: new[] { "unity-button", "primary" },
                worldBound: new RectF(10f, 20f, 100f, 30f),
                visible: true,
                display: "Flex",
                opacity: 1f,
                enabled: true,
                pickingMode: "Position",
                focusable: true,
                focused: false,
                text: "Save",
                tip: "Save asset",
                bindingPath: "m_Name",
                value: JsonValue.FromString("Save"));

            var obj = fact.ToJson().ObjectValue;
            var required16 = new[]
            {
                "at", "name", "type", "cls", "worldBound", "visible", "display",
                "opacity", "enabled", "pickingMode", "focusable", "focused",
                "text", "tip", "bindingPath", "value"
            };
            for (var i = 0; i < required16.Length; i++)
                Assert(obj.ContainsKey(required16[i]), "ElementFact missing raw field: " + required16[i]);
            AssertEqual("submit-btn", obj["name"].StringValue, "name");
            AssertEqual("Position", obj["pickingMode"].StringValue, "pickingMode");
            AssertEqual("m_Name", obj["bindingPath"].StringValue, "bindingPath");
        }

        static void GateMath_IntersectAndClipChain()
        {
            var r = GateMath.Intersect(new RectF(0, 0, 100, 100), new RectF(50, 25, 100, 50));
            AssertEqual(new RectF(50, 25, 50, 50), r, "overlap intersect");

            var disjoint = GateMath.Intersect(new RectF(0, 0, 10, 10), new RectF(20, 20, 10, 10));
            Assert(disjoint.IsEmpty, "disjoint intersect is empty");

            var vis = GateMath.ComputeVisibleRect(
                new RectF(0, 30, 40, 40),
                new[] { new RectF(0, 0, 400, 50), new RectF(0, 0, 400, 400) });
            AssertEqual(new RectF(0, 30, 40, 20), vis, "half-clipped visible rect");
            AssertEqual(new Vec2F(20, 40), vis.Center, "half-clipped center");
        }

        static void GateMath_VisibilityPrecedenceLaws()
        {
            var okChain = new[] { new VisibilityAncestor(false, false, 1f) };
            var hiddenChain = new[] { new VisibilityAncestor(false, false, 1f), new VisibilityAncestor(false, false, 0f) };
            var rootClip = new[] { new RectF(0, 0, 400, 400) };

            var detached = GateMath.CheckVisibility(new VisibilityInput(false, hiddenChain, new RectF(0, 0, 0, 0), rootClip, null, false));
            Assert(!detached.IsOk && detached.Refusal.Reason == RefusalReason.Detached, "detached first");

            var hidden = GateMath.CheckVisibility(new VisibilityInput(true, hiddenChain, new RectF(0, 0, 0, 0), rootClip, null, false));
            Assert(!hidden.IsOk && hidden.Refusal.Reason == RefusalReason.Hidden, "hidden second");

            var outsideClip = GateMath.CheckVisibility(new VisibilityInput(true, okChain, new RectF(500, 500, 50, 50), rootClip, null, false));
            Assert(!outsideClip.IsOk && outsideClip.Refusal.Reason == RefusalReason.Outside, "outside clip third");

            var outsidePt = GateMath.CheckVisibility(new VisibilityInput(true, okChain, new RectF(0, 30, 40, 40), new[] { new RectF(0, 0, 400, 50) }, new Vec2F(20, 60), false));
            Assert(!outsidePt.IsOk && outsidePt.Refusal.Reason == RefusalReason.Outside, "outside requested point");

            var disabled = GateMath.CheckVisibility(new VisibilityInput(true, okChain, new RectF(10, 10, 40, 20), rootClip, null, false));
            Assert(!disabled.IsOk && disabled.Refusal.Reason == RefusalReason.Disabled, "disabled fourth");
            AssertEqual(new Vec2F(30, 20), disabled.Refusal.At.Value, "disabled reports resolved center");

            var ok = GateMath.CheckVisibility(new VisibilityInput(true, okChain, new RectF(10, 10, 40, 20), rootClip, new Vec2F(15, 15), true));
            Assert(ok.IsOk && ok.ResolvedPoint == new Vec2F(15, 15), "ok requested point");
        }

        static void GateMath_HitAndFocusPrecedenceLaws()
        {
            var pt = new Vec2F(20, 20);
            var rNull = GateMath.CheckHitAndFocus(pt, false, false, null, null, true, false);
            AssertEqual(RefusalReason.Outside, rNull.Reason, "null pick -> outside");

            var rCov = GateMath.CheckHitAndFocus(pt, true, false, "0.2", null, true, false);
            AssertEqual(RefusalReason.Covered, rCov.Reason, "wrong pick -> covered");
            AssertEqual("0.2", rCov.Hit, "covered hit address");

            var rExt = GateMath.CheckHitAndFocus(pt, true, false, null, "OverlayWindow", false, false);
            AssertEqual(RefusalReason.Covered, rExt.Reason, "external pick -> covered");
            Assert(rExt.Hit == null && rExt.HitType == "OverlayWindow", "external hitType");

            var rUnfoc = GateMath.CheckHitAndFocus(pt, true, true, "0.1", null, true, false);
            AssertEqual(RefusalReason.Unfocused, rUnfoc.Reason, "unfocused");

            var rOk = GateMath.CheckHitAndFocus(pt, true, true, "0.1", null, true, true);
            Assert(rOk == null, "hit & focus ok");
        }

        static void GateMath_SessionFamilyEnforcement()
        {
            var dragSession = new SessionState(drag: true, pointer: false, pointerTarget: null, imgui: false);
            var pointerSession = new SessionState(drag: false, pointer: true, pointerTarget: "0.1", imgui: false);
            var imguiSession = new SessionState(drag: false, pointer: false, pointerTarget: null, imgui: true);

            var findReq = Protocol.ParseRequest("{\"op\":\"find\"}").Value;
            var releaseReq = Protocol.ParseRequest("{\"op\":\"release\"}").Value;
            var repaintReq = Protocol.ParseRequest("{\"op\":\"repaint\"}").Value;
            var recordSettleReq = Protocol.ParseRequest("{\"op\":\"record.settle\"}").Value;
            var clickReq = Protocol.ParseRequest("{\"op\":\"event\",\"at\":\"0\",\"type\":\"click\"}").Value;
            var moveReq = Protocol.ParseRequest("{\"op\":\"event\",\"at\":\"0\",\"type\":\"move\"}").Value;
            var dragUpdReq = Protocol.ParseRequest("{\"op\":\"event\",\"at\":\"0\",\"type\":\"dragupdated\"}").Value;
            var hierarchyReq = Protocol.ParseRequest("{\"op\":\"hierarchy\",\"perform\":true}").Value;
            var menuReq = Protocol.ParseRequest("{\"op\":\"menu\",\"at\":\"0\"}").Value;

            Assert(GateMath.CheckSession(findReq, dragSession) == null, "find allowed in drag");
            Assert(GateMath.CheckSession(repaintReq, pointerSession) == null, "repaint allowed in pointer");
            Assert(GateMath.CheckSession(releaseReq, dragSession) == null, "release allowed in drag");
            Assert(GateMath.CheckSession(recordSettleReq, dragSession) == null, "record.settle allowed in drag");
            Assert(GateMath.CheckSession(recordSettleReq, pointerSession) == null, "record.settle allowed in pointer");
            Assert(GateMath.CheckSession(recordSettleReq, imguiSession) == null, "record.settle allowed in imgui");

            Assert(GateMath.CheckSession(dragUpdReq, dragSession) == null, "dragupdated allowed in drag");
            Assert(GateMath.CheckSession(hierarchyReq, dragSession) == null, "hierarchy allowed in drag");
            Assert(GateMath.CheckSession(moveReq, pointerSession) == null, "move allowed in pointer");
            Assert(GateMath.CheckSession(clickReq, imguiSession) == null, "click allowed in imgui");

            var clickInDrag = GateMath.CheckSession(clickReq, dragSession);
            Assert(clickInDrag != null && clickInDrag.Reason == RefusalReason.SessionActive, "click refused in drag");
            Assert(clickInDrag.ActiveSession.Drag, "refusal reports active drag session");

            var dragInPointer = GateMath.CheckSession(dragUpdReq, pointerSession);
            Assert(dragInPointer != null && dragInPointer.Reason == RefusalReason.SessionActive, "drag refused in pointer");

            var menuInPointer = GateMath.CheckSession(menuReq, pointerSession);
            Assert(menuInPointer != null && menuInPointer.Reason == RefusalReason.SessionActive, "menu refused in pointer");

            var menuInImgui = GateMath.CheckSession(menuReq, imguiSession);
            Assert(menuInImgui != null && menuInImgui.Reason == RefusalReason.SessionActive, "menu refused in imgui");
        }

        static void ChannelLog_IncompleteTrailingLineWaits()
        {
            var part1 = Encoding.UTF8.GetBytes("{\"id\":1,\"op\":\"repaint\"}\n{\"id\":2,\"op\":\"re");
            var f1 = ChannelLog.FrameCompleteLines(part1, 0);
            Assert(f1.IsOk, "frame part1 ok");
            AssertEqual(1, f1.Batch.Lines.Count, "only 1 complete line");
            Assert(f1.Batch.HasIncompleteTrailingBytes, "has trailing incomplete bytes");

            var eval1 = ChannelLog.EvaluateLine(f1.Batch.Lines[0], ChannelCursor.Initial);
            AssertEqual(ChannelLineDisposition.Dispatch, eval1.Disposition, "line 1 dispatches");
            AssertEqual(f1.Batch.NextByteOffset, eval1.NextCursor.ByteOffset, "cursor advances to end of line 1 only");

            var part2 = Encoding.UTF8.GetBytes("{\"id\":1,\"op\":\"repaint\"}\n{\"id\":2,\"op\":\"release\"}\n");
            var f2 = ChannelLog.FrameCompleteLines(part2, eval1.NextCursor.ByteOffset);
            Assert(f2.IsOk, "frame part2 ok");
            AssertEqual(1, f2.Batch.Lines.Count, "line 2 now complete");
            Assert(!f2.Batch.HasIncompleteTrailingBytes, "no trailing bytes");
            var eval2 = ChannelLog.EvaluateLine(f2.Batch.Lines[0], eval1.NextCursor);
            AssertEqual(ChannelLineDisposition.Dispatch, eval2.Disposition, "line 2 dispatches");
            AssertEqual(RequestOp.Release, eval2.Request.Op, "line 2 is release");
        }

        static void ChannelLog_DomainReloadIdempotencyAndCursor()
        {
            var raw = Encoding.UTF8.GetBytes("{\"id\":\"req-1\",\"op\":\"repaint\"}\n{\"id\":1,\"op\":\"find\"}\n");
            var f1 = ChannelLog.FrameCompleteLines(raw, 0);
            Assert(f1.IsOk && f1.Batch.Lines.Count == 2, "2 lines framed");

            var cursor = ChannelCursor.Initial;
            var e1 = ChannelLog.EvaluateLine(f1.Batch.Lines[0], cursor);
            AssertEqual(ChannelLineDisposition.Dispatch, e1.Disposition, "req-1 dispatch");
            cursor = e1.NextCursor;

            var e2 = ChannelLog.EvaluateLine(f1.Batch.Lines[1], cursor);
            AssertEqual(ChannelLineDisposition.Dispatch, e2.Disposition, "int 1 dispatch");
            cursor = e2.NextCursor;

            var persistedJson = cursor.ToCanonicalJson();
            var reloaded = ChannelCursor.Parse(persistedJson);
            Assert(reloaded.IsOk, "cursor parse ok");
            AssertEqual(cursor.ByteOffset, reloaded.Value.ByteOffset, "reloaded byteOffset");
            AssertEqual(2, reloaded.Value.ProcessedIds.Count, "reloaded processedIds count");

            var afterReload = ChannelLog.FrameCompleteLines(raw, reloaded.Value.ByteOffset);
            Assert(afterReload.IsOk && afterReload.Batch.Lines.Count == 0, "0 lines replayed after reload");

            var appended = Encoding.UTF8.GetBytes(
                "{\"id\":\"req-1\",\"op\":\"repaint\"}\n{\"id\":1,\"op\":\"find\"}\n{\"id\":\"req-1\",\"op\":\"release\"}\n{\"id\":\"1\",\"op\":\"release\"}\n");
            var fDup = ChannelLog.FrameCompleteLines(appended, reloaded.Value.ByteOffset);
            Assert(fDup.IsOk && fDup.Batch.Lines.Count == 2, "2 new lines");

            var dupEval = ChannelLog.EvaluateLine(fDup.Batch.Lines[0], reloaded.Value);
            AssertEqual(ChannelLineDisposition.DuplicateIgnored, dupEval.Disposition, "duplicate req-1 ignored");

            var strOneEval = ChannelLog.EvaluateLine(fDup.Batch.Lines[1], dupEval.NextCursor);
            AssertEqual(ChannelLineDisposition.Dispatch, strOneEval.Disposition, "string '1' distinct from int 1");

            Assert(!ChannelCursor.Parse("{\"version\":2,\"byteOffset\":0,\"processedIds\":[]}").IsOk, "bad version");
            Assert(!ChannelCursor.Parse("{\"version\":1,\"byteOffset\":-1,\"processedIds\":[]}").IsOk, "negative offset");
            Assert(!ChannelCursor.Parse("{\"version\":1,\"byteOffset\":0,\"processedIds\":[],\"extra\":1}").IsOk, "unknown cursor field");
        }

        static void ChannelLog_Utf8ByteOffsetsAndCrlf()
        {
            var text = "{\"id\":\"u1\",\"op\":\"event\",\"at\":\"0\",\"type\":\"text\",\"text\":\"\u4e2d\u6587\"}\r\n{\"id\":\"u2\",\"op\":\"release\"}\n";
            var bytes = Encoding.UTF8.GetBytes(text);
            var f = ChannelLog.FrameCompleteLines(bytes, 0);
            Assert(f.IsOk && f.Batch.Lines.Count == 2, "2 lines with UTF-8 + CRLF");
            var e1 = ChannelLog.EvaluateLine(f.Batch.Lines[0], ChannelCursor.Initial);
            AssertEqual(ChannelLineDisposition.Dispatch, e1.Disposition, "utf8 line dispatches");
            var ev = (EventRequest)e1.Request;
            AssertEqual("\u4e2d\u6587", ev.Text, "utf8 text preserved");
            AssertEqual(f.Batch.Lines[0].EndOffset, e1.NextCursor.ByteOffset, "byte offset exact");

            var f2 = ChannelLog.FrameCompleteLines(bytes, e1.NextCursor.ByteOffset);
            Assert(f2.IsOk && f2.Batch.Lines.Count == 1, "second line framed from exact byte offset");
            var e2 = ChannelLog.EvaluateLine(f2.Batch.Lines[0], e1.NextCursor);
            AssertEqual(RequestOp.Release, e2.Request.Op, "second line release");
        }

        static void ChannelLog_ErrorHandlingAndTruncation()
        {
            var bytes = Encoding.UTF8.GetBytes("not json\n{\"op\":\"find\"}\n{\"id\":9,\"op\":\"unknown\"}\n\n");
            var f = ChannelLog.FrameCompleteLines(bytes, 0);
            Assert(f.IsOk && f.Batch.Lines.Count == 4, "4 lines framed");

            var c = ChannelCursor.Initial;
            var e0 = ChannelLog.EvaluateLine(f.Batch.Lines[0], c);
            AssertEqual(ChannelLineDisposition.ParseError, e0.Disposition, "bad json -> ParseError");
            Assert(e0.Id == null, "bad json has null id");
            var out0 = ChannelLog.FormatOutLine(e0.Id, e0.ErrorResponse);
            Assert(out0.StartsWith("{\"id\":null,\"result\":{\"error\":"), "canonical out line with null id");
            c = e0.NextCursor;

            var e1 = ChannelLog.EvaluateLine(f.Batch.Lines[1], c);
            AssertEqual(ChannelLineDisposition.ParseError, e1.Disposition, "missing id -> ParseError");
            AssertEqual("missing_or_invalid_id", e1.ErrorResponse.Code, "missing_or_invalid_id");
            c = e1.NextCursor;

            var e2 = ChannelLog.EvaluateLine(f.Batch.Lines[2], c);
            AssertEqual(ChannelLineDisposition.ParseError, e2.Disposition, "unknown op -> ParseError");
            AssertEqual(9L, e2.Id.IntegralValue, "preserves request id 9 on parse error");
            c = e2.NextCursor;

            var e3 = ChannelLog.EvaluateLine(f.Batch.Lines[3], c);
            AssertEqual(ChannelLineDisposition.EmptyLine, e3.Disposition, "empty line skipped cleanly");

            var trunc = ChannelLog.FrameCompleteLines(new byte[5], 10);
            Assert(!trunc.IsOk && trunc.ErrorCode == "cursor_beyond_eof", "truncated file explicit cursor_beyond_eof");
        }

        static void Contracts_SchemasValidJsonAndClean()
        {
            var repoRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
            var simSchema = File.ReadAllText(Path.Combine(repoRoot, "contracts", "simulator.schema.json"));
            var walkSchema = File.ReadAllText(Path.Combine(repoRoot, "contracts", "walk.schema.json"));

            var parsedSim = CanonicalJson.Parse(simSchema);
            var parsedWalk = CanonicalJson.Parse(walkSchema);
            AssertEqual("https://json-schema.org/draft/2020-12/schema", parsedSim.ObjectValue["$schema"].StringValue, "sim schema draft 2020-12");
            AssertEqual("https://json-schema.org/draft/2020-12/schema", parsedWalk.ObjectValue["$schema"].StringValue, "walk schema draft 2020-12");
            AssertEqual("unity-editor-simulator.walk",
                parsedWalk.ObjectValue["properties"].ObjectValue["protocol"].ObjectValue["const"].StringValue,
                "walk protocol const");
        }
    }
}
