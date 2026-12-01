using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using HeBtcd.EditorSimulator;
using HeBtcd.EditorSimulator.Core;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace HeBtcd.EditorSimulator.Tests
{
    public class SimulatorTests
    {
        class TestWindow : EditorWindow { }

        TestWindow _window;
        EditorSimulatorSession _session;

        [SetUp]
        public void SetUp()
        {
            _window = ScriptableObject.CreateInstance<TestWindow>();
            _window.position = new Rect(60, 60, 400, 400);
            _window.ShowUtility();
            _window.rootVisualElement.Clear();
            _session = new EditorSimulatorSession(_window);
        }

        [TearDown]
        public void TearDown()
        {
            if (_session != null && _window != null)
            {
                if (_session.IsRecording)
                    _session.Run("{\"op\":\"record.stop\"}");
                _session.Run("{\"op\":\"release\"}");
            }
            if (_window != null) _window.Close();
            _window = null;
            _session = null;
        }

        static string Addr(EditorWindow w, VisualElement e)
        {
            var parts = new List<string>();
            for (var x = e; x != w.rootVisualElement; x = x.hierarchy.parent)
                parts.Insert(0, x.hierarchy.parent.hierarchy.IndexOf(x).ToString());
            return string.Join(".", parts);
        }

        string Addr(VisualElement e) => Addr(_window, e);

        JsonValue Run(JsonValue req) => CanonicalJson.Parse(_session.Run(req.ToCanonicalJson()));

        static JsonValue RunOn(EditorSimulatorSession session, JsonValue req) =>
            CanonicalJson.Parse(session.Run(req.ToCanonicalJson()));

        JsonValue Event(VisualElement e, string type, string key = null)
        {
            var b = new JsonObjectBuilder()
                .Set("op", "event")
                .Set("at", Addr(e))
                .Set("type", type);
            if (key != null) b.Set("key", key);
            return Run(b.Build());
        }

        static JsonValue Prop(JsonValue obj, string name) =>
            obj.TryGetProperty(name, out var v) ? v : null;

        static JsonValue Refused(JsonValue answer) => Prop(answer, "refused");

        static JsonValue Data(JsonValue answer) => Prop(answer, "data");

        static Vector2 PointOf(JsonValue answer)
        {
            var at = Prop(Data(answer), "at").ArrayValue;
            return new Vector2((float)at[0].NumberValue, (float)at[1].NumberValue);
        }

        static VisualElement Overlay()
        {
            var o = new VisualElement();
            o.style.position = Position.Absolute;
            o.style.left = 0; o.style.top = 0; o.style.width = 400; o.style.height = 400;
            return o;
        }

        [UnityTest]
        public IEnumerator ClickPlainButton()
        {
            var clicks = 0;
            var btn = new Button(() => clicks++) { text = "hit" };
            btn.style.width = 100; btn.style.height = 30;
            _window.rootVisualElement.Add(btn);
            yield return null; yield return null;

            var answer = Event(btn, "click");
            Assert.IsTrue(Prop(answer, "ok").BoolValue, answer.ToCanonicalJson());
            Assert.AreEqual("ok", Prop(answer, "status").StringValue);
            Assert.IsNull(Refused(answer));
            Assert.IsNotNull(Prop(Data(answer), "at"));
            Assert.AreEqual(1, clicks);
        }

        [UnityTest]
        public IEnumerator CoveredButtonRefuses()
        {
            var clicks = 0;
            var btn = new Button(() => clicks++) { text = "hit" };
            btn.style.position = Position.Absolute;
            btn.style.left = 10; btn.style.top = 10; btn.style.width = 100; btn.style.height = 30;
            var overlay = Overlay();
            _window.rootVisualElement.Add(btn);
            _window.rootVisualElement.Add(overlay);
            yield return null; yield return null;

            var answer = Event(btn, "click");
            var refused = Refused(answer);
            Assert.IsFalse(Prop(answer, "ok").BoolValue);
            Assert.AreEqual("refused", Prop(answer, "status").StringValue);
            Assert.IsNotNull(refused, answer.ToCanonicalJson());
            Assert.AreEqual("covered", Prop(refused, "reason").StringValue);
            Assert.AreEqual(Addr(overlay), Prop(refused, "hit").StringValue);
            Assert.AreEqual(0, clicks);
        }

        [UnityTest]
        public IEnumerator DisabledButtonRefuses()
        {
            var clicks = 0;
            var btn = new Button(() => clicks++);
            btn.style.width = 100; btn.style.height = 30;
            btn.SetEnabled(false);
            _window.rootVisualElement.Add(btn);
            yield return null; yield return null;

            var answer = Event(btn, "click");
            Assert.AreEqual("disabled", Prop(Refused(answer), "reason").StringValue);
            Assert.AreEqual(0, clicks);
        }

        [UnityTest]
        public IEnumerator HiddenButtonRefuses()
        {
            var btn = new Button { text = "hit" };
            btn.style.width = 100; btn.style.height = 30;
            btn.style.display = DisplayStyle.None;
            _window.rootVisualElement.Add(btn);
            yield return null; yield return null;

            var answer = Event(btn, "click");
            Assert.AreEqual("hidden", Prop(Refused(answer), "reason").StringValue);
        }

        [UnityTest]
        public IEnumerator ScrolledOutButtonRefuses()
        {
            var sv = new ScrollView();
            sv.style.height = 50;
            var spacer = new VisualElement();
            spacer.style.height = 200;
            var btn = new Button();
            btn.style.height = 30;
            sv.Add(spacer);
            sv.Add(btn);
            _window.rootVisualElement.Add(sv);
            yield return null; yield return null;

            var answer = Event(btn, "click");
            Assert.AreEqual("outside", Prop(Refused(answer), "reason").StringValue);
        }

        [UnityTest]
        public IEnumerator HalfClippedButtonClicks()
        {
            var clicks = 0;
            var sv = new ScrollView();
            sv.style.height = 50;
            var spacer = new VisualElement();
            spacer.style.height = 30;
            var btn = new Button(() => clicks++);
            btn.style.height = 40; btn.style.width = 40;
            sv.Add(spacer);
            sv.Add(btn);
            _window.rootVisualElement.Add(sv);
            yield return null; yield return null;

            var answer = Event(btn, "click");
            Assert.IsNull(Refused(answer), answer.ToCanonicalJson());
            Assert.AreEqual(1, clicks);

            var viewport = sv.contentViewport.worldBound;
            var at = PointOf(answer);
            Assert.GreaterOrEqual(at.y, viewport.yMin);
            Assert.LessOrEqual(at.y, viewport.yMax);
            Assert.Less(at.y, btn.worldBound.center.y);
        }

        [UnityTest]
        public IEnumerator IgnorePickingRefuses()
        {
            var parent = new VisualElement();
            parent.style.width = 100; parent.style.height = 100;
            var target = new VisualElement { pickingMode = PickingMode.Ignore };
            target.style.position = Position.Absolute;
            target.style.left = 0; target.style.top = 0; target.style.width = 100; target.style.height = 100;
            parent.Add(target);
            _window.rootVisualElement.Add(parent);
            yield return null; yield return null;

            var answer = Event(target, "click");
            var refused = Refused(answer);
            Assert.AreEqual("covered", Prop(refused, "reason").StringValue);
            Assert.AreEqual(Addr(parent), Prop(refused, "hit").StringValue);
        }

        [UnityTest]
        public IEnumerator KeyNeedsFocus()
        {
            var keys = 0;
            var tf = new TextField();
            tf.style.width = 100; tf.style.height = 30;
            tf.RegisterCallback<KeyDownEvent>(_ => keys++);
            _window.rootVisualElement.Add(tf);
            yield return null; yield return null;

            var denied = Event(tf, "key", "A");
            Assert.AreEqual("unfocused", Prop(Refused(denied), "reason").StringValue);
            Assert.AreEqual(0, keys);

            var click = Event(tf, "click");
            Assert.IsNull(Refused(click), click.ToCanonicalJson());
            var answer = Event(tf, "key", "A");
            Assert.IsNull(Refused(answer), answer.ToCanonicalJson());
            Assert.AreEqual(1, keys);
        }

        [UnityTest]
        public IEnumerator InvalidAddressRefusesCleanly()
        {
            yield return null;
            var answer = Run(new JsonObjectBuilder()
                .Set("op", "event")
                .Set("at", "99.0")
                .Set("type", "click")
                .Build());
            Assert.AreEqual("refused", Prop(answer, "status").StringValue);
            Assert.AreEqual("invalid_address", Prop(Refused(answer), "reason").StringValue);
        }

        [UnityTest]
        public IEnumerator MenuItemStatusesAndMissingItemRefusal()
        {
            var ran = 0;
            var el = new VisualElement();
            el.style.width = 50; el.style.height = 50;
            el.RegisterCallback<ContextualMenuPopulateEvent>(e =>
            {
                e.menu.AppendAction("go", _ => ran++, DropdownMenuAction.AlwaysEnabled);
                e.menu.AppendAction("stop", _ => ran += 10, DropdownMenuAction.Status.Disabled);
            });
            _window.rootVisualElement.Add(el);
            yield return null; yield return null;

            var list = Run(new JsonObjectBuilder().Set("op", "menu").Set("at", Addr(el)).Build());
            Assert.IsNull(Refused(list), list.ToCanonicalJson());
            var items = Prop(Data(list), "items").ArrayValue;
            var byName = new Dictionary<string, string>();
            for (var i = 0; i < items.Count; i++)
                byName[Prop(items[i], "name").StringValue] = Prop(items[i], "status").StringValue;
            Assert.AreEqual("Normal", byName["go"]);
            Assert.AreEqual("Disabled", byName["stop"]);

            var missing = Run(new JsonObjectBuilder().Set("op", "menu").Set("at", Addr(el)).Set("item", "nonexistent").Build());
            Assert.AreEqual("refused", Prop(missing, "status").StringValue);
            Assert.AreEqual("missing_item", Prop(Refused(missing), "reason").StringValue);
            Assert.AreEqual("nonexistent", Prop(Refused(missing), "item").StringValue);
            Assert.AreEqual(0, ran);

            var denied = Run(new JsonObjectBuilder().Set("op", "menu").Set("at", Addr(el)).Set("item", "stop").Build());
            Assert.AreEqual("disabled", Prop(Refused(denied), "reason").StringValue);
            Assert.AreEqual("stop", Prop(Refused(denied), "item").StringValue);
            Assert.AreEqual(0, ran);

            var go = Run(new JsonObjectBuilder().Set("op", "menu").Set("at", Addr(el)).Set("item", "go").Build());
            Assert.IsNull(Refused(go), go.ToCanonicalJson());
            Assert.AreEqual(1, ran);
        }

        [UnityTest]
        public IEnumerator ExplicitRepaintOpSucceeds()
        {
            var clicks = 0;
            var btn = new Button(() => clicks++) { text = "fresh" };
            btn.style.width = 80; btn.style.height = 24;
            _window.rootVisualElement.Add(btn);

            var repainted = Run(new JsonObjectBuilder().Set("op", "repaint").Build());
            Assert.IsTrue(Prop(repainted, "ok").BoolValue, repainted.ToCanonicalJson());
            Assert.IsTrue(Prop(Data(repainted), "repainted").BoolValue);

            var click = Event(btn, "click");
            Assert.IsTrue(Prop(click, "ok").BoolValue, click.ToCanonicalJson());
            Assert.AreEqual(1, clicks);
            yield return null;
        }

        [UnityTest]
        public IEnumerator SessionActiveRefusalRequiresExplicitRelease()
        {
            var clicks = 0;
            var btn = new Button(() => clicks++) { text = "target" };
            btn.style.width = 100; btn.style.height = 30;
            _window.rootVisualElement.Add(btn);
            yield return null; yield return null;

            var carried = Run(new JsonObjectBuilder()
                .Set("op", "carry")
                .Set("data", JsonValue.FromArray(new[] { JsonValue.FromString("test-kind"), JsonValue.FromString("payload") }))
                .Build());
            Assert.IsTrue(Prop(carried, "ok").BoolValue, carried.ToCanonicalJson());
            Assert.IsTrue(Prop(Prop(carried, "session"), "drag").BoolValue);

            var refusedClick = Event(btn, "click");
            Assert.AreEqual("refused", Prop(refusedClick, "status").StringValue);
            Assert.AreEqual("session_active", Prop(Refused(refusedClick), "reason").StringValue);
            Assert.IsTrue(Prop(Prop(Refused(refusedClick), "activeSession"), "drag").BoolValue);
            Assert.AreEqual(0, clicks);

            var released = Run(new JsonObjectBuilder().Set("op", "release").Build());
            Assert.IsTrue(Prop(released, "ok").BoolValue, released.ToCanonicalJson());
            Assert.IsFalse(Prop(Prop(released, "session"), "drag").BoolValue);

            var clickAfter = Event(btn, "click");
            Assert.IsTrue(Prop(clickAfter, "ok").BoolValue, clickAfter.ToCanonicalJson());
            Assert.AreEqual(1, clicks);
        }

        [UnityTest]
        public IEnumerator TwoConcurrentSessionsOperateIndependently()
        {
            var windowB = ScriptableObject.CreateInstance<TestWindow>();
            windowB.position = new Rect(500, 60, 400, 400);
            windowB.ShowUtility();
            windowB.rootVisualElement.Clear();
            var sessionB = new EditorSimulatorSession(windowB);

            try
            {
                var clicksA = 0;
                var clicksB = 0;
                var btnA = new Button(() => clicksA++) { name = "btn-a", text = "A" };
                btnA.style.width = 100; btnA.style.height = 30;
                _window.rootVisualElement.Add(btnA);

                var btnB = new Button(() => clicksB++) { name = "btn-b", text = "B" };
                btnB.style.width = 100; btnB.style.height = 30;
                windowB.rootVisualElement.Add(btnB);

                yield return null; yield return null;

                var ansA = RunOn(_session, new JsonObjectBuilder()
                    .Set("op", "event").Set("at", Addr(_window, btnA)).Set("type", "click").Build());
                var ansB = RunOn(sessionB, new JsonObjectBuilder()
                    .Set("op", "event").Set("at", Addr(windowB, btnB)).Set("type", "click").Build());

                Assert.IsTrue(Prop(ansA, "ok").BoolValue, ansA.ToCanonicalJson());
                Assert.IsTrue(Prop(ansB, "ok").BoolValue, ansB.ToCanonicalJson());
                Assert.AreEqual(1, clicksA);
                Assert.AreEqual(1, clicksB);
            }
            finally
            {
                windowB.Close();
            }
        }

        [UnityTest]
        public IEnumerator FindEmitsFullRawElementFacts()
        {
            var tf = new TextField("Label")
            {
                name = "input-main",
                value = "hello",
                tooltip = "enter text",
                pickingMode = PickingMode.Position,
                bindingPath = "m_Title"
            };
            tf.AddToClassList("custom-field");
            tf.style.width = 160; tf.style.height = 24;
            _window.rootVisualElement.Add(tf);
            yield return null; yield return null;

            var found = Run(new JsonObjectBuilder().Set("op", "find").Set("name", "input-main").Build());
            Assert.IsTrue(Prop(found, "ok").BoolValue, found.ToCanonicalJson());
            var els = Prop(Data(found), "els").ArrayValue;
            Assert.AreEqual(1, els.Count);

            var fact = els[0];
            Assert.AreEqual(Addr(tf), Prop(fact, "at").StringValue);
            Assert.AreEqual("input-main", Prop(fact, "name").StringValue);
            Assert.AreEqual("TextField", Prop(fact, "type").StringValue);
            Assert.IsNotNull(Prop(fact, "cls"));
            Assert.IsNotNull(Prop(fact, "worldBound"));
            Assert.IsTrue(Prop(fact, "visible").BoolValue);
            Assert.AreEqual("Flex", Prop(fact, "display").StringValue);
            Assert.AreEqual(1.0, Prop(fact, "opacity").NumberValue, 1e-4);
            Assert.IsTrue(Prop(fact, "enabled").BoolValue);
            Assert.AreEqual("Position", Prop(fact, "pickingMode").StringValue);
            Assert.AreEqual(tf.focusable, Prop(fact, "focusable").BoolValue);
            Assert.IsFalse(Prop(fact, "focused").BoolValue);
            Assert.AreEqual("enter text", Prop(fact, "tip").StringValue);
            Assert.AreEqual("m_Title", Prop(fact, "bindingPath").StringValue);
            Assert.AreEqual("hello", Prop(fact, "value").StringValue);
            Assert.IsNotNull(Prop(fact, "text"));
        }

        [UnityTest]
        public IEnumerator ListViewPickClicksRow()
        {
            var items = new List<object>();
            for (var i = 0; i < 30; i++) items.Add("row " + i);
            var lv = new ListView
            {
                itemsSource = items,
                fixedItemHeight = 20,
                makeItem = () => new Label(),
                bindItem = (e, i) => ((Label)e).text = items[i] as string,
            };
            lv.style.height = 100;
            _window.rootVisualElement.Add(lv);
            yield return null; yield return null; yield return null;

            var pick = Run(new JsonObjectBuilder().Set("op", "pick").Set("at", Addr(lv)).Set("index", 1).Build());
            Assert.IsNull(Refused(pick), pick.ToCanonicalJson());
            Assert.AreEqual(1, lv.selectedIndex);

            var far = Run(new JsonObjectBuilder().Set("op", "pick").Set("at", Addr(lv)).Set("index", 25).Build());
            Assert.AreEqual("outside", Prop(Refused(far), "reason").StringValue);
        }

        [UnityTest]
        public IEnumerator DragOnCoveredRefuses()
        {
            var target = new VisualElement();
            target.style.position = Position.Absolute;
            target.style.left = 10; target.style.top = 10; target.style.width = 50; target.style.height = 50;
            var overlay = Overlay();
            _window.rootVisualElement.Add(target);
            _window.rootVisualElement.Add(overlay);
            yield return null; yield return null;

            var answer = Event(target, "dragperform");
            var refused = Refused(answer);
            Assert.AreEqual("covered", Prop(refused, "reason").StringValue);
            Assert.AreEqual(Addr(overlay), Prop(refused, "hit").StringValue);
        }

        [UnityTest]
        public IEnumerator RecordWritesRawWalkJsonlAndFrameOnly()
        {
            var dir = Path.Combine(Path.GetTempPath(), "unity-sim-rec-" + Guid.NewGuid().ToString("N"));
            try
            {
                _window.rootVisualElement.style.backgroundColor = new Color(0f, 0f, 1f);
                var btn = new Button();
                btn.style.position = Position.Absolute;
                btn.style.left = 0; btn.style.top = 0; btn.style.width = 100; btn.style.height = 100;
                btn.style.backgroundColor = new Color(1f, 0f, 0f);
                var clicks = 0;
                btn.clicked += () => clicks++;
                _window.rootVisualElement.Add(btn);
                yield return null; yield return null;

                var start = Run(new JsonObjectBuilder().Set("op", "record.start").Set("dir", dir).Build());
                Assert.IsTrue(Prop(Data(start), "recording").BoolValue);

                var click = Event(btn, "click");
                Assert.AreEqual(1, clicks);
                Assert.AreEqual(0, Prop(click, "tick").IntegralValue);

                var stop = Run(new JsonObjectBuilder().Set("op", "record.stop").Build());
                Assert.IsFalse(Prop(Data(stop), "recording").BoolValue);
                Assert.AreEqual(1, Prop(Data(stop), "ticks").IntegralValue);

                Assert.IsFalse(File.Exists(Path.Combine(dir, "pointer.jsonl")), "Simulator must not write pointer.jsonl");
                var walkPath = Path.Combine(dir, "walk.jsonl");
                Assert.IsTrue(File.Exists(walkPath));

                var lines = File.ReadAllLines(walkPath);
                Assert.AreEqual(1, lines.Length);
                var entry = CanonicalJson.Parse(lines[0]);
                Assert.AreEqual(WalkTick.ProtocolName, Prop(entry, "protocol").StringValue);
                Assert.AreEqual(0, Prop(entry, "tick").IntegralValue);

                var frame = Prop(entry, "frame");
                Assert.AreEqual("frames/000000.png", Prop(frame, "path").StringValue);
                Assert.Greater(Prop(frame, "width").IntegralValue, 0);
                Assert.Greater(Prop(frame, "height").IntegralValue, 0);

                var geom = Prop(entry, "geometry");
                Assert.IsNotNull(Prop(geom, "windowRect"));
                Assert.IsNotNull(Prop(geom, "viewRect"));
                Assert.GreaterOrEqual(Prop(geom, "tabOffsetY").NumberValue, 0.0);
                Assert.Greater(Prop(geom, "pixelsPerPoint").NumberValue, 0.0);
                Assert.IsNotNull(Prop(geom, "targetRect"));

                var pngBytes = File.ReadAllBytes(Path.Combine(dir, "frames", "000000.png"));
                var tex = new Texture2D(2, 2);
                tex.LoadImage(pngBytes);
                try
                {
                    var at = PointOf(click);
                    var tabOffsetY = (float)Prop(geom, "tabOffsetY").NumberValue;
                    var viewRect = Prop(geom, "viewRect");
                    var scaleX = tex.width / (float)Prop(viewRect, "width").NumberValue;
                    var scaleY = tex.height / (float)Prop(viewRect, "height").NumberValue;
                    var pxX = Mathf.Clamp((int)(at.x * scaleX), 0, tex.width - 1);
                    var pxY = Mathf.Clamp(tex.height - 1 - (int)((at.y + tabOffsetY) * scaleY), 0, tex.height - 1);
                    var px = tex.GetPixel(pxX, pxY);
                    Assert.Greater(px.r, 0.8f);
                    Assert.Less(px.b, 0.2f);
                }
                finally { UnityEngine.Object.DestroyImmediate(tex); }
            }
            finally
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
        }

        [UnityTest]
        public IEnumerator ModifiersAndDoubleClick()
        {
            var sawCtrl = false;
            var sawCount = 0;
            var ve = new VisualElement();
            ve.style.width = 80; ve.style.height = 30;
            ve.RegisterCallback<ClickEvent>(e => { sawCtrl = e.ctrlKey; sawCount = e.clickCount; });
            _window.rootVisualElement.Add(ve);
            yield return null; yield return null;

            var answer = Run(new JsonObjectBuilder()
                .Set("op", "event")
                .Set("at", Addr(ve))
                .Set("type", "click")
                .Set("clickCount", 2)
                .Set("mods", JsonValue.FromArray(new[] { JsonValue.FromString("ctrl") }))
                .Build());
            Assert.IsNull(Refused(answer), answer.ToCanonicalJson());
            Assert.IsTrue(sawCtrl);
            Assert.AreEqual(2, sawCount);
        }

        [UnityTest]
        public IEnumerator TextEntryTypesIntoFocusedField()
        {
            var tf = new TextField();
            tf.style.width = 120; tf.style.height = 24;
            _window.rootVisualElement.Add(tf);
            yield return null; yield return null;

            var denied = Run(new JsonObjectBuilder()
                .Set("op", "event").Set("at", Addr(tf)).Set("type", "text").Set("text", "abc").Build());
            Assert.AreEqual("unfocused", Prop(Refused(denied), "reason").StringValue);

            Assert.IsNull(Refused(Event(tf, "click")));
            var typed = Run(new JsonObjectBuilder()
                .Set("op", "event").Set("at", Addr(tf)).Set("type", "text").Set("text", "abc").Build());
            Assert.IsNull(Refused(typed), typed.ToCanonicalJson());
            Assert.AreEqual("abc", tf.value);
        }

        [UnityTest]
        public IEnumerator WheelScrollsScrollViewAndRejectsZeroDelta()
        {
            var sv = new ScrollView();
            sv.style.height = 60; sv.style.width = 120;
            var tall = new VisualElement();
            tall.style.height = 300;
            sv.Add(tall);
            _window.rootVisualElement.Add(sv);
            yield return null; yield return null;

            var zero = Run(new JsonObjectBuilder()
                .Set("op", "event").Set("at", Addr(sv)).Set("type", "wheel").Set("dx", 0).Set("dy", 0).Build());
            Assert.AreEqual("parse_error", Prop(zero, "status").StringValue);

            var before = sv.scrollOffset.y;
            var scrolled = Run(new JsonObjectBuilder()
                .Set("op", "event").Set("at", Addr(sv)).Set("type", "wheel").Set("dy", 5.0).Build());
            Assert.IsNull(Refused(scrolled), scrolled.ToCanonicalJson());
            Assert.Greater(sv.scrollOffset.y, before);
        }

        [UnityTest]
        public IEnumerator HoverEntersElement()
        {
            var entered = 0;
            var ve = new VisualElement();
            ve.style.width = 60; ve.style.height = 30;
            ve.RegisterCallback<MouseEnterEvent>(_ => entered++);
            _window.rootVisualElement.Add(ve);
            yield return null; yield return null;

            var answer = Event(ve, "hover");
            Assert.IsNull(Refused(answer), answer.ToCanonicalJson());
            Assert.AreEqual(1, entered);
        }

        [UnityTest]
        public IEnumerator ImguiContainerButtonClicksAtPoint()
        {
            var a = 0;
            var b = 0;
            var imgui = new IMGUIContainer(() =>
            {
                if (GUI.Button(new Rect(10, 10, 80, 30), "A")) a++;
                if (GUI.Button(new Rect(10, 50, 80, 30), "B")) b++;
            });
            imgui.style.width = 120;
            imgui.style.height = 100;
            _window.rootVisualElement.Add(imgui);
            yield return null; yield return null;

            Run(new JsonObjectBuilder().Set("op", "repaint").Build());

            var clickB = Run(new JsonObjectBuilder()
                .Set("op", "event")
                .Set("at", Addr(imgui))
                .Set("type", "click")
                .Set("localPoint", JsonValue.FromArray(new[] { JsonValue.FromDouble(50.0), JsonValue.FromDouble(65.0) }))
                .Build());
            Assert.IsNull(Refused(clickB), clickB.ToCanonicalJson());
            Assert.AreEqual(0, a);
            Assert.AreEqual(1, b);

            var outside = Run(new JsonObjectBuilder()
                .Set("op", "event")
                .Set("at", Addr(imgui))
                .Set("type", "click")
                .Set("localPoint", JsonValue.FromArray(new[] { JsonValue.FromDouble(500.0), JsonValue.FromDouble(500.0) }))
                .Build());
            Assert.AreEqual("outside", Prop(Refused(outside), "reason").StringValue);
        }

        [UnityTest]
        public IEnumerator FileChannelPersistsCursorAndHandlesPartialLines()
        {
            var dir = Path.Combine(Path.GetTempPath(), "unity-sim-chan-" + Guid.NewGuid().ToString("N"));
            try
            {
                var clicks = 0;
                var btn = new Button(() => clicks++) { text = "go" };
                btn.style.width = 80; btn.style.height = 24;
                _window.rootVisualElement.Add(btn);
                yield return null; yield return null;

                var utf8 = new UTF8Encoding(false);
                var req1 = "{\"id\":1,\"op\":\"event\",\"at\":\"" + Addr(btn) + "\",\"type\":\"click\"}";
                var req2HalfA = "{\"id\":2,\"op\":\"event\",";
                var req2HalfB = "\"at\":\"" + Addr(btn) + "\",\"type\":\"click\"}\n";

                using (var ch1 = new FileChannel(_session, dir))
                {
                    File.WriteAllText(ch1.InputPath, req1 + "\n" + req2HalfA, utf8);
                    Assert.AreEqual(1, ch1.PollOnce());
                    Assert.AreEqual(1, clicks);
                }

                using (var ch2 = new FileChannel(_session, dir))
                {
                    Assert.AreEqual(0, ch2.PollOnce());
                    Assert.AreEqual(1, clicks);

                    File.AppendAllText(ch2.InputPath, req2HalfB, utf8);
                    Assert.AreEqual(1, ch2.PollOnce());
                    Assert.AreEqual(2, clicks);
                }
            }
            finally
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
        }
    }
}
