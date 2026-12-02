using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace HeBtcd.EditorSimulator.Core
{
    public enum EffectTargetRule
    {
        HitOrRequested,
        CaptureOrHitOrRequested,
        FocusedElement
    }

    public enum EffectKind
    {
        PointerDown,
        PointerUp,
        Click,
        Key,
        Wheel,
        PointerMove,
        DragUpdated,
        DragPerform,
        SetDragVisualModeNone,
        ResetDragPayload,
        ReleasePointerButtonState,
        ReleasePointerCapture,
        ClearImguiHotControl
    }

    public abstract class SimulatorEffect
    {
        public EffectKind Kind { get; }
        public EffectTargetRule TargetRule { get; }
        public Vec2F Point { get; }
        public InputModifiers Mods { get; }

        protected SimulatorEffect(EffectKind kind, EffectTargetRule targetRule, Vec2F point, InputModifiers mods)
        {
            if (!point.IsFinite) throw new ArgumentException("Effect point must be finite.", nameof(point));
            Kind = kind;
            TargetRule = targetRule;
            Point = point;
            Mods = mods;
        }
    }

    public sealed class PointerButtonEffect : SimulatorEffect
    {
        public int Button { get; }
        public int ClickCount { get; }
        public bool UpdatesPointerDeviceState { get; }

        public PointerButtonEffect(EffectKind kind, EffectTargetRule targetRule, Vec2F point, int button, int clickCount, InputModifiers mods, bool updatesPointerDeviceState = true)
            : base(kind, targetRule, point, mods)
        {
            if (kind != EffectKind.PointerDown && kind != EffectKind.PointerUp)
                throw new ArgumentException("PointerButtonEffect kind must be PointerDown or PointerUp.", nameof(kind));
            if (button < 0) throw new ArgumentOutOfRangeException(nameof(button));
            if (clickCount <= 0) throw new ArgumentOutOfRangeException(nameof(clickCount));
            Button = button;
            ClickCount = clickCount;
            UpdatesPointerDeviceState = updatesPointerDeviceState;
        }
    }


    public sealed class ReleasePointerButtonStateEffect : SimulatorEffect
    {
        public int Button { get; }

        public ReleasePointerButtonStateEffect(int button)
            : base(EffectKind.ReleasePointerButtonState, EffectTargetRule.HitOrRequested, new Vec2F(0f, 0f), InputModifiers.None)
        {
            if (button < 0) throw new ArgumentOutOfRangeException(nameof(button));
            Button = button;
        }
    }


    public sealed class ReleasePointerCaptureEffect : SimulatorEffect
    {
        public string Label { get; }

        public ReleasePointerCaptureEffect(string label)
            : base(EffectKind.ReleasePointerCapture, EffectTargetRule.HitOrRequested, new Vec2F(0f, 0f), InputModifiers.None)
        {
            Label = label ?? string.Empty;
        }
    }

    public sealed class ClickEffect : SimulatorEffect
    {
        public int Button { get; }
        public int ClickCount { get; }

        public ClickEffect(EffectTargetRule targetRule, Vec2F point, int button, int clickCount, InputModifiers mods)
            : base(EffectKind.Click, targetRule, point, mods)
        {
            if (button < 0) throw new ArgumentOutOfRangeException(nameof(button));
            if (clickCount <= 0) throw new ArgumentOutOfRangeException(nameof(clickCount));
            Button = button;
            ClickCount = clickCount;
        }
    }

    public sealed class KeyEffect : SimulatorEffect
    {
        public char Character { get; }
        public string KeyCodeName { get; }

        public KeyEffect(EffectTargetRule targetRule, Vec2F point, char character, string keyCodeName, InputModifiers mods)
            : base(EffectKind.Key, targetRule, point, mods)
        {
            if (keyCodeName == null) throw new ArgumentNullException(nameof(keyCodeName));
            Character = character;
            KeyCodeName = keyCodeName;
        }
    }

    public sealed class WheelEffect : SimulatorEffect
    {
        public float Dx { get; }
        public float Dy { get; }

        public WheelEffect(EffectTargetRule targetRule, Vec2F point, float dx, float dy, InputModifiers mods)
            : base(EffectKind.Wheel, targetRule, point, mods)
        {
            Dx = dx;
            Dy = dy;
        }
    }

    public sealed class PointerMoveEffect : SimulatorEffect
    {
        public PointerMoveEffect(EffectTargetRule targetRule, Vec2F point, InputModifiers mods)
            : base(EffectKind.PointerMove, targetRule, point, mods)
        {
        }
    }

    public sealed class DragEventEffect : SimulatorEffect
    {
        public DragEventEffect(EffectKind kind, EffectTargetRule targetRule, Vec2F point, InputModifiers mods)
            : base(kind, targetRule, point, mods)
        {
            if (kind != EffectKind.DragUpdated && kind != EffectKind.DragPerform)
                throw new ArgumentException("DragEventEffect kind must be DragUpdated or DragPerform.", nameof(kind));
        }
    }

    public sealed class SimpleEffect : SimulatorEffect
    {
        public SimpleEffect(EffectKind kind, EffectTargetRule targetRule, Vec2F point, InputModifiers mods)
            : base(kind, targetRule, point, mods)
        {
            if (kind != EffectKind.SetDragVisualModeNone
                && kind != EffectKind.ResetDragPayload
                && kind != EffectKind.ClearImguiHotControl)
                throw new ArgumentException("Unsupported simple effect kind.", nameof(kind));
        }
    }

    public enum DecisionKind
    {
        Answer,
        Refuse,
        Admit
    }

    public abstract class KernelDecision
    {
        public DecisionKind Kind { get; }

        protected KernelDecision(DecisionKind kind)
        {
            Kind = kind;
        }
    }

    public sealed class AnswerDecision : KernelDecision
    {
        public JsonValue Value { get; }

        public AnswerDecision(JsonValue value) : base(DecisionKind.Answer)
        {
            Value = value ?? throw new ArgumentNullException(nameof(value));
        }
    }

    public sealed class RefusalDecision : KernelDecision
    {
        public GateRefusal Refusal { get; }

        public RefusalDecision(GateRefusal refusal) : base(DecisionKind.Refuse)
        {
            Refusal = refusal ?? throw new ArgumentNullException(nameof(refusal));
        }
    }

    public sealed class AdmitDecision : KernelDecision
    {
        public IReadOnlyList<SimulatorEffect> Effects { get; }

        public AdmitDecision(IReadOnlyList<SimulatorEffect> effects) : base(DecisionKind.Admit)
        {
            if (effects == null) throw new ArgumentNullException(nameof(effects));
            var copy = new SimulatorEffect[effects.Count];
            for (var i = 0; i < effects.Count; i++)
                copy[i] = effects[i] ?? throw new ArgumentException("Effects cannot contain null.", nameof(effects));
            Effects = new ReadOnlyCollection<SimulatorEffect>(copy);
        }
    }


    public sealed class FindObservation
    {
        public GateRefusal ResolutionRefusal { get; }
        public IReadOnlyList<ElementFact> Candidates { get; }

        public FindObservation(GateRefusal resolutionRefusal, IReadOnlyList<ElementFact> candidates)
        {
            ResolutionRefusal = resolutionRefusal;
            if (candidates == null) throw new ArgumentNullException(nameof(candidates));
            var copy = new ElementFact[candidates.Count];
            for (var i = 0; i < candidates.Count; i++)
                copy[i] = candidates[i] ?? throw new ArgumentException("Candidates cannot contain null.", nameof(candidates));
            Candidates = new ReadOnlyCollection<ElementFact>(copy);
        }
    }



    public sealed class ItemsObservation
    {
        public GateRefusal ResolutionRefusal { get; }
        public bool IsCollectionView { get; }
        public IReadOnlyList<JsonValue> Items { get; }

        public ItemsObservation(GateRefusal resolutionRefusal, bool isCollectionView, IReadOnlyList<JsonValue> items)
        {
            ResolutionRefusal = resolutionRefusal;
            IsCollectionView = isCollectionView;
            if (items == null) throw new ArgumentNullException(nameof(items));
            var copy = new JsonValue[items.Count];
            for (var i = 0; i < items.Count; i++)
                copy[i] = items[i] ?? JsonValue.Null;
            Items = new ReadOnlyCollection<JsonValue>(copy);
        }
    }

    public sealed class ReleaseObservation
    {
        public bool Carrying { get; }
        public IReadOnlyList<int> PressedButtons { get; }
        public bool HasCapture { get; }
        public string CaptureLabel { get; }
        public bool ImguiHotControl { get; }

        public ReleaseObservation(bool carrying, IReadOnlyList<int> pressedButtons, bool hasCapture, string captureLabel, bool imguiHotControl)
        {
            Carrying = carrying;
            if (pressedButtons == null) throw new ArgumentNullException(nameof(pressedButtons));
            var copy = new int[pressedButtons.Count];
            for (var i = 0; i < pressedButtons.Count; i++)
            {
                if (pressedButtons[i] < 0) throw new ArgumentOutOfRangeException(nameof(pressedButtons));
                copy[i] = pressedButtons[i];
            }
            PressedButtons = new ReadOnlyCollection<int>(copy);
            HasCapture = hasCapture;
            CaptureLabel = captureLabel;
            ImguiHotControl = imguiHotControl;
        }
    }

    public sealed class EventObservation
    {
        public SessionState SessionBefore { get; }
        public GateRefusal ResolutionRefusal { get; }
        public VisibilityInput Visibility { get; }
        public bool HitPresent { get; }
        public bool HitIsTargetOrDescendant { get; }
        public string HitAddressUnderRoot { get; }
        public string HitTypeIfExternal { get; }
        public bool FocusedIsTargetOrDescendant { get; }

        public EventObservation(
            SessionState sessionBefore,
            GateRefusal resolutionRefusal,
            VisibilityInput visibility,
            bool hitPresent,
            bool hitIsTargetOrDescendant,
            string hitAddressUnderRoot,
            string hitTypeIfExternal,
            bool focusedIsTargetOrDescendant)
        {
            SessionBefore = sessionBefore ?? throw new ArgumentNullException(nameof(sessionBefore));
            ResolutionRefusal = resolutionRefusal;
            Visibility = visibility;
            HitPresent = hitPresent;
            HitIsTargetOrDescendant = hitIsTargetOrDescendant;
            HitAddressUnderRoot = hitAddressUnderRoot;
            HitTypeIfExternal = hitTypeIfExternal;
            FocusedIsTargetOrDescendant = focusedIsTargetOrDescendant;
        }
    }

    public static class Kernel
    {



        public static KernelDecision DecideItems(ItemsRequest req, ItemsObservation obs)
        {
            if (req == null) throw new ArgumentNullException(nameof(req));
            if (obs == null) throw new ArgumentNullException(nameof(obs));
            if (obs.ResolutionRefusal != null) return new RefusalDecision(obs.ResolutionRefusal);
            if (!obs.IsCollectionView)
            {
                return new RefusalDecision(new GateRefusal(
                    RefusalReason.NotCollectionView,
                    detail: "Element at '" + req.At.Raw + "' is not a BaseVerticalCollectionView."));
            }

            var items = new List<JsonValue>(obs.Items.Count);
            for (var i = 0; i < obs.Items.Count; i++) items.Add(obs.Items[i]);
            var answer = new JsonObjectBuilder()
                .Set("items", JsonValue.FromArray(items))
                .Build();
            return new AnswerDecision(answer);
        }

        public static KernelDecision DecideRelease(ReleaseRequest req, ReleaseObservation obs)
        {
            if (req == null) throw new ArgumentNullException(nameof(req));
            if (obs == null) throw new ArgumentNullException(nameof(obs));

            var effects = new List<SimulatorEffect>();
            if (obs.Carrying)
                effects.Add(new SimpleEffect(EffectKind.ResetDragPayload, EffectTargetRule.HitOrRequested, new Vec2F(0f, 0f), InputModifiers.None));

            var buttons = new List<int>(obs.PressedButtons);
            buttons.Sort();
            for (var i = 0; i < buttons.Count; i++)
                effects.Add(new ReleasePointerButtonStateEffect(buttons[i]));

            if (obs.HasCapture)
                effects.Add(new ReleasePointerCaptureEffect(obs.CaptureLabel));
            if (obs.ImguiHotControl)
                effects.Add(new SimpleEffect(EffectKind.ClearImguiHotControl, EffectTargetRule.HitOrRequested, new Vec2F(0f, 0f), InputModifiers.None));

            return new AdmitDecision(effects);
        }

        public static SimulatorResponse ProjectReleaseResponse(InteractionEvidence evidence)
        {
            if (evidence == null) throw new ArgumentNullException(nameof(evidence));
            var admit = evidence.Decision as AdmitDecision;
            if (admit == null)
            {
                return SimulatorResponse.RuntimeError(
                    "release_projection_error",
                    "UnsupportedDecision",
                    "Release decision did not admit effects.",
                    evidence.SessionAfter);
            }
            if (evidence.Receipts.Count != admit.Effects.Count)
                return SimulatorResponse.RuntimeError("effect_failure", "MissingReceipt", "An admitted release effect has no outcome receipt.", evidence.SessionAfter);

            var released = new List<JsonValue>(admit.Effects.Count);
            for (var i = 0; i < admit.Effects.Count; i++)
            {
                var receipt = evidence.Receipts[i];
                if (receipt.Kind != EffectReceiptKind.Performed)
                    return SimulatorResponse.RuntimeError("effect_failure", receipt.ErrorType ?? receipt.Kind.ToString(), receipt.ErrorMessage ?? "Release effect did not complete.", evidence.SessionAfter);

                var effect = admit.Effects[i];
                if (effect.Kind == EffectKind.ResetDragPayload) released.Add(JsonValue.FromString("drag"));
                else if (effect.Kind == EffectKind.ReleasePointerButtonState) released.Add(JsonValue.FromString("button:" + ((ReleasePointerButtonStateEffect)effect).Button));
                else if (effect.Kind == EffectKind.ReleasePointerCapture) released.Add(JsonValue.FromString("pointer@" + ((ReleasePointerCaptureEffect)effect).Label));
                else if (effect.Kind == EffectKind.ClearImguiHotControl) released.Add(JsonValue.FromString("imgui"));
            }

            var data = new JsonObjectBuilder()
                .Set("released", JsonValue.FromArray(released))
                .BuildDictionary();
            return SimulatorResponse.Ok(data, evidence.SessionAfter);
        }

        public static KernelDecision DecideFind(FindRequest req, FindObservation obs)
        {
            if (req == null) throw new ArgumentNullException(nameof(req));
            if (obs == null) throw new ArgumentNullException(nameof(obs));
            if (obs.ResolutionRefusal != null) return new RefusalDecision(obs.ResolutionRefusal);

            var matches = new List<JsonValue>();
            for (var i = 0; i < obs.Candidates.Count; i++)
            {
                var candidate = obs.Candidates[i];
                if (req.Cls != null && !ContainsOrdinal(candidate.Cls, req.Cls)) continue;
                if (req.Type != null && !string.Equals(candidate.Type, req.Type, StringComparison.Ordinal)) continue;
                if (req.Name != null && !string.Equals(candidate.Name, req.Name, StringComparison.Ordinal)) continue;
                if (req.Data != null && !MatchesDataFilter(candidate.Data, candidate.Drag, req.Data)) continue;
                matches.Add(candidate.ToJson());
            }

            var answer = new JsonObjectBuilder()
                .Set("els", JsonValue.FromArray(matches))
                .Build();
            return new AnswerDecision(answer);
        }

        public static SimulatorResponse ProjectAnswerResponse(InteractionEvidence evidence)
        {
            if (evidence == null) throw new ArgumentNullException(nameof(evidence));

            var refusal = evidence.Decision as RefusalDecision;
            if (refusal != null)
                return SimulatorResponse.Refused(refusal.Refusal, evidence.SessionAfter);

            var answer = evidence.Decision as AnswerDecision;
            if (answer == null || answer.Value.Kind != JsonKind.Object)
            {
                return SimulatorResponse.RuntimeError(
                    "query_projection_error",
                    "UnsupportedDecision",
                    "Query decision did not produce an object answer.",
                    evidence.SessionAfter);
            }

            return SimulatorResponse.Ok(answer.Value.ObjectValue, evidence.SessionAfter);
        }

        static bool ContainsOrdinal(IReadOnlyList<string> values, string expected)
        {
            if (values == null) return false;
            for (var i = 0; i < values.Count; i++)
            {
                if (string.Equals(values[i], expected, StringComparison.Ordinal)) return true;
            }
            return false;
        }

        static bool MatchesDataFilter(JsonValue data, IReadOnlyList<string> carried, string expected)
        {
            if (data != null)
            {
                if (data.Kind == JsonKind.String && string.Equals(data.StringValue, expected, StringComparison.Ordinal))
                    return true;
                if (data.Kind == JsonKind.Array)
                {
                    for (var i = 0; i < data.ArrayValue.Count; i++)
                    {
                        var item = data.ArrayValue[i];
                        if (item.Kind == JsonKind.String && string.Equals(item.StringValue, expected, StringComparison.Ordinal))
                            return true;
                    }
                }
            }
            if (carried != null)
            {
                for (var i = 0; i < carried.Count; i++)
                {
                    if (string.Equals(carried[i], expected, StringComparison.Ordinal))
                        return true;
                }
            }
            return false;
        }

        public static KernelDecision DecideEvent(EventRequest req, EventObservation obs)
        {
            if (req == null) throw new ArgumentNullException(nameof(req));
            if (obs == null) throw new ArgumentNullException(nameof(obs));

            var sessionRefusal = GateMath.CheckSession(req, obs.SessionBefore);
            if (sessionRefusal != null) return new RefusalDecision(sessionRefusal);
            if (obs.ResolutionRefusal != null) return new RefusalDecision(obs.ResolutionRefusal);
            if (obs.Visibility == null)
            {
                return new RefusalDecision(new GateRefusal(
                    RefusalReason.Detached,
                    detail: "Visibility facts are required once resolution succeeds."));
            }

            var visibility = GateMath.CheckVisibility(obs.Visibility);
            if (!visibility.IsOk) return new RefusalDecision(visibility.Refusal);

            var requiresFocus = req.EventType == EventKind.Key || req.EventType == EventKind.Text;
            var hitFocusRefusal = GateMath.CheckHitAndFocus(
                visibility.ResolvedPoint,
                obs.HitPresent,
                obs.HitIsTargetOrDescendant,
                obs.HitAddressUnderRoot,
                obs.HitTypeIfExternal,
                requiresFocus,
                obs.FocusedIsTargetOrDescendant);
            if (hitFocusRefusal != null) return new RefusalDecision(hitFocusRefusal);

            var loweringError = LoweringError(req);
            if (loweringError != null)
            {
                return new RefusalDecision(new GateRefusal(
                    RefusalReason.InvalidAddress,
                    at: visibility.ResolvedPoint,
                    detail: loweringError));
            }

            return new AdmitDecision(LowerEvent(req, visibility.ResolvedPoint));
        }

        static string LoweringError(EventRequest req)
        {
            switch (req.EventType)
            {
                case EventKind.Click:
                    if (req.Button < 0) return "Event 'click' requires a nonnegative button.";
                    if (req.ClickCount <= 0) return "Event 'click' requires a positive clickCount.";
                    return null;
                case EventKind.Down:
                case EventKind.Up:
                    return req.Button < 0 ? "Pointer button events require a nonnegative button." : null;
                case EventKind.Key:
                    return req.Key == null ? "Event 'key' requires a key name." : null;
                case EventKind.Text:
                    return req.Text == null ? "Event 'text' requires text." : null;
                case EventKind.Wheel:
                case EventKind.Hover:
                case EventKind.Move:
                case EventKind.DragUpdated:
                case EventKind.DragPerform:
                    return null;
                default:
                    return "Unknown event kind.";
            }
        }


        public static SimulatorResponse ProjectEventResponse(InteractionEvidence evidence)
        {
            if (evidence == null) throw new ArgumentNullException(nameof(evidence));

            var refusal = evidence.Decision as RefusalDecision;
            if (refusal != null)
                return SimulatorResponse.Refused(refusal.Refusal, evidence.SessionAfter);

            var admit = evidence.Decision as AdmitDecision;
            if (admit == null)
                return SimulatorResponse.RuntimeError("effect_failure", "UnsupportedDecision", "Event decision was neither refusal nor admission.", evidence.SessionAfter);

            EffectReceipt firstFailure = null;
            for (var i = 0; i < evidence.Receipts.Count; i++)
            {
                if (evidence.Receipts[i].Kind != EffectReceiptKind.Performed)
                {
                    firstFailure = evidence.Receipts[i];
                    break;
                }
            }

            if (firstFailure != null || evidence.Receipts.Count != admit.Effects.Count)
            {
                return SimulatorResponse.RuntimeError(
                    "effect_failure",
                    firstFailure != null ? firstFailure.ErrorType : "EffectReceiptMissing",
                    firstFailure != null ? firstFailure.ErrorMessage : "Effect execution stopped before all admitted effects completed.",
                    evidence.SessionAfter);
            }

            var builder = new JsonObjectBuilder();
            if (admit.Effects.Count > 0)
                builder.Set("at", admit.Effects[0].Point.ToJson());

            string dragMode = null;
            for (var i = 0; i < evidence.Receipts.Count; i++)
            {
                if (!(evidence.Receipts[i].Effect is DragEventEffect)) continue;
                if (evidence.Receipts[i].Facts.TryGetValue("dragVisualModeAfter", out var mode) && mode != null)
                    dragMode = mode.StringValue;
            }
            if (dragMode != null)
                builder.Set("mode", dragMode);

            return SimulatorResponse.Ok(builder.BuildDictionary(), evidence.SessionAfter);
        }

        static IReadOnlyList<SimulatorEffect> LowerEvent(EventRequest req, Vec2F at)
        {
            var effects = new List<SimulatorEffect>();
            switch (req.EventType)
            {
                case EventKind.Click:
                    effects.Add(new PointerButtonEffect(EffectKind.PointerDown, EffectTargetRule.HitOrRequested, at, req.Button, req.ClickCount, req.Mods, false));
                    effects.Add(new PointerButtonEffect(EffectKind.PointerUp, EffectTargetRule.HitOrRequested, at, req.Button, req.ClickCount, req.Mods, false));
                    effects.Add(new ClickEffect(EffectTargetRule.HitOrRequested, at, req.Button, req.ClickCount, req.Mods));
                    break;
                case EventKind.Down:
                    effects.Add(new PointerButtonEffect(EffectKind.PointerDown, EffectTargetRule.CaptureOrHitOrRequested, at, req.Button, 1, req.Mods));
                    break;
                case EventKind.Up:
                    effects.Add(new PointerButtonEffect(EffectKind.PointerUp, EffectTargetRule.CaptureOrHitOrRequested, at, req.Button, 1, req.Mods));
                    break;
                case EventKind.Key:
                    effects.Add(new KeyEffect(EffectTargetRule.FocusedElement, at, '\0', req.Key, req.Mods));
                    break;
                case EventKind.Text:
                    var text = req.Text ?? string.Empty;
                    for (var i = 0; i < text.Length; i++)
                        effects.Add(new KeyEffect(EffectTargetRule.FocusedElement, at, text[i], "None", req.Mods));
                    break;
                case EventKind.Wheel:
                    effects.Add(new WheelEffect(EffectTargetRule.HitOrRequested, at, req.Dx, req.Dy, req.Mods));
                    break;
                case EventKind.Hover:
                case EventKind.Move:
                    effects.Add(new PointerMoveEffect(EffectTargetRule.CaptureOrHitOrRequested, at, req.Mods));
                    break;
                case EventKind.DragUpdated:
                    effects.Add(new SimpleEffect(EffectKind.SetDragVisualModeNone, EffectTargetRule.HitOrRequested, at, req.Mods));
                    effects.Add(new DragEventEffect(EffectKind.DragUpdated, EffectTargetRule.CaptureOrHitOrRequested, at, req.Mods));
                    break;
                case EventKind.DragPerform:
                    effects.Add(new SimpleEffect(EffectKind.SetDragVisualModeNone, EffectTargetRule.HitOrRequested, at, req.Mods));
                    effects.Add(new DragEventEffect(EffectKind.DragPerform, EffectTargetRule.CaptureOrHitOrRequested, at, req.Mods));
                    effects.Add(new SimpleEffect(EffectKind.ResetDragPayload, EffectTargetRule.HitOrRequested, at, req.Mods));
                    break;
                default:
                    break;
            }
            return effects;
        }
    }

    public enum EffectReceiptKind
    {
        Performed,
        RejectedBeforeEffect,
        FailedAfterEffect,
        UnknownOutcome
    }

    public sealed class EffectReceipt
    {
        public EffectReceiptKind Kind { get; }
        public SimulatorEffect Effect { get; }
        public IReadOnlyDictionary<string, JsonValue> Facts { get; }
        public string ErrorType { get; }
        public string ErrorMessage { get; }

        EffectReceipt(EffectReceiptKind kind, SimulatorEffect effect, IReadOnlyDictionary<string, JsonValue> facts, string errorType, string errorMessage)
        {
            Kind = kind;
            Effect = effect ?? throw new ArgumentNullException(nameof(effect));
            Facts = CopyFacts(facts);
            ErrorType = errorType;
            ErrorMessage = errorMessage;
        }

        static IReadOnlyDictionary<string, JsonValue> CopyFacts(IReadOnlyDictionary<string, JsonValue> facts)
        {
            var copy = new Dictionary<string, JsonValue>(StringComparer.Ordinal);
            if (facts != null)
            {
                foreach (var kv in facts)
                {
                    if (kv.Key == null) throw new ArgumentException("Fact keys cannot be null.", nameof(facts));
                    copy[kv.Key] = kv.Value ?? JsonValue.Null;
                }
            }
            return new ReadOnlyDictionary<string, JsonValue>(copy);
        }

        public static EffectReceipt Performed(SimulatorEffect effect, IReadOnlyDictionary<string, JsonValue> facts = null) =>
            new EffectReceipt(EffectReceiptKind.Performed, effect, facts, null, null);

        public static EffectReceipt RejectedBeforeEffect(SimulatorEffect effect, string errorType = null, string errorMessage = null, IReadOnlyDictionary<string, JsonValue> facts = null) =>
            new EffectReceipt(EffectReceiptKind.RejectedBeforeEffect, effect, facts, errorType, errorMessage);

        public static EffectReceipt FailedAfterEffect(SimulatorEffect effect, string errorType = null, string errorMessage = null, IReadOnlyDictionary<string, JsonValue> facts = null) =>
            new EffectReceipt(EffectReceiptKind.FailedAfterEffect, effect, facts, errorType, errorMessage);

        public static EffectReceipt UnknownOutcome(SimulatorEffect effect, string errorType = null, string errorMessage = null, IReadOnlyDictionary<string, JsonValue> facts = null) =>
            new EffectReceipt(EffectReceiptKind.UnknownOutcome, effect, facts, errorType, errorMessage);
    }

    public sealed class InteractionEvidence
    {
        public SimulatorRequest Request { get; }
        public SessionState SessionBefore { get; }
        public KernelDecision Decision { get; }
        public IReadOnlyList<EffectReceipt> Receipts { get; }
        public SessionState SessionAfter { get; }

        public InteractionEvidence(
            SimulatorRequest request,
            SessionState sessionBefore,
            KernelDecision decision,
            IReadOnlyList<EffectReceipt> receipts,
            SessionState sessionAfter)
        {
            Request = request ?? throw new ArgumentNullException(nameof(request));
            SessionBefore = sessionBefore ?? throw new ArgumentNullException(nameof(sessionBefore));
            Decision = decision ?? throw new ArgumentNullException(nameof(decision));
            if (receipts == null) throw new ArgumentNullException(nameof(receipts));
            var copy = new EffectReceipt[receipts.Count];
            for (var i = 0; i < receipts.Count; i++)
                copy[i] = receipts[i] ?? throw new ArgumentException("Receipts cannot contain null.", nameof(receipts));
            Receipts = new ReadOnlyCollection<EffectReceipt>(copy);
            SessionAfter = sessionAfter;
        }
    }
}
