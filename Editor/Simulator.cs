using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using HeBtcd.EditorSimulator.Core;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;
using SessionState = HeBtcd.EditorSimulator.Core.SessionState;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("HeBtcd.EditorSimulator.Tests")]

namespace HeBtcd.EditorSimulator
{
    public interface IElementDataReader
    {
        JsonValue ReadUserData(object userData);
        IReadOnlyList<string> ReadCarried(VisualElement element);
    }

    public sealed class EditorSimulatorSession
    {
        const BindingFlags AnyStatic = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        const BindingFlags AnyInstance = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

        readonly WalkRecorder _recorder = new WalkRecorder();
        readonly HashSet<int> _pressedButtons = new HashSet<int>();
        readonly List<VisualElement> _hoveredChain = new List<VisualElement>();

        readonly FieldInfo _genericDataField;
        readonly MethodInfo _getCapturingElement;
        readonly MethodInfo _releasePointer;
        readonly FieldInfo _windowParentField;
        readonly MethodInfo _viewSendEvent;
        readonly MethodInfo _viewRepaintImmediately;
        readonly PropertyInfo _viewPositionProp;
        readonly Type _pointerDeviceStateType;
        readonly MethodInfo _pressButtonMethod;
        readonly MethodInfo _releaseButtonMethod;
        readonly ConstructorInfo _menuInfoCtor;
        readonly MethodInfo _updateActionStatus;
        readonly MethodInfo _getEntityIdMethod;

        public EditorWindow Window { get; }
        public IElementDataReader DataReader { get; }
        public bool IsRecording => _recorder.Active;
        public string RecordingDir => _recorder.DirectoryPath;

        public EditorSimulatorSession(EditorWindow window, IElementDataReader dataReader = null)
        {
            Window = window ?? throw new ArgumentNullException(nameof(window));
            DataReader = dataReader;

            var uiAssembly = typeof(VisualElement).Assembly;
            var editorAssembly = typeof(EditorWindow).Assembly;
            var guiViewType = editorAssembly.GetType("UnityEditor.GUIView");

            _genericDataField = typeof(DragAndDrop).GetField("s_GenericData", AnyStatic);

            var captureHelperType = uiAssembly.GetType("UnityEngine.UIElements.PointerCaptureHelper");
            _getCapturingElement = captureHelperType?.GetMethod("GetCapturingElement", AnyStatic);
            _releasePointer = captureHelperType?.GetMethod(
                "ReleasePointer",
                AnyStatic,
                null,
                new[] { typeof(IPanel), typeof(int) },
                null);

            _windowParentField = typeof(EditorWindow).GetField("m_Parent", BindingFlags.Instance | BindingFlags.NonPublic);
            _viewSendEvent = guiViewType?.GetMethod("SendEvent", AnyInstance);
            _viewRepaintImmediately = guiViewType?.GetMethod("RepaintImmediately", AnyInstance);
            _viewPositionProp = guiViewType?.GetProperty("position", AnyInstance);

            _pointerDeviceStateType = typeof(PointerId).Assembly.GetType("UnityEngine.UIElements.PointerDeviceState");
            _pressButtonMethod = _pointerDeviceStateType?.GetMethod(
                "PressButton",
                AnyStatic,
                null,
                new[] { typeof(int), typeof(int) },
                null);
            _releaseButtonMethod = _pointerDeviceStateType?.GetMethod(
                "ReleaseButton",
                AnyStatic,
                null,
                new[] { typeof(int), typeof(int) },
                null);

            _menuInfoCtor = typeof(DropdownMenuEventInfo)
                .GetConstructors(AnyInstance)
                .FirstOrDefault(c => c.GetParameters().Length == 1 && c.GetParameters()[0].ParameterType == typeof(EventBase));
            _updateActionStatus = typeof(DropdownMenuAction).GetMethod("UpdateActionStatus", AnyInstance);
            _getEntityIdMethod = typeof(Object).GetMethod("GetEntityId", AnyInstance, null, Type.EmptyTypes, null);
        }

        public string Run(string json) => RunRequest(json).ToCanonicalJson();

        public SimulatorResponse RunRequest(string json)
        {
            var parsed = Protocol.ParseRequest(json);
            if (!parsed.IsOk)
                return parsed.ToParseErrorResponse();
            return Execute(parsed.Value);
        }

        public SimulatorResponse Execute(SimulatorRequest request)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            var sw = Stopwatch.StartNew();

            try
            {
                if (Window == null || Window.rootVisualElement == null)
                {
                    return SimulatorResponse.RuntimeError(
                        "window_unavailable",
                        "InvalidOperationException",
                        "Target EditorWindow is destroyed or has no rootVisualElement.");
                }

                var root = Window.rootVisualElement;
                var sessionBefore = ReadSessionState(root);

                RectF? targetRect = null;
                var shouldRecord = _recorder.Active && Protocol.IsRecordedOp(request.Op);
                if (shouldRecord)
                    targetRect = ReadPreActionTargetRect(root, request);

                SimulatorResponse response;
                var sessionRefusal = GateMath.CheckSession(request, sessionBefore);
                if (sessionRefusal != null)
                {
                    response = SimulatorResponse.Refused(sessionRefusal, sessionBefore);
                }
                else
                {
                    response = DispatchRequest(root, request, sessionBefore);
                }

                sw.Stop();
                if (response is SimulatorResponse.OkResponse okResp)
                    response = okResp.WithElapsedMs(sw.Elapsed.TotalMilliseconds);
                else if (response is SimulatorResponse.RefusedResponse refResp)
                    response = refResp.WithElapsedMs(sw.Elapsed.TotalMilliseconds);

                if (shouldRecord
                    && _recorder.Active
                    && (response.Kind == SimulatorResponseKind.Ok || response.Kind == SimulatorResponseKind.Refused))
                {
                    response = _recorder.RecordTick(Window, request, response, targetRect);
                }

                return response;
            }
            catch (Exception ex)
            {
                if (ex is TargetInvocationException tie && tie.InnerException != null)
                    ex = tie.InnerException;

                var code = ex is MissingMemberException ? "reflection_error" : "runtime_error";
                SessionState session = null;
                if (Window != null && Window.rootVisualElement != null)
                {
                    try { session = ReadSessionState(Window.rootVisualElement); }
                    catch (Exception) { session = null; }
                }

                return SimulatorResponse.RuntimeError(code, ex.GetType().Name, ex.Message, session);
            }
        }

        public SessionState ReadSessionState()
        {
            if (Window == null || Window.rootVisualElement == null)
                return SessionState.Empty;
            return ReadSessionState(Window.rootVisualElement);
        }

        SimulatorResponse DispatchRequest(VisualElement root, SimulatorRequest request, SessionState sessionBefore)
        {
            switch (request.Op)
            {
                case RequestOp.Find:
                    return ExecuteFind(root, (FindRequest)request, sessionBefore);
                case RequestOp.Items:
                    return ExecuteItems(root, (ItemsRequest)request, sessionBefore);
                case RequestOp.Scroll:
                    return ExecuteScroll(root, (ScrollRequest)request, sessionBefore);
                case RequestOp.Pick:
                    return ExecutePick(root, (PickRequest)request, sessionBefore);
                case RequestOp.Select:
                    return ExecuteSelect(root, (SelectRequest)request, sessionBefore);
                case RequestOp.Carry:
                    return ExecuteCarry(root, (CarryRequest)request, sessionBefore);
                case RequestOp.Event:
                    return ExecuteEvent(root, (EventRequest)request, sessionBefore);
                case RequestOp.Menu:
                    return ExecuteMenu(root, (MenuRequest)request, sessionBefore);
                case RequestOp.Hierarchy:
                    return ExecuteHierarchy(root, (HierarchyRequest)request, sessionBefore);
                case RequestOp.Project:
                    return ExecuteProject(root, (ProjectRequest)request, sessionBefore);
                case RequestOp.Release:
                    return ExecuteRelease(root, (ReleaseRequest)request, sessionBefore);
                case RequestOp.Repaint:
                    return ExecuteRepaint(root);
                case RequestOp.RecordStart:
                    return ExecuteRecordStart(root, (RecordStartRequest)request, sessionBefore);
                case RequestOp.RecordSettle:
                    return ExecuteRecordSettle(root, sessionBefore);
                case RequestOp.RecordStop:
                    return ExecuteRecordStop(root, sessionBefore);
                case RequestOp.Snapshot:
                    return ExecuteSnapshot(root, (SnapshotRequest)request);
                case RequestOp.Resize:
                    return ExecuteResize(root, (ResizeRequest)request);
                case RequestOp.Focus:
                    return ExecuteFocus(root, (FocusRequest)request, sessionBefore);
                case RequestOp.Settle:
                    return ExecuteSettleSync(root, (SettleRequest)request);
                case RequestOp.Lifecycle:
                    return ExecuteLifecycle(root, (LifecycleRequest)request);
                default:
                    throw new ArgumentOutOfRangeException(nameof(request), "Unsupported op: " + request.Op);
            }
        }

        SimulatorResponse ExecuteFind(VisualElement root, FindRequest req, SessionState sessionBefore)
        {
            var start = root;
            GateRefusal addrRefusal = null;
            var resolved = req.Under == null || TryResolveElement(root, req.Under, out start, out addrRefusal);

            var candidates = new List<ElementFact>();
            if (resolved)
            {
                var elements = start.Query<VisualElement>().ToList();
                for (var i = 0; i < elements.Count; i++)
                {
                    var e = elements[i];
                    if (req.Cls != null && !e.ClassListContains(req.Cls)) continue;
                    if (req.Type != null && !string.Equals(e.GetType().Name, req.Type, StringComparison.Ordinal)) continue;
                    if (req.Name != null && !string.Equals(e.name, req.Name, StringComparison.Ordinal)) continue;

                    var userData = ReadData(e.userData);
                    var carried = ReadCarried(e);
                    candidates.Add(BuildElementFact(root, e, userData, carried));
                }
            }

            var observation = new FindObservation(addrRefusal, candidates);
            var decision = Kernel.DecideFind(req, observation);
            var evidence = new InteractionEvidence(
                req,
                sessionBefore,
                decision,
                Array.Empty<EffectReceipt>(),
                ReadSessionState(root));
            return Kernel.ProjectAnswerResponse(evidence);
        }

        SimulatorResponse ExecuteItems(VisualElement root, ItemsRequest req, SessionState sessionBefore)
        {
            GateRefusal addrRefusal = null;
            var resolved = TryResolveElement(root, req.At, out var el, out addrRefusal);
            var isCollectionView = resolved && el is BaseVerticalCollectionView;
            var items = new List<JsonValue>();

            if (isCollectionView)
            {
                var view = (BaseVerticalCollectionView)el;
                if (view.itemsSource != null)
                {
                    foreach (var item in view.itemsSource)
                        items.Add(ReadData(item) ?? JsonValue.Null);
                }
            }

            var observation = new ItemsObservation(addrRefusal, isCollectionView, items);
            var decision = Kernel.DecideItems(req, observation);
            var evidence = new InteractionEvidence(
                req,
                sessionBefore,
                decision,
                Array.Empty<EffectReceipt>(),
                ReadSessionState(root));
            return Kernel.ProjectAnswerResponse(evidence);
        }

        SimulatorResponse ExecuteScroll(VisualElement root, ScrollRequest req, SessionState sessionBefore)
        {
            if (!TryResolveElement(root, req.At, out var el, out var addrRefusal))
                return SimulatorResponse.Refused(addrRefusal, sessionBefore);

            if (!(el is BaseVerticalCollectionView view))
            {
                return SimulatorResponse.Refused(
                    new GateRefusal(RefusalReason.NotCollectionView, detail: "Element at '" + req.At.Raw + "' is not a BaseVerticalCollectionView."),
                    sessionBefore);
            }

            if (!Gate(root, view, requiresFocus: false, requestedPoint: null, out var at, out _, out var gateRefusal))
                return SimulatorResponse.Refused(gateRefusal, ReadSessionState(root));

            view.ScrollToItem(req.Index);
            var data = new JsonObjectBuilder()
                .Set("at", at.ToJson())
                .BuildDictionary();
            return SimulatorResponse.Ok(data, ReadSessionState(root));
        }

        SimulatorResponse ExecutePick(VisualElement root, PickRequest req, SessionState sessionBefore)
        {
            if (!TryResolveElement(root, req.At, out var el, out var addrRefusal))
                return SimulatorResponse.Refused(addrRefusal, sessionBefore);

            if (!(el is BaseVerticalCollectionView view))
            {
                return SimulatorResponse.Refused(
                    new GateRefusal(RefusalReason.NotCollectionView, detail: "Element at '" + req.At.Raw + "' is not a BaseVerticalCollectionView."),
                    sessionBefore);
            }

            var row = view.GetRootElementForIndex(req.Index);
            if (row == null)
            {
                return SimulatorResponse.Refused(
                    new GateRefusal(
                        RefusalReason.Outside,
                        at: new Vec2F(0f, 0f),
                        hasHit: true,
                        hit: null,
                        detail: "Row index " + req.Index + " is not realized."),
                    ReadSessionState(root));
            }

            if (!Gate(root, row, requiresFocus: false, requestedPoint: null, out var at, out var picked, out var gateRefusal))
                return SimulatorResponse.Refused(gateRefusal, ReadSessionState(root));

            Click(picked ?? row, ToVector2(at));
            var data = new JsonObjectBuilder()
                .Set("at", at.ToJson())
                .BuildDictionary();
            return SimulatorResponse.Ok(data, ReadSessionState(root));
        }

        SimulatorResponse ExecuteSelect(VisualElement root, SelectRequest req, SessionState sessionBefore)
        {
            VisualElement atEl = null;
            if (req.At != null && !TryResolveElement(root, req.At, out atEl, out var addrRefusal))
                return SimulatorResponse.Refused(addrRefusal, sessionBefore);

            var obj = ResolveGid(req.Gid);
            if (obj == null)
            {
                return SimulatorResponse.Refused(
                    new GateRefusal(RefusalReason.UnresolvedObject, detail: "Could not resolve GlobalObjectId '" + req.Gid + "'."),
                    sessionBefore);
            }

            Selection.activeObject = obj is Component c ? c.gameObject : obj;
            Selection.selectionChanged?.Invoke();

            var builder = new JsonObjectBuilder().Set("gid", req.Gid);
            if (atEl != null)
            {
                var center = ToVec2F(atEl.worldBound.center);
                if (center.IsFinite) builder.Set("at", center.ToJson());
            }
            return SimulatorResponse.Ok(builder.BuildDictionary(), ReadSessionState(root));
        }

        SimulatorResponse ExecuteCarry(VisualElement root, CarryRequest req, SessionState sessionBefore)
        {
            VisualElement atEl = null;
            if (req.At != null && !TryResolveElement(root, req.At, out atEl, out var addrRefusal))
                return SimulatorResponse.Refused(addrRefusal, sessionBefore);

            var resolved = new List<Object>(req.Gids.Count);
            for (var i = 0; i < req.Gids.Count; i++)
            {
                var obj = ResolveGid(req.Gids[i]);
                if (obj == null)
                {
                    return SimulatorResponse.Refused(
                        new GateRefusal(RefusalReason.UnresolvedObject, detail: "Could not resolve GlobalObjectId '" + req.Gids[i] + "'."),
                        sessionBefore);
                }
                resolved.Add(obj);
            }

            DragAndDrop.PrepareStartDrag();
            DragAndDrop.objectReferences = resolved.ToArray();
            DragAndDrop.paths = req.Paths.ToArray();
            if (req.Data.Count > 0)
                DragAndDrop.SetGenericData(req.Data[0], req.Data.ToArray());
            DragAndDrop.visualMode = DragAndDropVisualMode.None;

            var builder = new JsonObjectBuilder();
            if (atEl != null)
            {
                var center = ToVec2F(atEl.worldBound.center);
                if (center.IsFinite) builder.Set("at", center.ToJson());
            }
            return SimulatorResponse.Ok(builder.BuildDictionary(), ReadSessionState(root));
        }

        SimulatorResponse ExecuteEvent(VisualElement root, EventRequest req, SessionState sessionBefore)
        {
            var resolved = TryResolveElement(root, req.At, out var el, out var addrRefusal);
            GateFacts facts = null;
            if (resolved)
            {
                if (req.EventType == EventKind.Key && !Enum.TryParse(req.Key, ignoreCase: false, out KeyCode _))
                    return SimulatorResponse.ParseError("invalid_key_code", "/key", "Unknown UnityEngine.KeyCode '" + req.Key + "'.");

                var requestedPoint = ResolveRequestedPoint(el, req.Point, req.LocalPoint);
                facts = CollectGateFacts(root, el, requestedPoint);
            }

            var observation = new EventObservation(
                sessionBefore,
                addrRefusal,
                facts?.Visibility,
                facts != null && facts.HitPresent,
                facts != null && facts.HitIsTargetOrDescendant,
                facts?.HitAddressUnderRoot,
                facts?.HitTypeIfExternal,
                facts != null && facts.FocusedIsTargetOrDescendant);
            var decision = Kernel.DecideEvent(req, observation);

            if (decision.Kind == DecisionKind.Refuse)
            {
                var sessionAfterRefusal = ReadSessionState(root);
                var refusalEvidence = new InteractionEvidence(
                    req,
                    sessionBefore,
                    decision,
                    Array.Empty<EffectReceipt>(),
                    sessionAfterRefusal);
                return Kernel.ProjectEventResponse(refusalEvidence);
            }

            var effects = decision.Kind == DecisionKind.Admit
                ? ((AdmitDecision)decision).Effects
                : Array.Empty<SimulatorEffect>();
            var receipts = new List<EffectReceipt>(effects.Count);
            VisualElement effectTarget = null;

            for (var i = 0; i < effects.Count; i++)
            {
                var effect = effects[i];
                VisualElement target = null;
                string visualModeBefore = null;
                string visualModeAfter = null;
                var includeDragFacts = IsDragEffect(effect.Kind);

                try
                {
                    if (includeDragFacts) visualModeBefore = DragAndDrop.visualMode.ToString();
                    if (effectTarget == null) effectTarget = ResolveEffectTarget(root, req, el, effect);
                    target = effectTarget;
                    Perform(target, effect);
                    if (includeDragFacts) visualModeAfter = DragAndDrop.visualMode.ToString();
                    receipts.Add(EffectReceipt.Performed(
                        effect,
                        BuildEffectFacts(root, effect, target, visualModeBefore, visualModeAfter)));
                }
                catch (Exception ex)
                {
                    ex = UnwrapInvocation(ex);
                    if (includeDragFacts)
                    {
                        try { visualModeAfter = DragAndDrop.visualMode.ToString(); }
                        catch (Exception) { visualModeAfter = null; }
                    }
                    receipts.Add(EffectReceipt.UnknownOutcome(
                        effect,
                        ex.GetType().Name,
                        ex.Message,
                        BuildEffectFacts(root, effect, target, visualModeBefore, visualModeAfter)));
                    break;
                }
            }

            var sessionAfter = ReadSessionState(root);
            var evidence = new InteractionEvidence(req, sessionBefore, decision, receipts, sessionAfter);

            return Kernel.ProjectEventResponse(evidence);
        }

        sealed class GateFacts
        {
            public VisibilityInput Visibility;
            public VisibilityCheckResult VisibilityResult;
            public VisualElement Picked;
            public bool HitPresent;
            public bool HitIsTargetOrDescendant;
            public string HitAddressUnderRoot;
            public string HitTypeIfExternal;
            public bool FocusedIsTargetOrDescendant;
        }

        static GateFacts CollectGateFacts(VisualElement root, VisualElement element, Vec2F? requestedPoint)
        {
            var panel = element.panel;

            var ancestors = new List<VisibilityAncestor>();
            for (var a = element; a != null; a = a.hierarchy.parent)
            {
                var s = a.resolvedStyle;
                if (s != null)
                {
                    ancestors.Add(new VisibilityAncestor(
                        s.display == DisplayStyle.None,
                        s.visibility == Visibility.Hidden,
                        s.opacity));
                }
            }

            var clips = new List<RectF>();
            for (var a = element.hierarchy.parent; a != null; a = a.hierarchy.parent)
            {
                if (a == root)
                    clips.Add(ToRectF(a.worldBound));
                else if (a is ScrollView sv)
                    clips.Add(ToRectF(sv.contentViewport.worldBound));
                else if (a.style.overflow.value == Overflow.Hidden)
                    clips.Add(ToRectF(a.worldBound));
            }

            var facts = new GateFacts
            {
                Visibility = new VisibilityInput(
                    hasPanel: panel != null,
                    ancestorChain: ancestors,
                    targetWorldBound: ToRectF(element.worldBound),
                    clipRects: clips,
                    requestedWorldPoint: requestedPoint,
                    enabledInHierarchy: element.enabledInHierarchy)
            };
            facts.VisibilityResult = GateMath.CheckVisibility(facts.Visibility);
            if (!facts.VisibilityResult.IsOk)
                return facts;

            facts.Picked = panel.Pick(ToVector2(facts.VisibilityResult.ResolvedPoint));
            facts.HitPresent = facts.Picked != null;
            facts.HitIsTargetOrDescendant = facts.HitPresent && (facts.Picked == element || Under(facts.Picked, element));
            if (facts.HitPresent && !facts.HitIsTargetOrDescendant)
            {
                if (Under(facts.Picked, root))
                    facts.HitAddressUnderRoot = Address(root, facts.Picked);
                else
                    facts.HitTypeIfExternal = facts.Picked.GetType().Name;
            }

            var focused = panel.focusController?.focusedElement as VisualElement;
            facts.FocusedIsTargetOrDescendant = focused != null && (focused == element || Under(focused, element));
            return facts;
        }

        VisualElement ResolveEffectTarget(VisualElement root, EventRequest req, VisualElement requested, SimulatorEffect effect)
        {
            var panel = requested.panel;
            var picked = effect.TargetRule == EffectTargetRule.FocusedElement
                ? null
                : panel.Pick(ToVector2(effect.Point));
            switch (effect.TargetRule)
            {
                case EffectTargetRule.HitOrRequested:
                    return picked ?? requested;
                case EffectTargetRule.CaptureOrHitOrRequested:
                    var capture = IsCaptureEvent(req) ? Captured(root) : null;
                    return capture ?? picked ?? requested;
                case EffectTargetRule.FocusedElement:
                    return panel.focusController?.focusedElement as VisualElement ?? requested;
                default:
                    throw new ArgumentOutOfRangeException(nameof(effect), "Unsupported effect target rule: " + effect.TargetRule);
            }
        }

        static bool IsCaptureEvent(EventRequest req) =>
            req.EventType == EventKind.Down
            || req.EventType == EventKind.Up
            || req.EventType == EventKind.Hover
            || req.EventType == EventKind.Move
            || req.EventType == EventKind.DragUpdated
            || req.EventType == EventKind.DragPerform;

        static bool IsDragEffect(EffectKind kind) =>
            kind == EffectKind.DragUpdated
            || kind == EffectKind.DragPerform
            || kind == EffectKind.SetDragVisualModeNone
            || kind == EffectKind.ResetDragPayload;

        static IReadOnlyDictionary<string, JsonValue> BuildEffectFacts(
            VisualElement root,
            SimulatorEffect effect,
            VisualElement target,
            string visualModeBefore,
            string visualModeAfter)
        {
            var builder = new JsonObjectBuilder()
                .Set("effect", effect.Kind.ToString())
                .Set("targetRule", effect.TargetRule.ToString())
                .Set("point", effect.Point.ToJson());
            if (target != null)
            {
                builder.Set("targetType", target.GetType().Name);
                if (Under(target, root)) builder.Set("target", Address(root, target));
            }
            if (visualModeBefore != null) builder.Set("dragVisualModeBefore", visualModeBefore);
            if (visualModeAfter != null) builder.Set("dragVisualModeAfter", visualModeAfter);
            return builder.BuildDictionary();
        }

        static Exception UnwrapInvocation(Exception ex) =>
            ex is TargetInvocationException tie && tie.InnerException != null ? tie.InnerException : ex;

        void Perform(VisualElement target, SimulatorEffect effect)
        {
            if (target == null) throw new InvalidOperationException("Effect target resolution produced no VisualElement.");

            var at = ToVector2(effect.Point);
            var mods = ToUnityModifiers(effect.Mods);
            switch (effect.Kind)
            {
                case EffectKind.PointerDown:
                {
                    var button = (PointerButtonEffect)effect;
                    if (button.UpdatesPointerDeviceState) PressPointerButton(button.Button);
                    Send(target, PointerDownEvent.GetPooled(Img(EventType.MouseDown, at, button.Button, button.ClickCount, mods)));
                    if (target is IMGUIContainer icDown) SendImgui(icDown, EventType.MouseDown, at, button.Button, button.ClickCount, mods);
                    break;
                }
                case EffectKind.PointerUp:
                {
                    var button = (PointerButtonEffect)effect;
                    if (button.UpdatesPointerDeviceState) ReleasePointerButton(button.Button);
                    Send(target, PointerUpEvent.GetPooled(Img(EventType.MouseUp, at, button.Button, button.ClickCount, mods)));
                    if (target is IMGUIContainer icUp) SendImgui(icUp, EventType.MouseUp, at, button.Button, button.ClickCount, mods);
                    break;
                }
                case EffectKind.Click:
                {
                    var click = (ClickEffect)effect;
                    Send(target, ClickEvent.GetPooled(Img(EventType.MouseUp, at, click.Button, click.ClickCount, mods)));
                    break;
                }
                case EffectKind.Key:
                {
                    var key = (KeyEffect)effect;
                    if (!Enum.TryParse(key.KeyCodeName, ignoreCase: false, out KeyCode keyCode))
                        throw new ArgumentException("Unknown UnityEngine.KeyCode '" + key.KeyCodeName + "'.", nameof(effect));
                    Send(target, KeyDownEvent.GetPooled(key.Character, keyCode, mods));
                    break;
                }
                case EffectKind.Wheel:
                {
                    var wheel = (WheelEffect)effect;
                    var delta = new Vector2((float)wheel.Dx, (float)wheel.Dy);
                    var ev = Img(EventType.ScrollWheel, at, 0, 1, mods);
                    ev.delta = delta;
                    Send(target, WheelEvent.GetPooled(ev));
                    break;
                }
                case EffectKind.PointerMove:
                    UpdateHoverChain(Window.rootVisualElement, target, at, mods);
                    Send(target, PointerMoveEvent.GetPooled(Img(EventType.MouseMove, at, 0, 1, mods)));
                    if (target is IMGUIContainer icMove) SendImgui(icMove, EventType.MouseMove, at, 0, 1, mods);
                    break;
                case EffectKind.SetDragVisualModeNone:
                    DragAndDrop.visualMode = DragAndDropVisualMode.None;
                    break;
                case EffectKind.DragUpdated:
                    Fire(target, at, DragUpdatedEvent.GetPooled(Img(EventType.DragUpdated, at, 0, 1, mods)));
                    break;
                case EffectKind.DragPerform:
                    Fire(target, at, DragPerformEvent.GetPooled(Img(EventType.DragPerform, at, 0, 1, mods)));
                    break;
                case EffectKind.ResetDragPayload:
                    DragAndDrop.PrepareStartDrag();
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(effect), "Unsupported effect kind: " + effect.Kind);
            }
        }

        SimulatorResponse ExecuteMenu(VisualElement root, MenuRequest req, SessionState sessionBefore)
        {
            if (!TryResolveElement(root, req.At, out var el, out var addrRefusal))
                return SimulatorResponse.Refused(addrRefusal, sessionBefore);

            var requestedPoint = ResolveRequestedPoint(el, req.Point, req.LocalPoint);
            if (!Gate(root, el, requiresFocus: false, requestedPoint, out var at, out _, out var gateRefusal))
                return SimulatorResponse.Refused(gateRefusal, ReadSessionState(root));

            if (_menuInfoCtor == null)
                throw new MissingMethodException(typeof(DropdownMenuEventInfo).FullName, ".ctor(EventBase)");
            if (_updateActionStatus == null)
                throw new MissingMethodException(typeof(DropdownMenuAction).FullName, "UpdateActionStatus");

            DropdownMenu menu;
            if (el is ToolbarMenu toolbarMenu)
            {
                menu = toolbarMenu.menu;
                using (var trigger = PointerDownEvent.GetPooled(Img(EventType.MouseDown, ToVector2(at), 0)))
                {
                    var info = _menuInfoCtor.Invoke(new object[] { trigger });
                    foreach (var a in menu.MenuItems().OfType<DropdownMenuAction>())
                        _updateActionStatus.Invoke(a, new[] { info });
                }
            }
            else
            {
                menu = new DropdownMenu();
                using (var trigger = PointerDownEvent.GetPooled(Img(EventType.MouseDown, ToVector2(at), 1)))
                {
                    Send(el, ContextualMenuPopulateEvent.GetPooled(trigger, menu, el, null));
                    var info = _menuInfoCtor.Invoke(new object[] { trigger });
                    foreach (var a in menu.MenuItems().OfType<DropdownMenuAction>())
                        _updateActionStatus.Invoke(a, new[] { info });
                }
            }

            var actions = menu.MenuItems().OfType<DropdownMenuAction>().ToList();
            if (req.Item == null)
            {
                var items = new List<JsonValue>(actions.Count);
                for (var i = 0; i < actions.Count; i++)
                {
                    items.Add(new JsonObjectBuilder()
                        .Set("name", actions[i].name)
                        .Set("status", actions[i].status.ToString())
                        .Build());
                }
                var data = new JsonObjectBuilder()
                    .Set("at", at.ToJson())
                    .Set("items", JsonValue.FromArray(items))
                    .BuildDictionary();
                return SimulatorResponse.Ok(data, ReadSessionState(root));
            }

            var action = actions.FirstOrDefault(a => string.Equals(a.name, req.Item, StringComparison.Ordinal));
            if (action == null)
            {
                return SimulatorResponse.Refused(
                    new GateRefusal(
                        RefusalReason.MissingItem,
                        at: at,
                        hasHit: true,
                        hit: null,
                        item: req.Item,
                        detail: "Menu item '" + req.Item + "' was not found."),
                    ReadSessionState(root));
            }

            if (action.status.HasFlag(DropdownMenuAction.Status.Disabled))
            {
                return SimulatorResponse.Refused(
                    new GateRefusal(RefusalReason.Disabled, at: at, hasHit: true, hit: null, item: req.Item),
                    ReadSessionState(root));
            }

            if (action.status.HasFlag(DropdownMenuAction.Status.Hidden))
            {
                return SimulatorResponse.Refused(
                    new GateRefusal(RefusalReason.Hidden, at: at, hasHit: true, hit: null, item: req.Item),
                    ReadSessionState(root));
            }

            action.Execute();
            var invokeData = new JsonObjectBuilder()
                .Set("at", at.ToJson())
                .Set("item", req.Item)
                .BuildDictionary();
            return SimulatorResponse.Ok(invokeData, ReadSessionState(root));
        }

        SimulatorResponse ExecuteHierarchy(VisualElement root, HierarchyRequest req, SessionState sessionBefore)
        {
            GameObject go = null;
            if (req.Gid != null)
            {
                go = ResolveGid(req.Gid) as GameObject;
                if (go == null)
                {
                    return SimulatorResponse.Refused(
                        new GateRefusal(RefusalReason.UnresolvedObject, detail: "Could not resolve GameObject for GlobalObjectId '" + req.Gid + "'."),
                        sessionBefore);
                }
            }

            var mode = go != null
                ? DropOn("DropOnHierarchyWindow", go, HierarchyDropFlags.DropUpon, go.transform.parent, null, req.Perform)
                : DropOn("DropOnHierarchyWindow", null, HierarchyDropFlags.None, null, null, req.Perform);

            var data = new JsonObjectBuilder()
                .Set("mode", mode.ToString())
                .BuildDictionary();
            return SimulatorResponse.Ok(data, ReadSessionState(root));
        }

        SimulatorResponse ExecuteProject(VisualElement root, ProjectRequest req, SessionState sessionBefore)
        {
            var asset = AssetDatabase.LoadMainAssetAtPath(req.Path);
            var mode = DropOn("DropOnProjectBrowserWindow", asset, HierarchyDropFlags.None, null, req.Path, req.Perform);
            var data = new JsonObjectBuilder()
                .Set("mode", mode.ToString())
                .BuildDictionary();
            return SimulatorResponse.Ok(data, ReadSessionState(root));
        }

        SimulatorResponse ExecuteRelease(VisualElement root, ReleaseRequest req, SessionState sessionBefore)
        {
            var captured = CapturedWithPointerId(root, out var capturedPointerId);
            var captureLabel = captured != null
                ? (Under(captured, root) ? Address(root, captured) : captured.GetType().Name)
                : null;
            var pressed = new List<int>(_pressedButtons);
            var observation = new ReleaseObservation(
                Carrying(),
                pressed,
                captured != null,
                captureLabel,
                GUIUtility.hotControl != 0);

            var decision = Kernel.DecideRelease(req, observation);
            var effects = decision.Kind == DecisionKind.Admit
                ? ((AdmitDecision)decision).Effects
                : Array.Empty<SimulatorEffect>();
            var receipts = new List<EffectReceipt>(effects.Count);

            for (var i = 0; i < effects.Count; i++)
            {
                var effect = effects[i];
                try
                {
                    PerformReleaseEffect(root, effect, capturedPointerId);
                    receipts.Add(EffectReceipt.Performed(effect));
                }
                catch (Exception ex)
                {
                    ex = UnwrapInvocation(ex);
                    receipts.Add(EffectReceipt.UnknownOutcome(effect, ex.GetType().Name, ex.Message));
                    break;
                }
            }

            UpdateHoverChain(root, null, Vector2.zero, EventModifiers.None);

            var evidence = new InteractionEvidence(
                req,
                sessionBefore,
                decision,
                receipts,
                ReadSessionState(root));
            return Kernel.ProjectReleaseResponse(evidence);
        }

        void PerformReleaseEffect(VisualElement root, SimulatorEffect effect, int capturedPointerId)
        {
            switch (effect.Kind)
            {
                case EffectKind.ResetDragPayload:
                    DragAndDrop.PrepareStartDrag();
                    break;
                case EffectKind.ReleasePointerButtonState:
                    ReleasePointerButton(((ReleasePointerButtonStateEffect)effect).Button);
                    break;
                case EffectKind.ReleasePointerCapture:
                {
                    var captured = Captured(root);
                    if (captured == null)
                        throw new InvalidOperationException("Observed pointer capture no longer exists.");

                    var upPoint = captured.worldBound.center;
                    if (float.IsNaN(upPoint.x) || float.IsNaN(upPoint.y))
                        upPoint = Vector2.zero;
                    Send(captured, PointerUpEvent.GetPooled(Img(EventType.MouseUp, upPoint)));
                    if (Captured(root) != null && _releasePointer != null && root.panel != null)
                        _releasePointer.Invoke(null, new object[] { root.panel, capturedPointerId });
                    break;
                }
                case EffectKind.ClearImguiHotControl:
                    GUIUtility.hotControl = 0;
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(effect), "Unsupported release effect kind: " + effect.Kind);
            }
        }

        SimulatorResponse ExecuteRepaint(VisualElement root)
        {
            if (_windowParentField == null)
                throw new MissingFieldException(typeof(EditorWindow).FullName, "m_Parent");
            if (_viewRepaintImmediately == null)
                throw new MissingMethodException("UnityEditor.GUIView", "RepaintImmediately");

            var view = _windowParentField.GetValue(Window);
            if (view == null)
                throw new InvalidOperationException("EditorWindow has no backing GUIView (m_Parent is null).");

            _viewRepaintImmediately.Invoke(view, null);
            var data = new JsonObjectBuilder()
                .Set("repainted", true)
                .BuildDictionary();
            return SimulatorResponse.Ok(data, ReadSessionState(root));
        }

        SimulatorResponse ExecuteRecordStart(VisualElement root, RecordStartRequest req, SessionState sessionBefore)
        {
            if (_recorder.Active)
            {
                return SimulatorResponse.Refused(
                    new GateRefusal(RefusalReason.AlreadyRecording, detail: "Recording is already active at '" + _recorder.DirectoryPath + "'."),
                    sessionBefore);
            }

            _recorder.Start(req.Dir);
            var data = new JsonObjectBuilder()
                .Set("recording", true)
                .Set("dir", _recorder.DirectoryPath)
                .BuildDictionary();
            return SimulatorResponse.Ok(data, ReadSessionState(root));
        }

        SimulatorResponse ExecuteRecordSettle(VisualElement root, SessionState sessionBefore)
        {
            if (!_recorder.Active || _recorder.TickCount == 0)
            {
                return SimulatorResponse.Refused(
                    new GateRefusal(
                        RefusalReason.NotRecording,
                        detail: !_recorder.Active
                            ? "No recording is currently active."
                            : "No recorded tick exists to settle."),
                    sessionBefore);
            }

            var capture = _recorder.SettleLastFrame(Window, out var settledTick);
            var data = new JsonObjectBuilder()
                .Set("tick", settledTick)
                .Set("frame", capture.Frame.ToJson())
                .BuildDictionary();
            return SimulatorResponse.Ok(data, ReadSessionState(root));
        }

        SimulatorResponse ExecuteRecordStop(VisualElement root, SessionState sessionBefore)
        {
            if (!_recorder.Active)
            {
                return SimulatorResponse.Refused(
                    new GateRefusal(RefusalReason.NotRecording, detail: "No recording is currently active."),
                    sessionBefore);
            }

            var summary = _recorder.Stop();
            var data = new JsonObjectBuilder()
                .Set("recording", false)
                .Set("dir", summary.Dir)
                .Set("ticks", summary.Ticks)
                .BuildDictionary();
            return SimulatorResponse.Ok(data, ReadSessionState(root));
        }

        SimulatorResponse ExecuteSnapshot(VisualElement root, SnapshotRequest req)
        {
            var builder = new JsonObjectBuilder();
            if (req.Path != null)
            {
                var capture = _recorder.CaptureFrame(Window, req.Path, req.Path);
                builder.Set("frame", capture.Frame.ToJson());
                builder.Set("geometry", capture.Geometry.ToJson());
            }
            else
            {
                var geometry = _recorder.ReadGeometry(Window);
                builder.Set("geometry", geometry.ToJson());
            }

            if (req.IncludeElements)
            {
                var all = root.Query<VisualElement>().ToList();
                var els = new List<JsonValue>(all.Count);
                for (var i = 0; i < all.Count; i++)
                {
                    var e = all[i];
                    els.Add(BuildElementFact(root, e, ReadData(e.userData), ReadCarried(e)).ToJson());
                }
                builder.Set("els", JsonValue.FromArray(els));
            }

            return SimulatorResponse.Ok(builder.BuildDictionary(), ReadSessionState(root));
        }

        SimulatorResponse ExecuteResize(VisualElement root, ResizeRequest req)
        {
            var cur = Window.position;
            Window.position = new Rect(req.X ?? cur.x, req.Y ?? cur.y, req.Width, req.Height);
            var parent = _windowParentField?.GetValue(Window);
            if (parent != null) _viewRepaintImmediately?.Invoke(parent, null);
            var geom = _recorder.ReadGeometry(Window);
            var data = new JsonObjectBuilder()
                .Set("windowRect", geom.WindowRect.ToJson())
                .Set("viewRect", geom.ViewRect.ToJson())
                .BuildDictionary();
            return SimulatorResponse.Ok(data, ReadSessionState(root));
        }

        SimulatorResponse ExecuteFocus(VisualElement root, FocusRequest req, SessionState sessionBefore)
        {
            if (!TryResolveElement(root, req.At, out var el, out var addrRefusal))
                return SimulatorResponse.Refused(addrRefusal, sessionBefore);

            Window.Focus();
            if (el.focusable) el.Focus();
            var focused = el.panel?.focusController?.focusedElement == el;
            var data = new JsonObjectBuilder()
                .Set("at", Address(root, el))
                .Set("focused", focused)
                .BuildDictionary();
            return SimulatorResponse.Ok(data, ReadSessionState(root));
        }

        SimulatorResponse ExecuteSettleSync(VisualElement root, SettleRequest req)
        {
            var watched = new JsonObjectBuilder();
            for (var i = 0; i < req.Watch.Count; i++)
            {
                var name = req.Watch[i];
                var ok = TrySampleWatchElement(name, out var vis, out var rect);
                watched.Set(name, new JsonObjectBuilder()
                    .Set("found", ok)
                    .Set("seenVisibleFrames", vis ? 1 : 0)
                    .Set("visibleMs", 0.0)
                    .Set("transitions", 0)
                    .Set("maxPosShiftPx", 0.0)
                    .Set("currentlyVisible", vis)
                    .Set("rect", ok ? rect.ToJson() : JsonValue.Null)
                    .Build());
            }

            var watchedData = new JsonObjectBuilder();
            for (var i = 0; i < req.WatchData.Count; i++)
            {
                var name = req.WatchData[i];
                var ok = TrySampleWatchData(name, out _, out var val);
                watchedData.Set(name, new JsonObjectBuilder()
                    .Set("found", ok)
                    .Set("changes", 0)
                    .Set("bounces", 0)
                    .Set("final", val)
                    .Build());
            }

            var data = new JsonObjectBuilder()
                .Set("frames", 0)
                .Set("elapsedMs", 0.0)
                .Set("maxFrameDtMs", 0.0)
                .Set("p95FrameDtMs", 0.0)
                .Set("hitchCount", 0)
                .Set("timedOut", false)
                .Set("errorCount", 0)
                .Set("warningCount", 0)
                .Set("errors", JsonValue.FromArray(Array.Empty<JsonValue>()))
                .Set("warnings", JsonValue.FromArray(Array.Empty<JsonValue>()))
                .Set("watched", watched.Build())
                .Set("watchedData", watchedData.Build())
                .BuildDictionary();
            return SimulatorResponse.Ok(data, ReadSessionState(root));
        }

        SimulatorResponse ExecuteLifecycle(VisualElement root, LifecycleRequest req)
        {
            string actionName;
            switch (req.Action)
            {
                case LifecycleAction.SaveChanges:
                    actionName = "save_changes";
                    Window.SaveChanges();
                    break;
                case LifecycleAction.CloseWindow:
                    actionName = "close_window";
                    Window.Close();
                    break;
                case LifecycleAction.Exit:
                    actionName = "exit";
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(req), "Unsupported lifecycle action: " + req.Action);
            }

            var data = new JsonObjectBuilder()
                .Set("action", actionName)
                .BuildDictionary();
            return SimulatorResponse.Ok(data, Window != null && Window.rootVisualElement != null ? ReadSessionState(Window.rootVisualElement) : SessionState.Empty);
        }

        internal bool TrySampleWatchElement(string name, out bool visible, out RectF rect)
        {
            visible = false;
            rect = default(RectF);
            var root = Window?.rootVisualElement;
            if (root == null || string.IsNullOrEmpty(name)) return false;

            var el = root.Q<VisualElement>(name);
            if (el == null) return false;

            var rawBound = ToRectF(el.worldBound);
            rect = rawBound.IsFinite ? rawBound : new RectF(0f, 0f, 0f, 0f);
            var vis = !rect.IsEmpty;
            if (vis)
            {
                for (var v = el; v != null; v = v.hierarchy.parent)
                {
                    var st = v.resolvedStyle;
                    if (!v.visible || (st != null && (st.display == DisplayStyle.None || st.opacity <= 0f)))
                    {
                        vis = false;
                        break;
                    }
                    if (v == root) break;
                }
            }
            visible = vis;
            return true;
        }

        internal bool TrySampleWatchData(string name, out string canonicalJson, out JsonValue dataVal)
        {
            var root = Window?.rootVisualElement;
            var el = root != null && !string.IsNullOrEmpty(name) ? root.Q<VisualElement>(name) : null;
            if (el == null)
            {
                dataVal = JsonValue.Null;
                canonicalJson = "null";
                return false;
            }
            dataVal = ReadData(el.userData) ?? JsonValue.Null;
            canonicalJson = CanonicalJson.Write(dataVal);
            return true;
        }

        void UpdateHoverChain(VisualElement root, VisualElement leaf, Vector2 at, EventModifiers mods)
        {
            var next = new List<VisualElement>();
            var nextSet = new HashSet<VisualElement>();
            if (leaf != null && leaf.panel != null)
            {
                for (var v = leaf; v != null; v = v.hierarchy.parent)
                {
                    if (nextSet.Add(v)) next.Add(v);
                    if (v == root) break;
                }
            }

            var prevSet = new HashSet<VisualElement>(_hoveredChain);
            for (var i = 0; i < _hoveredChain.Count; i++)
            {
                var prevEl = _hoveredChain[i];
                if (prevEl != null && prevEl.panel != null && !nextSet.Contains(prevEl))
                    Send(prevEl, PointerLeaveEvent.GetPooled(Img(EventType.MouseLeaveWindow, at, 0, 1, mods)));
            }

            for (var i = next.Count - 1; i >= 0; i--)
            {
                var nextEl = next[i];
                if (nextEl != null && nextEl.panel != null && !prevSet.Contains(nextEl))
                    Send(nextEl, PointerEnterEvent.GetPooled(Img(EventType.MouseEnterWindow, at, 0, 1, mods)));
            }

            _hoveredChain.Clear();
            _hoveredChain.AddRange(next);
        }

        bool Gate(
            VisualElement root,
            VisualElement element,
            bool requiresFocus,
            Vec2F? requestedPoint,
            out Vec2F at,
            out VisualElement picked,
            out GateRefusal refusal)
        {
            var facts = CollectGateFacts(root, element, requestedPoint);
            if (!facts.VisibilityResult.IsOk)
            {
                at = default(Vec2F);
                picked = null;
                refusal = facts.VisibilityResult.Refusal;
                return false;
            }

            at = facts.VisibilityResult.ResolvedPoint;
            picked = facts.Picked;
            refusal = GateMath.CheckHitAndFocus(
                at: at,
                hitPresent: facts.HitPresent,
                hitIsTargetOrDescendant: facts.HitIsTargetOrDescendant,
                hitAddressUnderRoot: facts.HitAddressUnderRoot,
                hitTypeIfExternal: facts.HitTypeIfExternal,
                requiresFocus: requiresFocus,
                focusedIsTargetOrDescendant: facts.FocusedIsTargetOrDescendant);

            return refusal == null;
        }

        RectF? ReadPreActionTargetRect(VisualElement root, SimulatorRequest req)
        {
            ElementAddress addr = null;
            int? pickRowIndex = null;
            switch (req.Op)
            {
                case RequestOp.Scroll: addr = ((ScrollRequest)req).At; break;
                case RequestOp.Pick:
                    var pick = (PickRequest)req;
                    addr = pick.At;
                    pickRowIndex = pick.Index;
                    break;
                case RequestOp.Select: addr = ((SelectRequest)req).At; break;
                case RequestOp.Carry: addr = ((CarryRequest)req).At; break;
                case RequestOp.Event: addr = ((EventRequest)req).At; break;
                case RequestOp.Menu: addr = ((MenuRequest)req).At; break;
            }

            if (addr == null) return null;
            if (!TryResolveElement(root, addr, out var target, out _)) return null;

            if (pickRowIndex.HasValue && target is BaseVerticalCollectionView view)
            {
                var row = view.GetRootElementForIndex(pickRowIndex.Value);
                if (row != null) target = row;
            }

            var rect = ToRectF(target.worldBound);
            return rect.IsFinite ? rect : (RectF?)null;
        }

        static bool TryResolveElement(VisualElement root, ElementAddress address, out VisualElement element, out GateRefusal refusal)
        {
            element = root;
            refusal = null;
            if (address == null || address.IsRoot) return true;

            var segments = address.Segments;
            for (var i = 0; i < segments.Count; i++)
            {
                var idx = segments[i];
                var count = element.hierarchy.childCount;
                if (idx < 0 || idx >= count)
                {
                    element = null;
                    refusal = new GateRefusal(
                        RefusalReason.InvalidAddress,
                        detail: "Address '" + address.Raw + "' segment " + i + " (index " + idx + ") is out of range [0, " + count + ").");
                    return false;
                }
                element = element.hierarchy[idx];
            }
            return true;
        }

        static string Address(VisualElement root, VisualElement element)
        {
            var parts = new List<int>();
            for (var x = element; x != root; x = x.hierarchy.parent)
                parts.Add(x.hierarchy.parent.hierarchy.IndexOf(x));
            parts.Reverse();
            return string.Join(".", parts);
        }

        static bool Under(VisualElement element, VisualElement ancestor)
        {
            for (var a = element; a != null; a = a.hierarchy.parent)
                if (a == ancestor) return true;
            return false;
        }

        ElementFact BuildElementFact(VisualElement root, VisualElement e, JsonValue userData, IReadOnlyList<string> carried)
        {
            var rawBound = ToRectF(e.worldBound);
            var safeBound = rawBound.IsFinite ? rawBound : new RectF(0f, 0f, 0f, 0f);
            var style = e.resolvedStyle;
            var display = style != null ? style.display.ToString() : "Flex";
            var opacity = style != null && !float.IsNaN(style.opacity) && !float.IsInfinity(style.opacity) ? style.opacity : 1f;

            var text = (e as TextElement)?.text;
            if (string.IsNullOrEmpty(text) && e is Button)
                text = e.Q<Label>()?.text;

            var tip = string.IsNullOrEmpty(e.tooltip) ? null : e.tooltip;
            var bindingPath = e is IBindable bindable && !string.IsNullOrEmpty(bindable.bindingPath)
                ? bindable.bindingPath
                : null;
            var focused = e.panel?.focusController?.focusedElement == e;
            var value = ReadElementValue(e);
            string imageName = null;
            if (e is Image img && img.image != null)
                imageName = img.image.name;
            else if (style != null && style.backgroundImage.texture != null)
                imageName = style.backgroundImage.texture.name;

            bool? textTruncated = null;
            if (e is TextElement te && !string.IsNullOrEmpty(te.text) && te.contentRect.width > 0f)
            {
                var measured = te.MeasureTextSize(te.text, 0f, VisualElement.MeasureMode.Undefined, 0f, VisualElement.MeasureMode.Undefined);
                if (!float.IsNaN(measured.x) && !float.IsInfinity(measured.x))
                    textTruncated = measured.x > te.contentRect.width + 0.5f;
            }

            return new ElementFact(
                at: Address(root, e),
                name: e.name ?? string.Empty,
                type: e.GetType().Name,
                cls: e.GetClasses().ToList(),
                worldBound: safeBound,
                visible: e.visible,
                display: display,
                opacity: opacity,
                enabled: e.enabledInHierarchy,
                pickingMode: e.pickingMode.ToString(),
                focusable: e.focusable,
                focused: focused,
                text: text,
                tip: tip,
                bindingPath: bindingPath,
                value: value,
                data: userData,
                drag: carried,
                image: imageName,
                textTruncated: textTruncated);
        }

        static JsonValue ReadElementValue(VisualElement e)
        {
            if (e is INotifyValueChanged<string> sv)
                return sv.value != null ? JsonValue.FromString(sv.value) : JsonValue.Null;
            if (e is INotifyValueChanged<bool> bv)
                return JsonValue.FromBool(bv.value);
            if (e is INotifyValueChanged<int> iv)
                return JsonValue.FromInt(iv.value);
            if (e is INotifyValueChanged<long> lv)
                return JsonValue.FromLong(lv.value);
            if (e is INotifyValueChanged<float> fv)
                return !float.IsNaN(fv.value) && !float.IsInfinity(fv.value) ? JsonValue.FromFloat(fv.value) : JsonValue.Null;
            if (e is INotifyValueChanged<double> dv)
                return !double.IsNaN(dv.value) && !double.IsInfinity(dv.value) ? JsonValue.FromDouble(dv.value) : JsonValue.Null;
            if (e is INotifyValueChanged<Enum> ev)
                return ev.value != null ? JsonValue.FromString(ev.value.ToString()) : JsonValue.Null;
            if (e is INotifyValueChanged<Object> ov)
                return ov.value != null ? JsonValue.FromString(GlobalObjectId.GetGlobalObjectIdSlow(ov.value).ToString()) : JsonValue.Null;
            if (e is INotifyValueChanged<Vector2> v2)
            {
                var p = ToVec2F(v2.value);
                return p.IsFinite ? p.ToJson() : JsonValue.Null;
            }
            if (e is INotifyValueChanged<Color> cv)
            {
                var c = cv.value;
                if (float.IsNaN(c.r) || float.IsInfinity(c.r)
                    || float.IsNaN(c.g) || float.IsInfinity(c.g)
                    || float.IsNaN(c.b) || float.IsInfinity(c.b)
                    || float.IsNaN(c.a) || float.IsInfinity(c.a))
                    return JsonValue.Null;
                return JsonValue.FromArray(new[]
                {
                    JsonValue.FromFloat(c.r),
                    JsonValue.FromFloat(c.g),
                    JsonValue.FromFloat(c.b),
                    JsonValue.FromFloat(c.a)
                });
            }
            return null;
        }

        JsonValue ReadData(object u)
        {
            switch (u)
            {
                case null: return null;
                case JsonValue jv: return jv;
                case string s: return JsonValue.FromString(s);
                case bool b: return JsonValue.FromBool(b);
                case int i: return JsonValue.FromInt(i);
                case long l: return JsonValue.FromLong(l);
                case float f: return !float.IsNaN(f) && !float.IsInfinity(f) ? JsonValue.FromFloat(f) : null;
                case double d: return !double.IsNaN(d) && !double.IsInfinity(d) ? JsonValue.FromDouble(d) : null;
                case Object o: return JsonValue.FromString(GlobalObjectId.GetGlobalObjectIdSlow(o).ToString());
                case string[] arr: return StringListToJson(arr);
                case Func<string[]> fn:
                    var produced = fn();
                    return produced != null ? StringListToJson(produced) : null;
                default:
                    return DataReader?.ReadUserData(u);
            }
        }

        IReadOnlyList<string> ReadCarried(VisualElement e) => DataReader?.ReadCarried(e);

        static JsonValue StringListToJson(IReadOnlyList<string> list)
        {
            var items = new List<JsonValue>(list.Count);
            for (var i = 0; i < list.Count; i++)
                items.Add(JsonValue.FromString(list[i]));
            return JsonValue.FromArray(items);
        }

        SessionState ReadSessionState(VisualElement root)
        {
            var drag = Carrying();
            var cap = Captured(root);
            var pointer = cap != null;
            var pointerTarget = cap != null && Under(cap, root) ? Address(root, cap) : null;
            var imgui = GUIUtility.hotControl != 0;
            return new SessionState(drag, pointer, pointerTarget, imgui);
        }

        bool Carrying()
        {
            if (_genericDataField == null)
                throw new MissingFieldException(typeof(DragAndDrop).FullName, "s_GenericData");

            var genericData = _genericDataField.GetValue(null) as IDictionary;
            if (genericData != null)
            {
                foreach (var key in genericData.Keys)
                {
                    if (key != null) return true;
                }
            }
            return (DragAndDrop.objectReferences?.Length ?? 0) > 0;
        }

        VisualElement Captured(VisualElement root) => CapturedWithPointerId(root, out _);

        VisualElement CapturedWithPointerId(VisualElement root, out int pointerId)
        {
            pointerId = -1;
            if (root?.panel == null) return null;
            if (_getCapturingElement == null)
                throw new MissingMethodException("UnityEngine.UIElements.PointerCaptureHelper", "GetCapturingElement");

            for (var id = 0; id < PointerId.maxPointers; id++)
            {
                if (_getCapturingElement.Invoke(null, new object[] { root.panel, id }) is VisualElement e)
                {
                    pointerId = id;
                    return e;
                }
            }
            return null;
        }

        void PressPointerButton(int button)
        {
            if (_pointerDeviceStateType == null)
                throw new MissingMemberException("UnityEngine.UIElements.PointerDeviceState", "PressButton");
            if (_pressButtonMethod == null)
                throw new MissingMethodException(_pointerDeviceStateType.FullName, "PressButton");

            _pressButtonMethod.Invoke(null, new object[] { PointerId.mousePointerId, button });
            _pressedButtons.Add(button);
        }

        void ReleasePointerButton(int button)
        {
            if (_pointerDeviceStateType == null)
                throw new MissingMemberException("UnityEngine.UIElements.PointerDeviceState", "ReleaseButton");
            if (_releaseButtonMethod == null)
                throw new MissingMethodException(_pointerDeviceStateType.FullName, "ReleaseButton");

            _releaseButtonMethod.Invoke(null, new object[] { PointerId.mousePointerId, button });
            _pressedButtons.Remove(button);
        }

        DragAndDropVisualMode DropOn(string entry, Object target, HierarchyDropFlags flags, Transform parent, string path, bool perform)
        {
            var method = typeof(DragAndDrop).GetMethods(AnyStatic)
                .Where(x => x.Name == entry)
                .OrderBy(x => x.GetParameters().Any(p => p.ParameterType == typeof(int)) ? 1 : 0)
                .FirstOrDefault();
            if (method == null)
                throw new MissingMethodException(typeof(DragAndDrop).FullName, entry);

            var parameters = method.GetParameters();
            var args = new object[parameters.Length];
            for (var i = 0; i < parameters.Length; i++)
            {
                var pType = parameters[i].ParameterType;
                if (pType == typeof(bool)) args[i] = perform;
                else if (pType == typeof(string)) args[i] = path;
                else if (pType == typeof(HierarchyDropFlags)) args[i] = flags;
                else if (pType == typeof(Transform)) args[i] = parent;
                else if (pType == typeof(int)) args[i] = target != null ? target.GetInstanceID() : 0;
                else if (target != null && _getEntityIdMethod != null) args[i] = _getEntityIdMethod.Invoke(target, null);
                else args[i] = Activator.CreateInstance(pType);
            }

            var mode = (DragAndDropVisualMode)method.Invoke(null, args);
            if (perform) DragAndDrop.PrepareStartDrag();
            return mode;
        }

        static Object ResolveGid(string gid)
        {
            if (string.IsNullOrEmpty(gid)) return null;
            return GlobalObjectId.TryParse(gid, out var id)
                ? GlobalObjectId.GlobalObjectIdentifierToObjectSlow(id)
                : null;
        }

        static Vec2F? ResolveRequestedPoint(VisualElement e, Vec2F? worldPoint, Vec2F? localPoint)
        {
            if (worldPoint.HasValue) return worldPoint.Value;
            if (localPoint.HasValue)
                return ToVec2F(e.LocalToWorld(new Vector2(localPoint.Value.X, localPoint.Value.Y)));
            return null;
        }

        static Event Img(EventType t, Vector2 at, int button = 0, int clicks = 1, EventModifiers mods = EventModifiers.None) =>
            new Event { type = t, mousePosition = at, button = button, clickCount = clicks, modifiers = mods };

        static EventModifiers ToUnityModifiers(InputModifiers mods)
        {
            var result = EventModifiers.None;
            if ((mods & InputModifiers.Control) != 0) result |= EventModifiers.Control;
            if ((mods & InputModifiers.Shift) != 0) result |= EventModifiers.Shift;
            if ((mods & InputModifiers.Alt) != 0) result |= EventModifiers.Alt;
            if ((mods & InputModifiers.Command) != 0) result |= EventModifiers.Command;
            return result;
        }

        static void Fire(VisualElement e, Vector2 at, EventBase ev)
        {
            try
            {
                var localSetter = ev.GetType().GetProperty("localMousePosition", AnyInstance)?.GetSetMethod(true);
                if (localSetter == null)
                    throw new MissingMemberException(ev.GetType().FullName, "localMousePosition");
                localSetter.Invoke(ev, new object[] { e.WorldToLocal(at) });
                Dispatch.Emit(e, ev);
            }
            finally
            {
                ev.Dispose();
            }
        }

        static void Send(VisualElement e, EventBase ev)
        {
            using (ev)
                e.SendEvent(ev);
        }

        void SendImgui(IMGUIContainer ic, EventType t, Vector2 at, int button = 0, int clicks = 1, EventModifiers mods = EventModifiers.None)
        {
            if (_windowParentField == null)
                throw new MissingFieldException(typeof(EditorWindow).FullName, "m_Parent");
            if (_viewSendEvent == null)
                throw new MissingMethodException("UnityEditor.GUIView", "SendEvent");
            if (_viewPositionProp == null)
                throw new MissingMemberException("UnityEditor.GUIView", "position");

            var view = _windowParentField.GetValue(Window);
            if (view == null)
                throw new InvalidOperationException("EditorWindow has no backing GUIView (m_Parent is null).");

            var viewPos = (Rect)_viewPositionProp.GetValue(view, null);
            var tabY = GateMath.ResolveTabOffsetY(viewPos.height, Window.position.height);
            var ev = Img(t, new Vector2(at.x, at.y + tabY), button, clicks, mods);
            _viewSendEvent.Invoke(view, new object[] { ev });
        }

        void Click(VisualElement e, Vector2 at, int button = 0, int clicks = 1, EventModifiers mods = EventModifiers.None)
        {
            Send(e, PointerDownEvent.GetPooled(Img(EventType.MouseDown, at, button, clicks, mods)));
            if (e is IMGUIContainer icDown) SendImgui(icDown, EventType.MouseDown, at, button, clicks, mods);
            Send(e, PointerUpEvent.GetPooled(Img(EventType.MouseUp, at, button, clicks, mods)));
            if (e is IMGUIContainer icUp) SendImgui(icUp, EventType.MouseUp, at, button, clicks, mods);
            Send(e, ClickEvent.GetPooled(Img(EventType.MouseUp, at, button, clicks, mods)));
        }

        static Vec2F ToVec2F(Vector2 v) => new Vec2F(v.x, v.y);
        static Vector2 ToVector2(Vec2F v) => new Vector2(v.X, v.Y);
        static RectF ToRectF(Rect r) => new RectF(r.x, r.y, r.width, r.height);
    }
}
