# DrivableWindow sample

Copy `Editor/` into the target extension project, then copy `Tests/Editor/` beside it or into the project's editor-test assembly.

The sample shows the required bootstrap pattern:

- one `EditorSimulatorSession` per `EditorWindow`;
- one `FileChannel` attached on enable and disposed on disable;
- UI Toolkit controls with stable, unique names;
- smoke tests that use `find` by name, click through the simulator, and check both effect and refusal.

Channel files are written to `Library/EditorSimulator/drivable-sample/`.

For command-line validation, use `-batchmode` without `-nographics`; `-nographics` prevents Unity from creating the editor window these tests drive.
