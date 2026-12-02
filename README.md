# unity-editor-simulator

Unity UPM package `com.hebtcd.editor-simulator` (Unity 2022.3+) for driving a live `EditorWindow` UI Toolkit tree from code or a durable file channel. Inputs are real editor gestures (non-sandboxed).

## Structure

- `Editor/Core/` (Unity-independent pure kernel):
  - `CanonicalJson.cs`: sorted-key JSON parser/writer (rejects duplicate keys and non-finite numbers; normalizes `-0` to `0`).
  - `Model.cs`: `Vec2F`, `RectF`, dotted `ElementAddress`, `InputModifiers`, `SessionState`, `GateRefusal`, `ElementFact`, `SimulatorResponse` (`ok` | `refused` | `parse_error` | `runtime_error`).
  - `Protocol.cs`: closed 16-op boundary parser (`find`, `items`, `scroll`, `pick`, `select`, `carry`, `event`, `menu`, `hierarchy`, `project`, `release`, `repaint`, `record.start`, `record.settle`, `record.stop`, `snapshot`) and 10 event types (`click`, `down`, `up`, `key`, `text`, `wheel`, `hover`, `move`, `dragupdated`, `dragperform`).
  - `GateMath.cs`: visibility/clipping/hit/focus/session-exclusivity laws.
  - `Interaction.cs`: reified effect kernel (`Kernel.Decide*` -> `AnswerDecision` | `RefusalDecision` | `AdmitDecision(SimulatorEffect[])`).
  - `ChannelLog.cs`: strict UTF-8 newline framing and idempotent `ChannelCursor` (`version:1`, `byteOffset`, `processedIds`).
- `Editor/` (Unity shell):
  - `Simulator.cs`: `EditorSimulatorSession` binding an `EditorWindow`, executing kernel decisions via `VisualElement.SendEvent`, `GUIView.SendEvent`, `PointerDeviceState`, and `DragAndDrop`.
  - `Dispatch.cs`: drag event trickle-down/bubble-up dispatch via reflection.
  - `Channel.cs`: `FileChannel` polling `in.jsonl`, appending `out.jsonl`, atomically updating `cursor.json`.
  - `Recorder.cs`: `WalkRecorder` writing `walk.jsonl` (`unity-editor-simulator.walk`) and `frames/NNNNNN.png` via `GUIView.GrabPixels`.
- `contracts/`: closed JSON Schemas `simulator.schema.json` and `walk.schema.json`.
- `Samples~/DrivableWindow/`: copyable `EditorWindow` + `FileChannel` bootstrap and smoke tests.

## Verification

```sh
dotnet run --project dotnet-tests~/CoreE2E/CoreE2E.csproj
dotnet run --project dotnet-tests~/CoreE2E/CoreE2E.csproj -- --emit-walk out/walkthrough
```

- `dotnet-tests~/CoreE2E/CoreE2E.csproj`: headless CLI E2E contract floor over `Editor/Core/` (`CanonicalJson`, `Protocol`, `GateMath`, `Interaction`, `ChannelLog`) plus deterministic `walk.jsonl` and PNG frame emission for `stylus`.
- `dotnet-tests~/UnityCompileCheck/UnityCompileCheck.csproj`: compiles `Editor/**/*.cs` against `netstandard2.1` and explicit `-p:UnityManagedDir` or `UNITY_MANAGED_DIR` DLLs (`TreatWarningsAsErrors=true`, `LangVersion=9.0`).
- `Tests/Editor/SimulatorTests.cs` & `Samples~/DrivableWindow/Tests/Editor/DrivableSampleWindowSmokeTests.cs`: Unity Editor `[UnityTest]` E2E suites (run under Unity `-batchmode` without `-nographics`).
