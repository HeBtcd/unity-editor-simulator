using System.IO;
using HeBtcd.EditorSimulator;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace HeBtcd.EditorSimulator.Samples
{
    public sealed class DrivableSampleWindow : EditorWindow
    {
        EditorSimulatorSession _session;
        FileChannel _channel;
        Label _countLabel;
        int _clickCount;

        public EditorSimulatorSession Simulator => _session;
        public int ClickCount => _clickCount;

        [MenuItem("Window/Simulator/Drivable Sample")]
        public static void Open()
        {
            GetWindow<DrivableSampleWindow>();
        }

        void OnEnable()
        {
            titleContent = new GUIContent("Drivable Sample");

            _session = new EditorSimulatorSession(this);
            _channel = new FileChannel(_session, ChannelDirectoryPath());
            _channel.Start();

            BuildUi();
        }

        void OnDisable()
        {
            if (_channel != null)
            {
                _channel.Dispose();
                _channel = null;
            }

            _session = null;
        }

        void BuildUi()
        {
            rootVisualElement.Clear();

            var input = new TextField("Input");
            input.name = "sample.input";
            rootVisualElement.Add(input);

            var increment = new Button(Increment);
            increment.name = "sample.increment";
            increment.text = "Increment";
            rootVisualElement.Add(increment);

            var disabled = new Button(() => { });
            disabled.name = "sample.disabled";
            disabled.text = "Disabled";
            disabled.SetEnabled(false);
            rootVisualElement.Add(disabled);

            _countLabel = new Label("Count: 0");
            _countLabel.name = "sample.count";
            rootVisualElement.Add(_countLabel);
        }

        void Increment()
        {
            _clickCount++;
            _countLabel.text = "Count: " + _clickCount;
        }

        static string ChannelDirectoryPath()
        {
            return Path.GetFullPath(Path.Combine(
                Application.dataPath,
                "..",
                "Library",
                "EditorSimulator",
                "drivable-sample"));
        }
    }
}
