using System;
using System.Collections.Generic;
using System.Globalization;

namespace HeBtcd.EditorSimulator.Core
{
    public readonly struct Vec2F : IEquatable<Vec2F>
    {
        public float X { get; }
        public float Y { get; }

        public Vec2F(float x, float y)
        {
            X = x;
            Y = y;
        }

        public bool IsFinite =>
            !float.IsNaN(X) && !float.IsInfinity(X) && !float.IsNaN(Y) && !float.IsInfinity(Y);

        public JsonValue ToJson() =>
            JsonValue.FromArray(new[] { JsonValue.FromFloat(X), JsonValue.FromFloat(Y) });

        public bool Equals(Vec2F other) => X.Equals(other.X) && Y.Equals(other.Y);
        public override bool Equals(object obj) => obj is Vec2F other && Equals(other);
        public override int GetHashCode()
        {
            unchecked { return (X.GetHashCode() * 397) ^ Y.GetHashCode(); }
        }
        public static bool operator ==(Vec2F left, Vec2F right) => left.Equals(right);
        public static bool operator !=(Vec2F left, Vec2F right) => !left.Equals(right);
        public override string ToString() =>
            string.Format(CultureInfo.InvariantCulture, "({0}, {1})", X, Y);
    }

    public readonly struct RectF : IEquatable<RectF>
    {
        public float X { get; }
        public float Y { get; }
        public float Width { get; }
        public float Height { get; }

        public RectF(float x, float y, float width, float height)
        {
            X = x;
            Y = y;
            Width = width;
            Height = height;
        }

        public float XMin => X;
        public float YMin => Y;
        public float XMax => X + Width;
        public float YMax => Y + Height;
        public Vec2F Center => new Vec2F(X + Width * 0.5f, Y + Height * 0.5f);
        public bool IsEmpty => Width <= 0f || Height <= 0f || !IsFinite;
        public bool IsFinite =>
            !float.IsNaN(X) && !float.IsInfinity(X)
            && !float.IsNaN(Y) && !float.IsInfinity(Y)
            && !float.IsNaN(Width) && !float.IsInfinity(Width)
            && !float.IsNaN(Height) && !float.IsInfinity(Height);

        public bool Contains(Vec2F point)
        {
            if (IsEmpty || !point.IsFinite) return false;
            return point.X >= XMin && point.X < XMax && point.Y >= YMin && point.Y < YMax;
        }

        public JsonValue ToJson() =>
            new JsonObjectBuilder()
                .Set("x", X)
                .Set("y", Y)
                .Set("width", Width)
                .Set("height", Height)
                .Build();

        public bool Equals(RectF other) =>
            X.Equals(other.X) && Y.Equals(other.Y) && Width.Equals(other.Width) && Height.Equals(other.Height);
        public override bool Equals(object obj) => obj is RectF other && Equals(other);
        public override int GetHashCode()
        {
            unchecked
            {
                var h = X.GetHashCode();
                h = (h * 397) ^ Y.GetHashCode();
                h = (h * 397) ^ Width.GetHashCode();
                h = (h * 397) ^ Height.GetHashCode();
                return h;
            }
        }
        public static bool operator ==(RectF left, RectF right) => left.Equals(right);
        public static bool operator !=(RectF left, RectF right) => !left.Equals(right);
        public override string ToString() =>
            string.Format(CultureInfo.InvariantCulture, "RectF({0}, {1}, {2}, {3})", X, Y, Width, Height);
    }

    public sealed class ElementAddress : IEquatable<ElementAddress>
    {
        public static readonly ElementAddress Root = new ElementAddress(string.Empty, new int[0]);

        public string Raw { get; }
        public IReadOnlyList<int> Segments { get; }
        public bool IsRoot => Segments.Count == 0;

        ElementAddress(string raw, IReadOnlyList<int> segments)
        {
            Raw = raw;
            Segments = segments;
        }

        public static bool TryParse(string raw, out ElementAddress address, out string error)
        {
            if (raw == null)
            {
                address = null;
                error = "Address cannot be null.";
                return false;
            }
            if (raw.Length == 0)
            {
                address = Root;
                error = null;
                return true;
            }

            var parts = raw.Split('.');
            var segments = new int[parts.Length];
            for (var i = 0; i < parts.Length; i++)
            {
                var part = parts[i];
                if (part.Length == 0)
                {
                    address = null;
                    error = "Address contains an empty segment: '" + raw + "'.";
                    return false;
                }
                for (var j = 0; j < part.Length; j++)
                {
                    var c = part[j];
                    if (c < '0' || c > '9')
                    {
                        address = null;
                        error = "Address segment '" + part + "' must contain only ASCII digits.";
                        return false;
                    }
                }
                if (!int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out var idx) || idx < 0)
                {
                    address = null;
                    error = "Address segment '" + part + "' is out of range.";
                    return false;
                }
                segments[i] = idx;
            }

            address = new ElementAddress(raw, segments);
            error = null;
            return true;
        }

        public bool Equals(ElementAddress other) =>
            other != null && string.Equals(Raw, other.Raw, StringComparison.Ordinal);
        public override bool Equals(object obj) => Equals(obj as ElementAddress);
        public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Raw);
        public override string ToString() => Raw;
    }

    [Flags]
    public enum InputModifiers
    {
        None = 0,
        Control = 1,
        Shift = 2,
        Alt = 4,
        Command = 8
    }

    public enum SessionFamily
    {
        None,
        Drag,
        Pointer
    }

    public sealed class SessionState : IEquatable<SessionState>
    {
        public static readonly SessionState Empty = new SessionState(false, false, null, false);

        public bool Drag { get; }
        public bool Pointer { get; }
        public string PointerTarget { get; }
        public bool Imgui { get; }

        public bool HasAny => Drag || Pointer || Imgui;

        public SessionState(bool drag, bool pointer, string pointerTarget, bool imgui)
        {
            Drag = drag;
            Pointer = pointer;
            PointerTarget = pointer ? pointerTarget : null;
            Imgui = imgui;
        }

        public JsonValue ToJson() =>
            new JsonObjectBuilder()
                .Set("drag", Drag)
                .Set("pointer", Pointer)
                .Set("pointerTarget", PointerTarget != null ? JsonValue.FromString(PointerTarget) : JsonValue.Null)
                .Set("imgui", Imgui)
                .Build();

        public bool Equals(SessionState other) =>
            other != null
            && Drag == other.Drag
            && Pointer == other.Pointer
            && Imgui == other.Imgui
            && string.Equals(PointerTarget, other.PointerTarget, StringComparison.Ordinal);
        public override bool Equals(object obj) => Equals(obj as SessionState);
        public override int GetHashCode()
        {
            unchecked
            {
                var h = Drag.GetHashCode();
                h = (h * 397) ^ Pointer.GetHashCode();
                h = (h * 397) ^ Imgui.GetHashCode();
                h = (h * 397) ^ (PointerTarget != null ? StringComparer.Ordinal.GetHashCode(PointerTarget) : 0);
                return h;
            }
        }
    }

    public enum RefusalReason
    {
        Detached,
        Hidden,
        Outside,
        Disabled,
        Covered,
        Unfocused,
        SessionActive,
        InvalidAddress,
        MissingItem,
        NotCollectionView,
        NotRecording,
        AlreadyRecording,
        UnresolvedObject
    }

    public static class RefusalReasonExtensions
    {
        public static string ToWireString(this RefusalReason reason)
        {
            switch (reason)
            {
                case RefusalReason.Detached: return "detached";
                case RefusalReason.Hidden: return "hidden";
                case RefusalReason.Outside: return "outside";
                case RefusalReason.Disabled: return "disabled";
                case RefusalReason.Covered: return "covered";
                case RefusalReason.Unfocused: return "unfocused";
                case RefusalReason.SessionActive: return "session_active";
                case RefusalReason.InvalidAddress: return "invalid_address";
                case RefusalReason.MissingItem: return "missing_item";
                case RefusalReason.NotCollectionView: return "not_collection_view";
                case RefusalReason.NotRecording: return "not_recording";
                case RefusalReason.AlreadyRecording: return "already_recording";
                case RefusalReason.UnresolvedObject: return "unresolved_object";
                default: throw new ArgumentOutOfRangeException(nameof(reason), reason, "Unknown refusal reason.");
            }
        }
    }

    public sealed class GateRefusal
    {
        public RefusalReason Reason { get; }
        public Vec2F? At { get; }
        public bool HasHit { get; }
        public string Hit { get; }
        public string HitType { get; }
        public string Item { get; }
        public SessionState ActiveSession { get; }
        public string Detail { get; }

        public GateRefusal(
            RefusalReason reason,
            Vec2F? at = null,
            bool hasHit = false,
            string hit = null,
            string hitType = null,
            string item = null,
            SessionState activeSession = null,
            string detail = null)
        {
            Reason = reason;
            At = at;
            HasHit = hasHit;
            Hit = hit;
            HitType = string.IsNullOrEmpty(hitType) ? null : hitType;
            Item = string.IsNullOrEmpty(item) ? null : item;
            ActiveSession = activeSession;
            Detail = detail;
        }

        public JsonValue ToJson()
        {
            var b = new JsonObjectBuilder()
                .Set("reason", Reason.ToWireString());
            if (At.HasValue) b.Set("at", At.Value.ToJson());
            if (HasHit) b.Set("hit", Hit != null ? JsonValue.FromString(Hit) : JsonValue.Null);
            if (HitType != null) b.Set("hitType", HitType);
            if (Item != null) b.Set("item", Item);
            if (ActiveSession != null) b.Set("activeSession", ActiveSession.ToJson());
            if (Detail != null) b.Set("detail", Detail);
            return b.Build();
        }
    }

    public sealed class ElementFact
    {
        public string At { get; }
        public string Name { get; }
        public string Type { get; }
        public IReadOnlyList<string> Cls { get; }
        public RectF WorldBound { get; }
        public bool Visible { get; }
        public string Display { get; }
        public float Opacity { get; }
        public bool Enabled { get; }
        public string PickingMode { get; }
        public bool Focusable { get; }
        public bool Focused { get; }
        public string Text { get; }
        public string Tip { get; }
        public string BindingPath { get; }
        public JsonValue Value { get; }
        public JsonValue Data { get; }
        public IReadOnlyList<string> Drag { get; }
        public string Image { get; }
        public bool? TextTruncated { get; }

        public ElementFact(
            string at,
            string name,
            string type,
            IReadOnlyList<string> cls,
            RectF worldBound,
            bool visible,
            string display,
            float opacity,
            bool enabled,
            string pickingMode,
            bool focusable,
            bool focused,
            string text = null,
            string tip = null,
            string bindingPath = null,
            JsonValue value = null,
            JsonValue data = null,
            IReadOnlyList<string> drag = null,
            string image = null,
            bool? textTruncated = null)
        {
            if (at == null) throw new ArgumentNullException(nameof(at));
            if (string.IsNullOrEmpty(type)) throw new ArgumentException("Element type must be non-empty.", nameof(type));
            if (string.IsNullOrEmpty(display)) throw new ArgumentException("Element display must be non-empty.", nameof(display));
            if (string.IsNullOrEmpty(pickingMode)) throw new ArgumentException("Element pickingMode must be non-empty.", nameof(pickingMode));

            At = at;
            Name = name ?? string.Empty;
            Type = type;
            Cls = CopyStrings(cls);
            WorldBound = worldBound;
            Visible = visible;
            Display = display;
            Opacity = opacity;
            Enabled = enabled;
            PickingMode = pickingMode;
            Focusable = focusable;
            Focused = focused;
            Text = text;
            Tip = tip;
            BindingPath = bindingPath;
            Value = value;
            Data = data;
            Drag = drag != null ? CopyStrings(drag) : null;
            Image = image;
            TextTruncated = textTruncated;
        }

        static IReadOnlyList<string> CopyStrings(IReadOnlyList<string> source)
        {
            if (source == null || source.Count == 0) return Array.Empty<string>();
            var copy = new string[source.Count];
            for (var i = 0; i < source.Count; i++)
                copy[i] = source[i] ?? string.Empty;
            return copy;
        }

        public JsonValue ToJson()
        {
            var clsJson = new List<JsonValue>(Cls.Count);
            for (var i = 0; i < Cls.Count; i++) clsJson.Add(JsonValue.FromString(Cls[i]));

            var b = new JsonObjectBuilder()
                .Set("at", At)
                .Set("name", Name)
                .Set("type", Type)
                .Set("cls", JsonValue.FromArray(clsJson))
                .Set("worldBound", WorldBound.ToJson())
                .Set("visible", Visible)
                .Set("display", Display)
                .Set("opacity", Opacity)
                .Set("enabled", Enabled)
                .Set("pickingMode", PickingMode)
                .Set("focusable", Focusable)
                .Set("focused", Focused)
                .Set("text", Text != null ? JsonValue.FromString(Text) : JsonValue.Null)
                .Set("tip", Tip != null ? JsonValue.FromString(Tip) : JsonValue.Null)
                .Set("bindingPath", BindingPath != null ? JsonValue.FromString(BindingPath) : JsonValue.Null)
                .Set("value", Value ?? JsonValue.Null);

            if (Data != null) b.Set("data", Data);
            if (Drag != null)
            {
                var dragJson = new List<JsonValue>(Drag.Count);
                for (var i = 0; i < Drag.Count; i++) dragJson.Add(JsonValue.FromString(Drag[i]));
                b.Set("drag", JsonValue.FromArray(dragJson));
            }
            if (Image != null) b.Set("image", Image);
            if (TextTruncated.HasValue) b.Set("textTruncated", TextTruncated.Value);

            return b.Build();
        }
    }

    public sealed class FrameFact
    {
        public string Path { get; }
        public int Width { get; }
        public int Height { get; }

        public FrameFact(string path, int width, int height)
        {
            if (string.IsNullOrEmpty(path)) throw new ArgumentException("Frame path must be non-empty.", nameof(path));
            if (width < 1) throw new ArgumentOutOfRangeException(nameof(width), "Frame width must be >= 1.");
            if (height < 1) throw new ArgumentOutOfRangeException(nameof(height), "Frame height must be >= 1.");
            Path = path;
            Width = width;
            Height = height;
        }

        public JsonValue ToJson() =>
            new JsonObjectBuilder()
                .Set("path", Path)
                .Set("width", Width)
                .Set("height", Height)
                .Build();
    }

    public sealed class ExternalWindowRects
    {
        public RectF? Hierarchy { get; }
        public RectF? Project { get; }
        public bool HasAny => Hierarchy.HasValue || Project.HasValue;

        public ExternalWindowRects(RectF? hierarchy = null, RectF? project = null)
        {
            Hierarchy = hierarchy;
            Project = project;
        }

        public JsonValue ToJson()
        {
            var b = new JsonObjectBuilder();
            if (Hierarchy.HasValue) b.Set("hierarchy", Hierarchy.Value.ToJson());
            if (Project.HasValue) b.Set("project", Project.Value.ToJson());
            return b.Build();
        }
    }

    public sealed class WalkGeometry
    {
        public RectF WindowRect { get; }
        public RectF ViewRect { get; }
        public float TabOffsetY { get; }
        public float PixelsPerPoint { get; }
        public RectF? TargetRect { get; }
        public ExternalWindowRects ExternalWindowRects { get; }

        public WalkGeometry(
            RectF windowRect,
            RectF viewRect,
            float tabOffsetY,
            float pixelsPerPoint,
            RectF? targetRect = null,
            ExternalWindowRects externalWindowRects = null)
        {
            if (!windowRect.IsFinite) throw new ArgumentException("windowRect must be finite.", nameof(windowRect));
            if (!viewRect.IsFinite) throw new ArgumentException("viewRect must be finite.", nameof(viewRect));
            if (float.IsNaN(tabOffsetY) || float.IsInfinity(tabOffsetY) || tabOffsetY < 0f)
                throw new ArgumentOutOfRangeException(nameof(tabOffsetY), "tabOffsetY must be finite and >= 0.");
            if (float.IsNaN(pixelsPerPoint) || float.IsInfinity(pixelsPerPoint) || pixelsPerPoint <= 0f)
                throw new ArgumentOutOfRangeException(nameof(pixelsPerPoint), "pixelsPerPoint must be finite and > 0.");
            if (targetRect.HasValue && !targetRect.Value.IsFinite)
                throw new ArgumentException("targetRect must be finite.", nameof(targetRect));

            WindowRect = windowRect;
            ViewRect = viewRect;
            TabOffsetY = tabOffsetY;
            PixelsPerPoint = pixelsPerPoint;
            TargetRect = targetRect;
            ExternalWindowRects = externalWindowRects != null && externalWindowRects.HasAny
                ? externalWindowRects
                : null;
        }

        public JsonValue ToJson()
        {
            var b = new JsonObjectBuilder()
                .Set("windowRect", WindowRect.ToJson())
                .Set("viewRect", ViewRect.ToJson())
                .Set("tabOffsetY", TabOffsetY)
                .Set("pixelsPerPoint", PixelsPerPoint);
            if (TargetRect.HasValue) b.Set("targetRect", TargetRect.Value.ToJson());
            if (ExternalWindowRects != null) b.Set("externalWindowRects", ExternalWindowRects.ToJson());
            return b.Build();
        }
    }

    public sealed class WalkTick
    {
        public const string ProtocolName = "unity-editor-simulator.walk";

        public int Tick { get; }
        public JsonValue Req { get; }
        public JsonValue Answer { get; }
        public FrameFact Frame { get; }
        public WalkGeometry Geometry { get; }
        public long? Ts { get; }

        public WalkTick(int tick, JsonValue req, JsonValue answer, FrameFact frame, WalkGeometry geometry, long? ts = null)
        {
            if (tick < 0) throw new ArgumentOutOfRangeException(nameof(tick), "Tick must be >= 0.");
            if (ts.HasValue && ts.Value < 0) throw new ArgumentOutOfRangeException(nameof(ts), "Timestamp must be >= 0.");
            Req = req ?? throw new ArgumentNullException(nameof(req));
            Answer = answer ?? throw new ArgumentNullException(nameof(answer));
            Frame = frame ?? throw new ArgumentNullException(nameof(frame));
            Geometry = geometry ?? throw new ArgumentNullException(nameof(geometry));
            Tick = tick;
            Ts = ts;
        }

        public JsonValue ToJson()
        {
            var b = new JsonObjectBuilder()
                .Set("protocol", ProtocolName)
                .Set("tick", Tick);
            if (Ts.HasValue) b.Set("ts", Ts.Value);
            return b
                .Set("req", Req)
                .Set("answer", Answer)
                .Set("frame", Frame.ToJson())
                .Set("geometry", Geometry.ToJson())
                .Build();
        }

        public string ToCanonicalJson() => CanonicalJson.Write(ToJson());
    }

    public enum SimulatorResponseKind
    {
        Ok,
        ParseError,
        Refused,
        RuntimeError
    }

    public abstract class SimulatorResponse
    {
        public abstract SimulatorResponseKind Kind { get; }
        public abstract bool IsOk { get; }
        public abstract JsonValue ToJson();
        public string ToCanonicalJson() => CanonicalJson.Write(ToJson());

        public static OkResponse Ok(IReadOnlyDictionary<string, JsonValue> data, SessionState session, int? tick = null) =>
            new OkResponse(data, session, tick);

        public static RefusedResponse Refused(GateRefusal refusal, SessionState session, int? tick = null) =>
            new RefusedResponse(refusal, session, tick);

        public static ParseErrorResponse ParseError(string code, string path, string message) =>
            new ParseErrorResponse(code, path, message);

        public static RuntimeErrorResponse RuntimeError(string code, string errorType, string message, SessionState session = null) =>
            new RuntimeErrorResponse(code, errorType, message, session);

        public sealed class OkResponse : SimulatorResponse
        {
            public IReadOnlyDictionary<string, JsonValue> Data { get; }
            public SessionState Session { get; }
            public int? Tick { get; }
            public double? ElapsedMs { get; }

            public override SimulatorResponseKind Kind => SimulatorResponseKind.Ok;
            public override bool IsOk => true;

            public OkResponse(IReadOnlyDictionary<string, JsonValue> data, SessionState session, int? tick = null, double? elapsedMs = null)
            {
                if (tick.HasValue && tick.Value < 0)
                    throw new ArgumentOutOfRangeException(nameof(tick), "Tick must be >= 0.");
                if (elapsedMs.HasValue && (double.IsNaN(elapsedMs.Value) || double.IsInfinity(elapsedMs.Value) || elapsedMs.Value < 0.0))
                    throw new ArgumentOutOfRangeException(nameof(elapsedMs), "ElapsedMs must be finite and >= 0.");
                Data = data != null
                    ? new Dictionary<string, JsonValue>(data, StringComparer.Ordinal)
                    : new Dictionary<string, JsonValue>(0, StringComparer.Ordinal);
                Session = session ?? throw new ArgumentNullException(nameof(session));
                Tick = tick;
                ElapsedMs = elapsedMs;
            }

            public OkResponse WithTick(int tick) => new OkResponse(Data, Session, tick, ElapsedMs);
            public OkResponse WithElapsedMs(double elapsedMs) => new OkResponse(Data, Session, Tick, SanitizeElapsedMs(elapsedMs));

            public override JsonValue ToJson()
            {
                var b = new JsonObjectBuilder()
                    .Set("ok", true)
                    .Set("status", "ok")
                    .Set("data", JsonValue.FromObject(Data))
                    .Set("session", Session.ToJson());
                if (Tick.HasValue) b.Set("tick", Tick.Value);
                if (ElapsedMs.HasValue) b.Set("elapsedMs", ElapsedMs.Value);
                return b.Build();
            }
        }

        public sealed class RefusedResponse : SimulatorResponse
        {
            public GateRefusal Refusal { get; }
            public SessionState Session { get; }
            public int? Tick { get; }
            public double? ElapsedMs { get; }

            public override SimulatorResponseKind Kind => SimulatorResponseKind.Refused;
            public override bool IsOk => false;

            public RefusedResponse(GateRefusal refusal, SessionState session, int? tick = null, double? elapsedMs = null)
            {
                if (tick.HasValue && tick.Value < 0)
                    throw new ArgumentOutOfRangeException(nameof(tick), "Tick must be >= 0.");
                if (elapsedMs.HasValue && (double.IsNaN(elapsedMs.Value) || double.IsInfinity(elapsedMs.Value) || elapsedMs.Value < 0.0))
                    throw new ArgumentOutOfRangeException(nameof(elapsedMs), "ElapsedMs must be finite and >= 0.");
                Refusal = refusal ?? throw new ArgumentNullException(nameof(refusal));
                Session = session ?? throw new ArgumentNullException(nameof(session));
                Tick = tick;
                ElapsedMs = elapsedMs;
            }

            public RefusedResponse WithTick(int tick) => new RefusedResponse(Refusal, Session, tick, ElapsedMs);
            public RefusedResponse WithElapsedMs(double elapsedMs) => new RefusedResponse(Refusal, Session, Tick, SanitizeElapsedMs(elapsedMs));

            public override JsonValue ToJson()
            {
                var b = new JsonObjectBuilder()
                    .Set("ok", false)
                    .Set("status", "refused")
                    .Set("refused", Refusal.ToJson())
                    .Set("session", Session.ToJson());
                if (Tick.HasValue) b.Set("tick", Tick.Value);
                if (ElapsedMs.HasValue) b.Set("elapsedMs", ElapsedMs.Value);
                return b.Build();
            }
        }

        static double SanitizeElapsedMs(double elapsedMs)
        {
            if (double.IsNaN(elapsedMs) || double.IsInfinity(elapsedMs) || elapsedMs <= 0.0) return 0.0;
            return Math.Round(elapsedMs, 3);
        }

        public sealed class ParseErrorResponse : SimulatorResponse
        {
            public string Code { get; }
            public string Path { get; }
            public string Message { get; }

            public override SimulatorResponseKind Kind => SimulatorResponseKind.ParseError;
            public override bool IsOk => false;

            public ParseErrorResponse(string code, string path, string message)
            {
                Code = string.IsNullOrEmpty(code) ? "parse_error" : code;
                Path = path ?? string.Empty;
                Message = string.IsNullOrEmpty(message) ? "Invalid request." : message;
            }

            public override JsonValue ToJson() =>
                new JsonObjectBuilder()
                    .Set("ok", false)
                    .Set("status", "parse_error")
                    .Set("error", new JsonObjectBuilder()
                        .Set("code", Code)
                        .Set("path", Path)
                        .Set("message", Message)
                        .Build())
                    .Build();
        }

        public sealed class RuntimeErrorResponse : SimulatorResponse
        {
            public string Code { get; }
            public string ErrorType { get; }
            public string Message { get; }
            public SessionState Session { get; }

            public override SimulatorResponseKind Kind => SimulatorResponseKind.RuntimeError;
            public override bool IsOk => false;

            public RuntimeErrorResponse(string code, string errorType, string message, SessionState session = null)
            {
                Code = string.IsNullOrEmpty(code) ? "runtime_error" : code;
                ErrorType = string.IsNullOrEmpty(errorType) ? "Exception" : errorType;
                Message = string.IsNullOrEmpty(message) ? "Runtime error." : message;
                Session = session;
            }

            public override JsonValue ToJson()
            {
                var b = new JsonObjectBuilder()
                    .Set("ok", false)
                    .Set("status", "runtime_error")
                    .Set("error", new JsonObjectBuilder()
                        .Set("code", Code)
                        .Set("type", ErrorType)
                        .Set("message", Message)
                        .Build());
                if (Session != null) b.Set("session", Session.ToJson());
                return b.Build();
            }
        }
    }
}
