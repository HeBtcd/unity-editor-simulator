using HeBtcd.EditorSimulator;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace HeBtcd.EditorSimulator.Samples
{
    public sealed class DrivableSampleWindow : EditorWindow
    {
        EditorSimulatorSession _session;
        FileChannel _channel;
        Button _incrementBtn;
        Label _countLabel;
        int _clickCount;
        bool _incrementEnabled = true;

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
            _channel = FileChannel.ForProject(_session, "drivable-sample");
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

            var menu = new ToolbarMenu { text = "Actions" };
            menu.name = "sample.menu";
            menu.menu.AppendAction("Reset", _ =>
            {
                _clickCount = 0;
                _countLabel.text = "Count: 0";
            });
            menu.menu.AppendAction("Toggle Increment", _ =>
            {
                _incrementEnabled = !_incrementEnabled;
                _incrementBtn.SetEnabled(_incrementEnabled);
            }, _ => _incrementEnabled ? DropdownMenuAction.Status.Checked : DropdownMenuAction.Status.Normal);
            rootVisualElement.Add(menu);

            _incrementBtn = new Button(Increment);
            _incrementBtn.name = "sample.increment";
            _incrementBtn.text = "Increment";
            rootVisualElement.Add(_incrementBtn);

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
    }
}
