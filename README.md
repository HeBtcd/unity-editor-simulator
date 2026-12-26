# unity-editor-simulator

[English](README.md) / [简体中文](README.zh-CN.md)

Exercise a live Unity `EditorWindow` through its UI Toolkit tree. A test can find a control by name, send a gesture, check what changed and ask why another action was refused. Admitted events run inside the editor and can modify project assets. Use a disposable test project.

## Run the protocol tests without Unity

Run the [.NET 8 test harness](dotnet-tests~/CoreE2E/Program.cs) from the repository root. The second command also generates a deterministic sample recording for [stylus](https://github.com/HeBtcd/stylus).

```sh
dotnet run --project dotnet-tests~/CoreE2E/CoreE2E.csproj
dotnet run --project dotnet-tests~/CoreE2E/CoreE2E.csproj -- --emit-walk out/walkthrough
```

Look for `core-e2e: ok`, `out/walkthrough/walk.jsonl` and a `frames` directory. This checks parsing, interaction decisions and channel state using synthetic inputs. A real window requires the editor tests below.

## Drive the sample window

1. In Unity 2022.3 or later, add the local [package.json](package.json) in Package Manager. Import the **Drivable Window** sample and open **Window → Simulator → Drivable Sample**.
2. Run the [smoke tests](Samples~/DrivableWindow/Tests/Editor/DrivableSampleWindowSmokeTests.cs) in the Edit Mode test runner. For command-line runs, use `-batchmode` and keep graphics enabled. `-nographics` prevents window creation.
3. Verify that a click on `sample.increment` increments the counter. A click on `sample.disabled` should return `refused` with reason `disabled` and leave the count unchanged.

The [sample window](Samples~/DrivableWindow/Editor/DrivableSampleWindow.cs) gives each control a stable, unique `name` and attaches an `EditorSimulatorSession` and a `FileChannel` for the window lifetime. Pass these requests individually to `window.Simulator.Run(...)`. Replace `<address>` with `data.els[0].at` from the first response after checking there is exactly one match.

```jsonl
{"op":"find","name":"sample.increment"}
{"op":"event","at":"<address>","type":"click"}
{"op":"release"}
```

[GateMath](Editor/Core/GateMath.cs) evaluates visibility, clipping, hit testing and keyboard focus. [Interaction](Editor/Core/Interaction.cs) returns a result, a refusal or a list of effects. [Simulator](Editor/Simulator.cs) applies those effects. See the [request schema](contracts/simulator.schema.json) for selection, scrolling, keyboard input and drag operations.

For external clients, [FileChannel](Editor/Channel.cs) reads `in.jsonl`, appends replies to `out.jsonl` and tracks progress in `cursor.json`. The sample uses `Library/EditorSimulator/drivable-sample/`. The [recorder](Editor/Recorder.cs) writes [walk events](contracts/walk.schema.json) and numbered PNG frames. The [compile check](dotnet-tests~/UnityCompileCheck/UnityCompileCheck.csproj) requires Unity managed DLLs via `UNITY_MANAGED_DIR` or `-p:UnityManagedDir=...`.
