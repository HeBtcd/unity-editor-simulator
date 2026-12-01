using System.Collections;
using HeBtcd.EditorSimulator.Core;
using NUnit.Framework;
using UnityEditor;
using UnityEngine.TestTools;

namespace HeBtcd.EditorSimulator.Samples.Tests
{
    public sealed class DrivableSampleWindowSmokeTests
    {
        [UnityTest]
        public IEnumerator NamedButtonCanBeFoundAndClicked()
        {
            var window = EditorWindow.GetWindow<DrivableSampleWindow>();
            yield return null;
            yield return null;

            var at = FindExactlyOne(window, "sample.increment");
            var click = CanonicalJson.Parse(window.Simulator.Run(
                "{\"op\":\"event\",\"at\":\"" + at + "\",\"type\":\"click\"}"));

            Assert.AreEqual("ok", click.ObjectValue["status"].StringValue, CanonicalJson.Write(click));
            Assert.AreEqual(1, window.ClickCount);

            window.Simulator.Run("{\"op\":\"release\"}");
            window.Close();
        }

        [UnityTest]
        public IEnumerator DisabledButtonIsRefused()
        {
            var window = EditorWindow.GetWindow<DrivableSampleWindow>();
            yield return null;
            yield return null;

            var at = FindExactlyOne(window, "sample.disabled");
            var click = CanonicalJson.Parse(window.Simulator.Run(
                "{\"op\":\"event\",\"at\":\"" + at + "\",\"type\":\"click\"}"));

            Assert.AreEqual("refused", click.ObjectValue["status"].StringValue, CanonicalJson.Write(click));
            Assert.AreEqual("disabled", click.ObjectValue["refused"].ObjectValue["reason"].StringValue);
            Assert.AreEqual(0, window.ClickCount);

            window.Simulator.Run("{\"op\":\"release\"}");
            window.Close();
        }

        static string FindExactlyOne(DrivableSampleWindow window, string name)
        {
            var found = CanonicalJson.Parse(window.Simulator.Run(
                "{\"op\":\"find\",\"name\":\"" + name + "\"}"));

            Assert.AreEqual("ok", found.ObjectValue["status"].StringValue, CanonicalJson.Write(found));
            var elements = found.ObjectValue["data"].ObjectValue["els"].ArrayValue;
            Assert.AreEqual(1, elements.Count, "Expected exactly one element named '" + name + "'.");
            return elements[0].ObjectValue["at"].StringValue;
        }
    }
}
