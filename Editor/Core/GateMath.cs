using System;
using System.Collections.Generic;

namespace HeBtcd.EditorSimulator.Core
{
    public readonly struct VisibilityAncestor
    {
        public bool DisplayNone { get; }
        public bool VisibilityHidden { get; }
        public float Opacity { get; }

        public VisibilityAncestor(bool displayNone, bool visibilityHidden, float opacity)
        {
            DisplayNone = displayNone;
            VisibilityHidden = visibilityHidden;
            Opacity = opacity;
        }

        public bool IsHidden =>
            DisplayNone || VisibilityHidden || float.IsNaN(Opacity) || Opacity <= 0f;
    }

    public sealed class VisibilityInput
    {
        public bool HasPanel { get; }
        public IReadOnlyList<VisibilityAncestor> AncestorChain { get; }
        public RectF TargetWorldBound { get; }
        public IReadOnlyList<RectF> ClipRects { get; }
        public Vec2F? RequestedWorldPoint { get; }
        public bool EnabledInHierarchy { get; }

        public VisibilityInput(
            bool hasPanel,
            IReadOnlyList<VisibilityAncestor> ancestorChain,
            RectF targetWorldBound,
            IReadOnlyList<RectF> clipRects,
            Vec2F? requestedWorldPoint,
            bool enabledInHierarchy)
        {
            HasPanel = hasPanel;
            AncestorChain = ancestorChain ?? Array.Empty<VisibilityAncestor>();
            TargetWorldBound = targetWorldBound;
            ClipRects = clipRects ?? Array.Empty<RectF>();
            RequestedWorldPoint = requestedWorldPoint;
            EnabledInHierarchy = enabledInHierarchy;
        }
    }

    public sealed class VisibilityCheckResult
    {
        public bool IsOk { get; }
        public Vec2F ResolvedPoint { get; }
        public RectF VisibleRect { get; }
        public GateRefusal Refusal { get; }

        VisibilityCheckResult(bool isOk, Vec2F resolvedPoint, RectF visibleRect, GateRefusal refusal)
        {
            IsOk = isOk;
            ResolvedPoint = resolvedPoint;
            VisibleRect = visibleRect;
            Refusal = refusal;
        }

        public static VisibilityCheckResult Ok(Vec2F resolvedPoint, RectF visibleRect) =>
            new VisibilityCheckResult(true, resolvedPoint, visibleRect, null);

        public static VisibilityCheckResult Fail(GateRefusal refusal) =>
            new VisibilityCheckResult(false, default(Vec2F), default(RectF), refusal ?? throw new ArgumentNullException(nameof(refusal)));
    }

    public static class GateMath
    {
        public static RectF Intersect(RectF a, RectF b)
        {
            if (!a.IsFinite || !b.IsFinite)
                return new RectF(0f, 0f, 0f, 0f);
            var xMin = Math.Max(a.XMin, b.XMin);
            var yMin = Math.Max(a.YMin, b.YMin);
            var xMax = Math.Min(a.XMax, b.XMax);
            var yMax = Math.Min(a.YMax, b.YMax);
            var w = xMax - xMin;
            var h = yMax - yMin;
            if (w <= 0f || h <= 0f)
                return new RectF(xMin, yMin, 0f, 0f);
            return new RectF(xMin, yMin, w, h);
        }

        public static RectF ComputeVisibleRect(RectF targetWorldBound, IReadOnlyList<RectF> clipRects)
        {
            var visible = targetWorldBound;
            if (clipRects == null) return visible;
            for (var i = 0; i < clipRects.Count; i++)
                visible = Intersect(visible, clipRects[i]);
            return visible;
        }

        public static float ResolveTabOffsetY(float viewHeight, float windowHeight)
        {
            if (float.IsNaN(viewHeight) || float.IsInfinity(viewHeight)
                || float.IsNaN(windowHeight) || float.IsInfinity(windowHeight))
                return 0f;
            var diff = viewHeight - windowHeight;
            return diff > 0f ? diff : 0f;
        }

        public static VisibilityCheckResult CheckVisibility(VisibilityInput input)
        {
            if (input == null) throw new ArgumentNullException(nameof(input));

            var fallbackAt = input.RequestedWorldPoint.HasValue && input.RequestedWorldPoint.Value.IsFinite
                ? input.RequestedWorldPoint.Value
                : (input.TargetWorldBound.IsFinite ? input.TargetWorldBound.Center : new Vec2F(0f, 0f));

            if (!input.HasPanel)
                return VisibilityCheckResult.Fail(new GateRefusal(RefusalReason.Detached, at: fallbackAt, hasHit: true, hit: null));

            for (var i = 0; i < input.AncestorChain.Count; i++)
            {
                if (input.AncestorChain[i].IsHidden)
                    return VisibilityCheckResult.Fail(new GateRefusal(RefusalReason.Hidden, at: fallbackAt, hasHit: true, hit: null));
            }

            var visible = ComputeVisibleRect(input.TargetWorldBound, input.ClipRects);
            if (visible.IsEmpty)
                return VisibilityCheckResult.Fail(new GateRefusal(RefusalReason.Outside, at: fallbackAt, hasHit: true, hit: null));

            Vec2F resolvedPoint;
            if (input.RequestedWorldPoint.HasValue)
            {
                resolvedPoint = input.RequestedWorldPoint.Value;
                if (!resolvedPoint.IsFinite || !visible.Contains(resolvedPoint))
                    return VisibilityCheckResult.Fail(new GateRefusal(RefusalReason.Outside, at: fallbackAt, hasHit: true, hit: null));
            }
            else
            {
                resolvedPoint = visible.Center;
            }

            if (!input.EnabledInHierarchy)
                return VisibilityCheckResult.Fail(new GateRefusal(RefusalReason.Disabled, at: resolvedPoint, hasHit: true, hit: null));

            return VisibilityCheckResult.Ok(resolvedPoint, visible);
        }

        public static GateRefusal CheckHitAndFocus(
            Vec2F at,
            bool hitPresent,
            bool hitIsTargetOrDescendant,
            string hitAddressUnderRoot,
            string hitTypeIfExternal,
            bool requiresFocus,
            bool focusedIsTargetOrDescendant)
        {
            if (!hitPresent)
                return new GateRefusal(RefusalReason.Outside, at: at, hasHit: true, hit: null);

            if (!hitIsTargetOrDescendant)
                return new GateRefusal(RefusalReason.Covered, at: at, hasHit: true, hit: hitAddressUnderRoot, hitType: hitTypeIfExternal);

            if (requiresFocus && !focusedIsTargetOrDescendant)
                return new GateRefusal(RefusalReason.Unfocused, at: at, hasHit: true, hit: null);

            return null;
        }

        public static SessionFamily FamilyOf(SimulatorRequest req)
        {
            if (req == null) throw new ArgumentNullException(nameof(req));
            switch (req.Op)
            {
                case RequestOp.Carry:
                case RequestOp.Hierarchy:
                case RequestOp.Project:
                    return SessionFamily.Drag;
                case RequestOp.Event:
                    var ev = (EventRequest)req;
                    switch (ev.EventType)
                    {
                        case EventKind.DragUpdated:
                        case EventKind.DragPerform:
                            return SessionFamily.Drag;
                        case EventKind.Click:
                        case EventKind.Down:
                        case EventKind.Up:
                        case EventKind.Hover:
                        case EventKind.Move:
                        case EventKind.Wheel:
                            return SessionFamily.Pointer;
                        default:
                            return SessionFamily.None;
                    }
                default:
                    return SessionFamily.None;
            }
        }

        public static GateRefusal CheckSession(SimulatorRequest req, SessionState active)
        {
            if (req == null) throw new ArgumentNullException(nameof(req));
            if (active == null || !active.HasAny) return null;

            switch (req.Op)
            {
                case RequestOp.Find:
                case RequestOp.Items:
                case RequestOp.Repaint:
                case RequestOp.Snapshot:
                case RequestOp.RecordStart:
                case RequestOp.RecordSettle:
                case RequestOp.RecordStop:
                case RequestOp.Release:
                    return null;
            }

            var family = FamilyOf(req);
            if (family == SessionFamily.Drag)
            {
                if (!active.Pointer && !active.Imgui) return null;
            }
            else if (family == SessionFamily.Pointer)
            {
                if (!active.Drag) return null;
            }

            return new GateRefusal(
                RefusalReason.SessionActive,
                activeSession: active,
                detail: "An input session is active; invoke op 'release' explicitly before switching input families.");
        }
    }
}
