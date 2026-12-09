using System;
using System.Collections.Generic;

namespace HeBtcd.EditorSimulator.Core
{
    public enum RequestOp
    {
        Find,
        Items,
        Scroll,
        Pick,
        Select,
        Carry,
        Event,
        Menu,
        Hierarchy,
        Project,
        Release,
        Repaint,
        RecordStart,
        RecordSettle,
        RecordStop,
        Snapshot,
        Resize,
        Focus,
        Settle,
        Lifecycle
    }

    public enum LifecycleAction
    {
        SaveChanges,
        CloseWindow,
        Exit
    }

    public enum EventKind
    {
        Click,
        Down,
        Up,
        Key,
        Text,
        Wheel,
        Hover,
        Move,
        DragUpdated,
        DragPerform
    }

    public sealed class ParseResult<T>
    {
        public bool IsOk { get; }
        public T Value { get; }
        public string ErrorCode { get; }
        public string ErrorPath { get; }
        public string ErrorMessage { get; }

        ParseResult(bool isOk, T value, string errorCode, string errorPath, string errorMessage)
        {
            IsOk = isOk;
            Value = value;
            ErrorCode = errorCode;
            ErrorPath = errorPath;
            ErrorMessage = errorMessage;
        }

        public static ParseResult<T> Ok(T value) =>
            new ParseResult<T>(true, value, null, null, null);

        public static ParseResult<T> Fail(string code, string path, string message) =>
            new ParseResult<T>(false, default(T), code, path ?? string.Empty, message);

        public SimulatorResponse.ParseErrorResponse ToParseErrorResponse() =>
            SimulatorResponse.ParseError(ErrorCode, ErrorPath, ErrorMessage);
    }

    public abstract class SimulatorRequest
    {
        public RequestOp Op { get; }
        public string OpName { get; }
        public JsonValue Id { get; }
        public JsonValue RawJson { get; }

        protected SimulatorRequest(RequestOp op, string opName, JsonValue id, JsonValue rawJson)
        {
            Op = op;
            OpName = opName;
            Id = id;
            RawJson = rawJson;
        }
    }

    public sealed class FindRequest : SimulatorRequest
    {
        public string Cls { get; }
        public string Type { get; }
        public string Name { get; }
        public string Data { get; }
        public ElementAddress Under { get; }

        public FindRequest(JsonValue id, JsonValue rawJson, string cls, string type, string name, string data, ElementAddress under)
            : base(RequestOp.Find, "find", id, rawJson)
        {
            Cls = cls;
            Type = type;
            Name = name;
            Data = data;
            Under = under;
        }
    }

    public sealed class ItemsRequest : SimulatorRequest
    {
        public ElementAddress At { get; }

        public ItemsRequest(JsonValue id, JsonValue rawJson, ElementAddress at)
            : base(RequestOp.Items, "items", id, rawJson)
        {
            At = at;
        }
    }

    public sealed class ScrollRequest : SimulatorRequest
    {
        public ElementAddress At { get; }
        public int Index { get; }

        public ScrollRequest(JsonValue id, JsonValue rawJson, ElementAddress at, int index)
            : base(RequestOp.Scroll, "scroll", id, rawJson)
        {
            At = at;
            Index = index;
        }
    }

    public sealed class PickRequest : SimulatorRequest
    {
        public ElementAddress At { get; }
        public int Index { get; }

        public PickRequest(JsonValue id, JsonValue rawJson, ElementAddress at, int index)
            : base(RequestOp.Pick, "pick", id, rawJson)
        {
            At = at;
            Index = index;
        }
    }

    public sealed class SelectRequest : SimulatorRequest
    {
        public string Gid { get; }
        public ElementAddress At { get; }

        public SelectRequest(JsonValue id, JsonValue rawJson, string gid, ElementAddress at)
            : base(RequestOp.Select, "select", id, rawJson)
        {
            Gid = gid;
            At = at;
        }
    }

    public sealed class CarryRequest : SimulatorRequest
    {
        public IReadOnlyList<string> Data { get; }
        public IReadOnlyList<string> Gids { get; }
        public IReadOnlyList<string> Paths { get; }
        public ElementAddress At { get; }

        public CarryRequest(JsonValue id, JsonValue rawJson, IReadOnlyList<string> data, IReadOnlyList<string> gids, IReadOnlyList<string> paths, ElementAddress at)
            : base(RequestOp.Carry, "carry", id, rawJson)
        {
            Data = data;
            Gids = gids;
            Paths = paths;
            At = at;
        }
    }

    public sealed class EventRequest : SimulatorRequest
    {
        public ElementAddress At { get; }
        public EventKind EventType { get; }
        public Vec2F? Point { get; }
        public Vec2F? LocalPoint { get; }
        public InputModifiers Mods { get; }
        public int Button { get; }
        public int ClickCount { get; }
        public string Key { get; }
        public string Text { get; }
        public float Dx { get; }
        public float Dy { get; }

        public EventRequest(
            JsonValue id,
            JsonValue rawJson,
            ElementAddress at,
            EventKind eventType,
            Vec2F? point,
            Vec2F? localPoint,
            InputModifiers mods,
            int button,
            int clickCount,
            string key,
            string text,
            float dx,
            float dy)
            : base(RequestOp.Event, "event", id, rawJson)
        {
            At = at;
            EventType = eventType;
            Point = point;
            LocalPoint = localPoint;
            Mods = mods;
            Button = button;
            ClickCount = clickCount;
            Key = key;
            Text = text;
            Dx = dx;
            Dy = dy;
        }
    }

    public sealed class MenuRequest : SimulatorRequest
    {
        public ElementAddress At { get; }
        public string Item { get; }
        public Vec2F? Point { get; }
        public Vec2F? LocalPoint { get; }

        public MenuRequest(JsonValue id, JsonValue rawJson, ElementAddress at, string item, Vec2F? point, Vec2F? localPoint)
            : base(RequestOp.Menu, "menu", id, rawJson)
        {
            At = at;
            Item = item;
            Point = point;
            LocalPoint = localPoint;
        }
    }

    public sealed class HierarchyRequest : SimulatorRequest
    {
        public string Gid { get; }
        public bool Perform { get; }

        public HierarchyRequest(JsonValue id, JsonValue rawJson, string gid, bool perform)
            : base(RequestOp.Hierarchy, "hierarchy", id, rawJson)
        {
            Gid = gid;
            Perform = perform;
        }
    }

    public sealed class ProjectRequest : SimulatorRequest
    {
        public string Path { get; }
        public bool Perform { get; }

        public ProjectRequest(JsonValue id, JsonValue rawJson, string path, bool perform)
            : base(RequestOp.Project, "project", id, rawJson)
        {
            Path = path;
            Perform = perform;
        }
    }

    public sealed class ReleaseRequest : SimulatorRequest
    {
        public ReleaseRequest(JsonValue id, JsonValue rawJson)
            : base(RequestOp.Release, "release", id, rawJson) { }
    }

    public sealed class RepaintRequest : SimulatorRequest
    {
        public RepaintRequest(JsonValue id, JsonValue rawJson)
            : base(RequestOp.Repaint, "repaint", id, rawJson) { }
    }

    public sealed class RecordStartRequest : SimulatorRequest
    {
        public string Dir { get; }

        public RecordStartRequest(JsonValue id, JsonValue rawJson, string dir)
            : base(RequestOp.RecordStart, "record.start", id, rawJson)
        {
            Dir = dir;
        }
    }

    public sealed class RecordStopRequest : SimulatorRequest
    {
        public RecordStopRequest(JsonValue id, JsonValue rawJson)
            : base(RequestOp.RecordStop, "record.stop", id, rawJson) { }
    }

    public sealed class RecordSettleRequest : SimulatorRequest
    {
        public RecordSettleRequest(JsonValue id, JsonValue rawJson)
            : base(RequestOp.RecordSettle, "record.settle", id, rawJson) { }
    }

    public sealed class SnapshotRequest : SimulatorRequest
    {
        public string Path { get; }
        public bool IncludeElements { get; }

        public SnapshotRequest(JsonValue id, JsonValue rawJson, string path, bool includeElements)
            : base(RequestOp.Snapshot, "snapshot", id, rawJson)
        {
            Path = path;
            IncludeElements = includeElements;
        }
    }

    public sealed class ResizeRequest : SimulatorRequest
    {
        public float Width { get; }
        public float Height { get; }
        public float? X { get; }
        public float? Y { get; }

        public ResizeRequest(JsonValue id, JsonValue rawJson, float width, float height, float? x, float? y)
            : base(RequestOp.Resize, "resize", id, rawJson)
        {
            Width = width;
            Height = height;
            X = x;
            Y = y;
        }
    }

    public sealed class FocusRequest : SimulatorRequest
    {
        public ElementAddress At { get; }

        public FocusRequest(JsonValue id, JsonValue rawJson, ElementAddress at)
            : base(RequestOp.Focus, "focus", id, rawJson)
        {
            At = at;
        }
    }

    public sealed class SettleRequest : SimulatorRequest
    {
        public double TimeoutMs { get; }
        public double MinMs { get; }
        public int QuietFrames { get; }
        public double HitchThresholdMs { get; }
        public IReadOnlyList<string> Watch { get; }
        public IReadOnlyList<string> WatchData { get; }

        public SettleRequest(
            JsonValue id,
            JsonValue rawJson,
            double timeoutMs,
            double minMs,
            int quietFrames,
            double hitchThresholdMs,
            IReadOnlyList<string> watch,
            IReadOnlyList<string> watchData)
            : base(RequestOp.Settle, "settle", id, rawJson)
        {
            TimeoutMs = timeoutMs;
            MinMs = minMs;
            QuietFrames = quietFrames;
            HitchThresholdMs = hitchThresholdMs;
            Watch = watch;
            WatchData = watchData;
        }
    }

    public sealed class LifecycleRequest : SimulatorRequest
    {
        public LifecycleAction Action { get; }

        public LifecycleRequest(JsonValue id, JsonValue rawJson, LifecycleAction action)
            : base(RequestOp.Lifecycle, "lifecycle", id, rawJson)
        {
            Action = action;
        }
    }

    public static class Protocol
    {
        static readonly HashSet<string> FindFields = new HashSet<string>(StringComparer.Ordinal) { "id", "op", "cls", "type", "name", "data", "under" };
        static readonly HashSet<string> ItemsFields = new HashSet<string>(StringComparer.Ordinal) { "id", "op", "at" };
        static readonly HashSet<string> IndexOpFields = new HashSet<string>(StringComparer.Ordinal) { "id", "op", "at", "index" };
        static readonly HashSet<string> SelectFields = new HashSet<string>(StringComparer.Ordinal) { "id", "op", "gid", "at" };
        static readonly HashSet<string> CarryFields = new HashSet<string>(StringComparer.Ordinal) { "id", "op", "data", "gids", "paths", "at" };
        static readonly HashSet<string> MenuFields = new HashSet<string>(StringComparer.Ordinal) { "id", "op", "at", "item", "point", "localPoint" };
        static readonly HashSet<string> HierarchyFields = new HashSet<string>(StringComparer.Ordinal) { "id", "op", "gid", "perform" };
        static readonly HashSet<string> ProjectFields = new HashSet<string>(StringComparer.Ordinal) { "id", "op", "path", "perform" };
        static readonly HashSet<string> NoArgFields = new HashSet<string>(StringComparer.Ordinal) { "id", "op" };
        static readonly HashSet<string> RecordStartFields = new HashSet<string>(StringComparer.Ordinal) { "id", "op", "dir" };
        static readonly HashSet<string> SnapshotFields = new HashSet<string>(StringComparer.Ordinal) { "id", "op", "path", "includeElements" };
        static readonly HashSet<string> ResizeFields = new HashSet<string>(StringComparer.Ordinal) { "id", "op", "width", "height", "x", "y" };
        static readonly HashSet<string> FocusFields = new HashSet<string>(StringComparer.Ordinal) { "id", "op", "at" };
        static readonly HashSet<string> SettleFields = new HashSet<string>(StringComparer.Ordinal) { "id", "op", "timeoutMs", "minMs", "quietFrames", "hitchThresholdMs", "watch", "watchData" };
        static readonly HashSet<string> LifecycleFields = new HashSet<string>(StringComparer.Ordinal) { "id", "op", "action" };

        static readonly HashSet<string> EventClickFields = new HashSet<string>(StringComparer.Ordinal) { "id", "op", "at", "type", "point", "localPoint", "mods", "button", "clickCount" };
        static readonly HashSet<string> EventDownUpFields = new HashSet<string>(StringComparer.Ordinal) { "id", "op", "at", "type", "point", "localPoint", "mods", "button" };
        static readonly HashSet<string> EventMotionFields = new HashSet<string>(StringComparer.Ordinal) { "id", "op", "at", "type", "point", "localPoint", "mods" };
        static readonly HashSet<string> EventWheelFields = new HashSet<string>(StringComparer.Ordinal) { "id", "op", "at", "type", "point", "localPoint", "mods", "dx", "dy" };
        static readonly HashSet<string> EventKeyFields = new HashSet<string>(StringComparer.Ordinal) { "id", "op", "at", "type", "key", "point", "localPoint", "mods" };
        static readonly HashSet<string> EventTextFields = new HashSet<string>(StringComparer.Ordinal) { "id", "op", "at", "type", "text", "point", "localPoint", "mods" };

        public static bool IsRecordedOp(RequestOp op)
        {
            switch (op)
            {
                case RequestOp.Scroll:
                case RequestOp.Pick:
                case RequestOp.Select:
                case RequestOp.Carry:
                case RequestOp.Event:
                case RequestOp.Menu:
                case RequestOp.Hierarchy:
                case RequestOp.Project:
                case RequestOp.Release:
                case RequestOp.Resize:
                case RequestOp.Focus:
                    return true;
                default:
                    return false;
            }
        }

        public static ParseResult<SimulatorRequest> ParseRequest(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
                return ParseResult<SimulatorRequest>.Fail("empty_input", "", "Request JSON cannot be empty.");

            if (!CanonicalJson.TryParse(json, out var root, out var jsonError))
                return ParseResult<SimulatorRequest>.Fail(jsonError.Code, "", jsonError.Message);

            return ParseRequest(root);
        }

        public static ParseResult<SimulatorRequest> ParseRequest(JsonValue root)
        {
            if (root == null || root.Kind != JsonKind.Object)
                return ParseResult<SimulatorRequest>.Fail("invalid_type", "", "Request must be a JSON object.");

            var obj = root.ObjectValue;
            JsonValue id = null;
            if (obj.TryGetValue("id", out var idRaw))
            {
                if (!IsValidRequestId(idRaw))
                    return ParseResult<SimulatorRequest>.Fail("invalid_id", "/id", "Field 'id' must be a non-empty string or integer.");
                id = idRaw;
            }

            if (!obj.TryGetValue("op", out var opVal) || opVal.Kind != JsonKind.String || string.IsNullOrEmpty(opVal.StringValue))
                return ParseResult<SimulatorRequest>.Fail("missing_or_invalid_op", "/op", "Required string field 'op' is missing or invalid.");

            switch (opVal.StringValue)
            {
                case "find": return ParseFind(obj, id, root);
                case "items": return ParseItems(obj, id, root);
                case "scroll": return ParseIndexOp(obj, id, root, isPick: false);
                case "pick": return ParseIndexOp(obj, id, root, isPick: true);
                case "select": return ParseSelect(obj, id, root);
                case "carry": return ParseCarry(obj, id, root);
                case "event": return ParseEvent(obj, id, root);
                case "menu": return ParseMenu(obj, id, root);
                case "hierarchy": return ParseHierarchy(obj, id, root);
                case "project": return ParseProject(obj, id, root);
                case "release": return ParseNoArg(obj, id, root, RequestOp.Release);
                case "repaint": return ParseNoArg(obj, id, root, RequestOp.Repaint);
                case "record.start": return ParseRecordStart(obj, id, root);
                case "record.settle": return ParseNoArg(obj, id, root, RequestOp.RecordSettle);
                case "record.stop": return ParseNoArg(obj, id, root, RequestOp.RecordStop);
                case "snapshot": return ParseSnapshot(obj, id, root);
                case "resize": return ParseResize(obj, id, root);
                case "focus": return ParseFocus(obj, id, root);
                case "settle": return ParseSettle(obj, id, root);
                case "lifecycle": return ParseLifecycle(obj, id, root);
                default:
                    return ParseResult<SimulatorRequest>.Fail("unknown_op", "/op", "Unknown op '" + opVal.StringValue + "'.");
            }
        }

        public static bool IsValidRequestId(JsonValue value)
        {
            if (value == null) return false;
            if (value.Kind == JsonKind.String) return value.StringValue.Length > 0;
            if (value.Kind == JsonKind.Number) return value.IsIntegral;
            return false;
        }

        static ParseResult<SimulatorRequest> RejectUnknownFields(IReadOnlyDictionary<string, JsonValue> obj, HashSet<string> allowed)
        {
            foreach (var key in obj.Keys)
            {
                if (!allowed.Contains(key))
                    return ParseResult<SimulatorRequest>.Fail("unknown_field", "/" + key, "Unknown field '" + key + "'.");
            }
            return null;
        }

        static ParseResult<SimulatorRequest> ParseFind(IReadOnlyDictionary<string, JsonValue> obj, JsonValue id, JsonValue root)
        {
            var err = RejectUnknownFields(obj, FindFields);
            if (err != null) return err;

            if (!TryGetOptionalNonEmptyString(obj, "cls", out var cls, out err)) return err;
            if (!TryGetOptionalNonEmptyString(obj, "type", out var type, out err)) return err;
            if (!TryGetOptionalNonEmptyString(obj, "name", out var name, out err)) return err;
            if (!TryGetOptionalString(obj, "data", out var data, out err)) return err;
            if (!TryGetOptionalAddress(obj, "under", out var under, out err)) return err;

            return ParseResult<SimulatorRequest>.Ok(new FindRequest(id, root, cls, type, name, data, under));
        }

        static ParseResult<SimulatorRequest> ParseItems(IReadOnlyDictionary<string, JsonValue> obj, JsonValue id, JsonValue root)
        {
            var err = RejectUnknownFields(obj, ItemsFields);
            if (err != null) return err;
            if (!TryGetRequiredAddress(obj, "at", out var at, out err)) return err;
            return ParseResult<SimulatorRequest>.Ok(new ItemsRequest(id, root, at));
        }

        static ParseResult<SimulatorRequest> ParseIndexOp(IReadOnlyDictionary<string, JsonValue> obj, JsonValue id, JsonValue root, bool isPick)
        {
            var err = RejectUnknownFields(obj, IndexOpFields);
            if (err != null) return err;
            if (!TryGetRequiredAddress(obj, "at", out var at, out err)) return err;
            if (!TryGetRequiredInt(obj, "index", 0, int.MaxValue, out var index, out err)) return err;

            return isPick
                ? ParseResult<SimulatorRequest>.Ok(new PickRequest(id, root, at, index))
                : ParseResult<SimulatorRequest>.Ok(new ScrollRequest(id, root, at, index));
        }

        static ParseResult<SimulatorRequest> ParseSelect(IReadOnlyDictionary<string, JsonValue> obj, JsonValue id, JsonValue root)
        {
            var err = RejectUnknownFields(obj, SelectFields);
            if (err != null) return err;
            if (!TryGetRequiredNonEmptyString(obj, "gid", out var gid, out err)) return err;
            if (!TryGetOptionalAddress(obj, "at", out var at, out err)) return err;
            return ParseResult<SimulatorRequest>.Ok(new SelectRequest(id, root, gid, at));
        }

        static ParseResult<SimulatorRequest> ParseCarry(IReadOnlyDictionary<string, JsonValue> obj, JsonValue id, JsonValue root)
        {
            var err = RejectUnknownFields(obj, CarryFields);
            if (err != null) return err;

            if (!TryGetOptionalStringArray(obj, "data", requireNonEmptyItems: false, out var data, out err)) return err;
            if (!TryGetOptionalStringArray(obj, "gids", requireNonEmptyItems: true, out var gids, out err)) return err;
            if (!TryGetOptionalStringArray(obj, "paths", requireNonEmptyItems: true, out var paths, out err)) return err;
            if (!TryGetOptionalAddress(obj, "at", out var at, out err)) return err;

            if (data.Count == 0 && gids.Count == 0 && paths.Count == 0)
                return ParseResult<SimulatorRequest>.Fail("empty_carry_payload", "", "Op 'carry' requires at least one non-empty array among 'data', 'gids', or 'paths'.");

            return ParseResult<SimulatorRequest>.Ok(new CarryRequest(id, root, data, gids, paths, at));
        }

        static ParseResult<SimulatorRequest> ParseEvent(IReadOnlyDictionary<string, JsonValue> obj, JsonValue id, JsonValue root)
        {
            if (!obj.TryGetValue("type", out var typeVal) || typeVal.Kind != JsonKind.String || string.IsNullOrEmpty(typeVal.StringValue))
                return ParseResult<SimulatorRequest>.Fail("missing_or_invalid_event_type", "/type", "Required string field 'type' is missing or invalid.");

            EventKind kind;
            HashSet<string> allowed;
            switch (typeVal.StringValue)
            {
                case "click": kind = EventKind.Click; allowed = EventClickFields; break;
                case "down": kind = EventKind.Down; allowed = EventDownUpFields; break;
                case "up": kind = EventKind.Up; allowed = EventDownUpFields; break;
                case "hover": kind = EventKind.Hover; allowed = EventMotionFields; break;
                case "move": kind = EventKind.Move; allowed = EventMotionFields; break;
                case "dragupdated": kind = EventKind.DragUpdated; allowed = EventMotionFields; break;
                case "dragperform": kind = EventKind.DragPerform; allowed = EventMotionFields; break;
                case "wheel": kind = EventKind.Wheel; allowed = EventWheelFields; break;
                case "key": kind = EventKind.Key; allowed = EventKeyFields; break;
                case "text": kind = EventKind.Text; allowed = EventTextFields; break;
                default:
                    return ParseResult<SimulatorRequest>.Fail("invalid_event_type", "/type", "Unknown event type '" + typeVal.StringValue + "'.");
            }

            var err = RejectUnknownFields(obj, allowed);
            if (err != null) return err;

            if (!TryGetRequiredAddress(obj, "at", out var at, out err)) return err;
            if (!TryGetOptionalPoints(obj, out var point, out var localPoint, out err)) return err;
            if (!TryGetOptionalModifiers(obj, out var mods, out err)) return err;

            var button = 0;
            var clickCount = 1;
            string key = null;
            string text = null;
            var dx = 0f;
            var dy = 0f;

            switch (kind)
            {
                case EventKind.Click:
                    if (!TryGetOptionalInt(obj, "button", 0, 4, 0, out button, out err)) return err;
                    if (!TryGetOptionalInt(obj, "clickCount", 1, int.MaxValue, 1, out clickCount, out err)) return err;
                    break;
                case EventKind.Down:
                case EventKind.Up:
                    if (!TryGetOptionalInt(obj, "button", 0, 4, 0, out button, out err)) return err;
                    break;
                case EventKind.Key:
                    if (!TryGetRequiredNonEmptyString(obj, "key", out key, out err)) return err;
                    break;
                case EventKind.Text:
                    if (!TryGetRequiredNonEmptyString(obj, "text", out text, out err)) return err;
                    break;
                case EventKind.Wheel:
                    var hasDx = obj.ContainsKey("dx");
                    var hasDy = obj.ContainsKey("dy");
                    if (!hasDx && !hasDy)
                        return ParseResult<SimulatorRequest>.Fail("missing_wheel_delta", "", "Event 'wheel' requires at least one of 'dx' or 'dy'.");
                    if (!TryGetOptionalFloat(obj, "dx", 0f, out dx, out err)) return err;
                    if (!TryGetOptionalFloat(obj, "dy", 0f, out dy, out err)) return err;
                    if (dx == 0f && dy == 0f)
                        return ParseResult<SimulatorRequest>.Fail("zero_wheel_delta", "", "Event 'wheel' delta must be non-zero (dx != 0 or dy != 0).");
                    break;
            }

            return ParseResult<SimulatorRequest>.Ok(
                new EventRequest(id, root, at, kind, point, localPoint, mods, button, clickCount, key, text, dx, dy));
        }

        static ParseResult<SimulatorRequest> ParseMenu(IReadOnlyDictionary<string, JsonValue> obj, JsonValue id, JsonValue root)
        {
            var err = RejectUnknownFields(obj, MenuFields);
            if (err != null) return err;
            if (!TryGetRequiredAddress(obj, "at", out var at, out err)) return err;
            if (!TryGetOptionalNonEmptyString(obj, "item", out var item, out err)) return err;
            if (!TryGetOptionalPoints(obj, out var point, out var localPoint, out err)) return err;
            return ParseResult<SimulatorRequest>.Ok(new MenuRequest(id, root, at, item, point, localPoint));
        }

        static ParseResult<SimulatorRequest> ParseHierarchy(IReadOnlyDictionary<string, JsonValue> obj, JsonValue id, JsonValue root)
        {
            var err = RejectUnknownFields(obj, HierarchyFields);
            if (err != null) return err;
            if (!TryGetOptionalNonEmptyString(obj, "gid", out var gid, out err)) return err;
            if (!TryGetRequiredBool(obj, "perform", out var perform, out err)) return err;
            return ParseResult<SimulatorRequest>.Ok(new HierarchyRequest(id, root, gid, perform));
        }

        static ParseResult<SimulatorRequest> ParseProject(IReadOnlyDictionary<string, JsonValue> obj, JsonValue id, JsonValue root)
        {
            var err = RejectUnknownFields(obj, ProjectFields);
            if (err != null) return err;
            if (!TryGetRequiredNonEmptyString(obj, "path", out var path, out err)) return err;
            if (!TryGetRequiredBool(obj, "perform", out var perform, out err)) return err;
            return ParseResult<SimulatorRequest>.Ok(new ProjectRequest(id, root, path, perform));
        }

        static ParseResult<SimulatorRequest> ParseNoArg(IReadOnlyDictionary<string, JsonValue> obj, JsonValue id, JsonValue root, RequestOp op)
        {
            var err = RejectUnknownFields(obj, NoArgFields);
            if (err != null) return err;
            switch (op)
            {
                case RequestOp.Release: return ParseResult<SimulatorRequest>.Ok(new ReleaseRequest(id, root));
                case RequestOp.Repaint: return ParseResult<SimulatorRequest>.Ok(new RepaintRequest(id, root));
                case RequestOp.RecordSettle: return ParseResult<SimulatorRequest>.Ok(new RecordSettleRequest(id, root));
                case RequestOp.RecordStop: return ParseResult<SimulatorRequest>.Ok(new RecordStopRequest(id, root));
                default: throw new ArgumentOutOfRangeException(nameof(op));
            }
        }

        static ParseResult<SimulatorRequest> ParseRecordStart(IReadOnlyDictionary<string, JsonValue> obj, JsonValue id, JsonValue root)
        {
            var err = RejectUnknownFields(obj, RecordStartFields);
            if (err != null) return err;
            if (!TryGetRequiredNonEmptyString(obj, "dir", out var dir, out err)) return err;
            return ParseResult<SimulatorRequest>.Ok(new RecordStartRequest(id, root, dir));
        }

        static ParseResult<SimulatorRequest> ParseSnapshot(IReadOnlyDictionary<string, JsonValue> obj, JsonValue id, JsonValue root)
        {
            var err = RejectUnknownFields(obj, SnapshotFields);
            if (err != null) return err;
            if (!TryGetOptionalNonEmptyString(obj, "path", out var path, out err)) return err;
            if (!TryGetOptionalBool(obj, "includeElements", false, out var includeElements, out err)) return err;
            return ParseResult<SimulatorRequest>.Ok(new SnapshotRequest(id, root, path, includeElements));
        }

        static ParseResult<SimulatorRequest> ParseResize(IReadOnlyDictionary<string, JsonValue> obj, JsonValue id, JsonValue root)
        {
            var err = RejectUnknownFields(obj, ResizeFields);
            if (err != null) return err;
            if (!TryGetRequiredPositiveFloat(obj, "width", out var width, out err)) return err;
            if (!TryGetRequiredPositiveFloat(obj, "height", out var height, out err)) return err;
            if (!TryGetOptionalNullableFloat(obj, "x", out var x, out err)) return err;
            if (!TryGetOptionalNullableFloat(obj, "y", out var y, out err)) return err;
            return ParseResult<SimulatorRequest>.Ok(new ResizeRequest(id, root, width, height, x, y));
        }

        static ParseResult<SimulatorRequest> ParseFocus(IReadOnlyDictionary<string, JsonValue> obj, JsonValue id, JsonValue root)
        {
            var err = RejectUnknownFields(obj, FocusFields);
            if (err != null) return err;
            if (!TryGetRequiredAddress(obj, "at", out var at, out err)) return err;
            return ParseResult<SimulatorRequest>.Ok(new FocusRequest(id, root, at));
        }

        static ParseResult<SimulatorRequest> ParseSettle(IReadOnlyDictionary<string, JsonValue> obj, JsonValue id, JsonValue root)
        {
            var err = RejectUnknownFields(obj, SettleFields);
            if (err != null) return err;
            if (!TryGetOptionalDouble(obj, "timeoutMs", 2000.0, exclusiveMin: true, 0.0, out var timeoutMs, out err)) return err;
            if (!TryGetOptionalDouble(obj, "minMs", 0.0, exclusiveMin: false, 0.0, out var minMs, out err)) return err;
            if (minMs > timeoutMs)
                return ParseResult<SimulatorRequest>.Fail("out_of_range", "/minMs", "Field 'minMs' cannot exceed 'timeoutMs'.");
            if (!TryGetOptionalInt(obj, "quietFrames", 1, 1000, 3, out var quietFrames, out err)) return err;
            if (!TryGetOptionalDouble(obj, "hitchThresholdMs", 50.0, exclusiveMin: true, 0.0, out var hitchThresholdMs, out err)) return err;
            if (!TryGetOptionalStringArray(obj, "watch", true, out var watch, out err)) return err;
            if (!TryGetOptionalStringArray(obj, "watchData", true, out var watchData, out err)) return err;
            return ParseResult<SimulatorRequest>.Ok(new SettleRequest(id, root, timeoutMs, minMs, quietFrames, hitchThresholdMs, watch, watchData));
        }

        static ParseResult<SimulatorRequest> ParseLifecycle(IReadOnlyDictionary<string, JsonValue> obj, JsonValue id, JsonValue root)
        {
            var err = RejectUnknownFields(obj, LifecycleFields);
            if (err != null) return err;
            if (!TryGetRequiredNonEmptyString(obj, "action", out var rawAction, out err)) return err;
            LifecycleAction action;
            switch (rawAction)
            {
                case "save_changes": action = LifecycleAction.SaveChanges; break;
                case "close_window": action = LifecycleAction.CloseWindow; break;
                case "exit": action = LifecycleAction.Exit; break;
                default:
                    return ParseResult<SimulatorRequest>.Fail("invalid_action", "/action", "Unsupported lifecycle action '" + rawAction + "'.");
            }
            return ParseResult<SimulatorRequest>.Ok(new LifecycleRequest(id, root, action));
        }

        static bool TryGetOptionalDouble(IReadOnlyDictionary<string, JsonValue> obj, string field, double defaultValue, bool exclusiveMin, double min, out double value, out ParseResult<SimulatorRequest> err)
        {
            if (!obj.TryGetValue(field, out var raw))
            {
                value = defaultValue;
                err = null;
                return true;
            }
            if (raw.Kind != JsonKind.Number)
            {
                value = 0.0;
                err = ParseResult<SimulatorRequest>.Fail("invalid_number", "/" + field, "Field '" + field + "' must be a finite number.");
                return false;
            }
            var d = raw.NumberValue;
            if (double.IsNaN(d) || double.IsInfinity(d))
            {
                value = 0.0;
                err = ParseResult<SimulatorRequest>.Fail("non_finite_number", "/" + field, "Field '" + field + "' must be finite.");
                return false;
            }
            if (exclusiveMin ? d <= min : d < min)
            {
                value = 0.0;
                err = ParseResult<SimulatorRequest>.Fail("out_of_range", "/" + field, "Field '" + field + "' is out of range.");
                return false;
            }
            value = d;
            err = null;
            return true;
        }

        static bool TryGetRequiredPositiveFloat(IReadOnlyDictionary<string, JsonValue> obj, string field, out float value, out ParseResult<SimulatorRequest> err)
        {
            if (!obj.TryGetValue(field, out var raw) || raw.Kind != JsonKind.Number)
            {
                value = 0f;
                err = ParseResult<SimulatorRequest>.Fail("invalid_number", "/" + field, "Required field '" + field + "' must be a positive finite number.");
                return false;
            }
            var f = (float)raw.NumberValue;
            if (float.IsNaN(f) || float.IsInfinity(f) || f <= 0f)
            {
                value = 0f;
                err = ParseResult<SimulatorRequest>.Fail("invalid_dimension", "/" + field, "Required field '" + field + "' must be finite and > 0.");
                return false;
            }
            value = f;
            err = null;
            return true;
        }

        static bool TryGetOptionalNullableFloat(IReadOnlyDictionary<string, JsonValue> obj, string field, out float? value, out ParseResult<SimulatorRequest> err)
        {
            if (!obj.TryGetValue(field, out var raw))
            {
                value = null;
                err = null;
                return true;
            }
            if (raw.Kind != JsonKind.Number)
            {
                value = null;
                err = ParseResult<SimulatorRequest>.Fail("invalid_number", "/" + field, "Field '" + field + "' must be a finite number.");
                return false;
            }
            var f = (float)raw.NumberValue;
            if (float.IsNaN(f) || float.IsInfinity(f))
            {
                value = null;
                err = ParseResult<SimulatorRequest>.Fail("non_finite_number", "/" + field, "Field '" + field + "' must be finite.");
                return false;
            }
            value = f;
            err = null;
            return true;
        }

        static bool TryGetRequiredNonEmptyString(IReadOnlyDictionary<string, JsonValue> obj, string field, out string value, out ParseResult<SimulatorRequest> err)
        {
            if (!obj.TryGetValue(field, out var raw) || raw.Kind != JsonKind.String || raw.StringValue.Length == 0)
            {
                value = null;
                err = ParseResult<SimulatorRequest>.Fail("missing_or_invalid_field", "/" + field, "Field '" + field + "' must be a non-empty string.");
                return false;
            }
            value = raw.StringValue;
            err = null;
            return true;
        }

        static bool TryGetOptionalNonEmptyString(IReadOnlyDictionary<string, JsonValue> obj, string field, out string value, out ParseResult<SimulatorRequest> err)
        {
            if (!obj.TryGetValue(field, out var raw))
            {
                value = null;
                err = null;
                return true;
            }
            if (raw.Kind != JsonKind.String || raw.StringValue.Length == 0)
            {
                value = null;
                err = ParseResult<SimulatorRequest>.Fail("invalid_field", "/" + field, "Field '" + field + "' must be a non-empty string.");
                return false;
            }
            value = raw.StringValue;
            err = null;
            return true;
        }

        static bool TryGetOptionalString(IReadOnlyDictionary<string, JsonValue> obj, string field, out string value, out ParseResult<SimulatorRequest> err)
        {
            if (!obj.TryGetValue(field, out var raw))
            {
                value = null;
                err = null;
                return true;
            }
            if (raw.Kind != JsonKind.String)
            {
                value = null;
                err = ParseResult<SimulatorRequest>.Fail("invalid_field", "/" + field, "Field '" + field + "' must be a string.");
                return false;
            }
            value = raw.StringValue;
            err = null;
            return true;
        }

        static bool TryGetRequiredAddress(IReadOnlyDictionary<string, JsonValue> obj, string field, out ElementAddress value, out ParseResult<SimulatorRequest> err)
        {
            if (!obj.TryGetValue(field, out var raw) || raw.Kind != JsonKind.String)
            {
                value = null;
                err = ParseResult<SimulatorRequest>.Fail("missing_or_invalid_address", "/" + field, "Required address field '" + field + "' must be a string.");
                return false;
            }
            if (!ElementAddress.TryParse(raw.StringValue, out value, out var msg))
            {
                err = ParseResult<SimulatorRequest>.Fail("invalid_address_syntax", "/" + field, msg);
                return false;
            }
            err = null;
            return true;
        }

        static bool TryGetOptionalAddress(IReadOnlyDictionary<string, JsonValue> obj, string field, out ElementAddress value, out ParseResult<SimulatorRequest> err)
        {
            if (!obj.TryGetValue(field, out var raw))
            {
                value = null;
                err = null;
                return true;
            }
            if (raw.Kind != JsonKind.String)
            {
                value = null;
                err = ParseResult<SimulatorRequest>.Fail("invalid_address_syntax", "/" + field, "Address field '" + field + "' must be a string.");
                return false;
            }
            if (!ElementAddress.TryParse(raw.StringValue, out value, out var msg))
            {
                err = ParseResult<SimulatorRequest>.Fail("invalid_address_syntax", "/" + field, msg);
                return false;
            }
            err = null;
            return true;
        }

        static bool TryGetRequiredInt(IReadOnlyDictionary<string, JsonValue> obj, string field, int min, int max, out int value, out ParseResult<SimulatorRequest> err)
        {
            if (!obj.TryGetValue(field, out var raw) || !raw.TryGetInt32(out value))
            {
                value = 0;
                err = ParseResult<SimulatorRequest>.Fail("missing_or_invalid_integer", "/" + field, "Field '" + field + "' must be an integer.");
                return false;
            }
            if (value < min || value > max)
            {
                err = ParseResult<SimulatorRequest>.Fail("out_of_range", "/" + field, "Field '" + field + "' must be between " + min + " and " + max + ".");
                return false;
            }
            err = null;
            return true;
        }

        static bool TryGetOptionalInt(IReadOnlyDictionary<string, JsonValue> obj, string field, int min, int max, int defaultValue, out int value, out ParseResult<SimulatorRequest> err)
        {
            if (!obj.TryGetValue(field, out var raw))
            {
                value = defaultValue;
                err = null;
                return true;
            }
            if (!raw.TryGetInt32(out value))
            {
                value = 0;
                err = ParseResult<SimulatorRequest>.Fail("invalid_integer", "/" + field, "Field '" + field + "' must be an integer.");
                return false;
            }
            if (value < min || value > max)
            {
                err = ParseResult<SimulatorRequest>.Fail("out_of_range", "/" + field, "Field '" + field + "' must be between " + min + " and " + max + ".");
                return false;
            }
            err = null;
            return true;
        }

        static bool TryGetRequiredBool(IReadOnlyDictionary<string, JsonValue> obj, string field, out bool value, out ParseResult<SimulatorRequest> err)
        {
            if (!obj.TryGetValue(field, out var raw) || raw.Kind != JsonKind.Bool)
            {
                value = false;
                err = ParseResult<SimulatorRequest>.Fail("missing_or_invalid_bool", "/" + field, "Required boolean field '" + field + "' is missing or invalid.");
                return false;
            }
            value = raw.BoolValue;
            err = null;
            return true;
        }

        static bool TryGetOptionalBool(IReadOnlyDictionary<string, JsonValue> obj, string field, bool defaultValue, out bool value, out ParseResult<SimulatorRequest> err)
        {
            if (!obj.TryGetValue(field, out var raw))
            {
                value = defaultValue;
                err = null;
                return true;
            }
            if (raw.Kind != JsonKind.Bool)
            {
                value = false;
                err = ParseResult<SimulatorRequest>.Fail("invalid_bool", "/" + field, "Field '" + field + "' must be a boolean.");
                return false;
            }
            value = raw.BoolValue;
            err = null;
            return true;
        }

        static bool TryGetOptionalFloat(IReadOnlyDictionary<string, JsonValue> obj, string field, float defaultValue, out float value, out ParseResult<SimulatorRequest> err)
        {
            if (!obj.TryGetValue(field, out var raw))
            {
                value = defaultValue;
                err = null;
                return true;
            }
            if (raw.Kind != JsonKind.Number)
            {
                value = 0f;
                err = ParseResult<SimulatorRequest>.Fail("invalid_number", "/" + field, "Field '" + field + "' must be a finite number.");
                return false;
            }
            var f = (float)raw.NumberValue;
            if (float.IsNaN(f) || float.IsInfinity(f))
            {
                value = 0f;
                err = ParseResult<SimulatorRequest>.Fail("non_finite_number", "/" + field, "Field '" + field + "' must be finite.");
                return false;
            }
            value = f;
            err = null;
            return true;
        }

        static bool TryGetOptionalStringArray(IReadOnlyDictionary<string, JsonValue> obj, string field, bool requireNonEmptyItems, out IReadOnlyList<string> value, out ParseResult<SimulatorRequest> err)
        {
            if (!obj.TryGetValue(field, out var raw))
            {
                value = Array.Empty<string>();
                err = null;
                return true;
            }
            if (raw.Kind != JsonKind.Array)
            {
                value = null;
                err = ParseResult<SimulatorRequest>.Fail("invalid_array", "/" + field, "Field '" + field + "' must be an array of strings.");
                return false;
            }
            var arr = raw.ArrayValue;
            var result = new string[arr.Count];
            for (var i = 0; i < arr.Count; i++)
            {
                var item = arr[i];
                if (item.Kind != JsonKind.String || (requireNonEmptyItems && item.StringValue.Length == 0))
                {
                    value = null;
                    err = ParseResult<SimulatorRequest>.Fail("invalid_array_item", "/" + field + "/" + i,
                        requireNonEmptyItems
                            ? "Item in '" + field + "' must be a non-empty string."
                            : "Item in '" + field + "' must be a string.");
                    return false;
                }
                result[i] = item.StringValue;
            }
            value = result;
            err = null;
            return true;
        }

        static bool TryGetOptionalPoints(IReadOnlyDictionary<string, JsonValue> obj, out Vec2F? point, out Vec2F? localPoint, out ParseResult<SimulatorRequest> err)
        {
            var hasPoint = obj.ContainsKey("point");
            var hasLocal = obj.ContainsKey("localPoint");
            if (hasPoint && hasLocal)
            {
                point = null;
                localPoint = null;
                err = ParseResult<SimulatorRequest>.Fail("conflicting_fields", "", "Fields 'point' and 'localPoint' are mutually exclusive.");
                return false;
            }

            if (!TryGetOptionalPoint2(obj, "point", out point, out err))
            {
                localPoint = null;
                return false;
            }
            if (!TryGetOptionalPoint2(obj, "localPoint", out localPoint, out err))
            {
                point = null;
                return false;
            }
            return true;
        }

        static bool TryGetOptionalPoint2(IReadOnlyDictionary<string, JsonValue> obj, string field, out Vec2F? value, out ParseResult<SimulatorRequest> err)
        {
            if (!obj.TryGetValue(field, out var raw))
            {
                value = null;
                err = null;
                return true;
            }
            if (raw.Kind != JsonKind.Array || raw.ArrayValue.Count != 2)
            {
                value = null;
                err = ParseResult<SimulatorRequest>.Fail("invalid_point", "/" + field, "Field '" + field + "' must be a 2-element number array [x, y].");
                return false;
            }
            var xVal = raw.ArrayValue[0];
            var yVal = raw.ArrayValue[1];
            if (xVal.Kind != JsonKind.Number || yVal.Kind != JsonKind.Number)
            {
                value = null;
                err = ParseResult<SimulatorRequest>.Fail("invalid_point", "/" + field, "Field '" + field + "' elements must be finite numbers.");
                return false;
            }
            var pt = new Vec2F((float)xVal.NumberValue, (float)yVal.NumberValue);
            if (!pt.IsFinite)
            {
                value = null;
                err = ParseResult<SimulatorRequest>.Fail("non_finite_number", "/" + field, "Field '" + field + "' must contain finite numbers.");
                return false;
            }
            value = pt;
            err = null;
            return true;
        }

        static bool TryGetOptionalModifiers(IReadOnlyDictionary<string, JsonValue> obj, out InputModifiers mods, out ParseResult<SimulatorRequest> err)
        {
            mods = InputModifiers.None;
            if (!obj.TryGetValue("mods", out var raw))
            {
                err = null;
                return true;
            }
            if (raw.Kind != JsonKind.Array)
            {
                err = ParseResult<SimulatorRequest>.Fail("invalid_mods", "/mods", "Field 'mods' must be an array of modifier names.");
                return false;
            }
            var arr = raw.ArrayValue;
            for (var i = 0; i < arr.Count; i++)
            {
                var item = arr[i];
                if (item.Kind != JsonKind.String)
                {
                    err = ParseResult<SimulatorRequest>.Fail("invalid_modifier", "/mods/" + i, "Modifier must be a string.");
                    return false;
                }
                switch (item.StringValue)
                {
                    case "ctrl":
                    case "control":
                        mods |= InputModifiers.Control;
                        break;
                    case "shift":
                        mods |= InputModifiers.Shift;
                        break;
                    case "alt":
                        mods |= InputModifiers.Alt;
                        break;
                    case "cmd":
                    case "command":
                        mods |= InputModifiers.Command;
                        break;
                    default:
                        err = ParseResult<SimulatorRequest>.Fail("invalid_modifier", "/mods/" + i, "Unknown modifier '" + item.StringValue + "'.");
                        return false;
                }
            }
            err = null;
            return true;
        }
    }
}
