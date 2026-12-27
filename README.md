# unity-editor-simulator

[English](README.md) / [简体中文](README.zh-CN.md)

Unity 2022.3+ UI Toolkit `EditorWindow` driver: C# API, JSONL IPC channel, clipping/hit-test/focus diagnostics, and PNG/JSONL recorder.

* Control lookup by `name`; clipping, hit-test, and focus checks in [`GateMath.cs`](Editor/Core/GateMath.cs); event dispatch in [`Simulator.cs`](Editor/Simulator.cs)
* [`Channel.cs`](Editor/Channel.cs): `in.jsonl`/`out.jsonl` IPC conforming to [`simulator.schema.json`](contracts/simulator.schema.json)
* [`Recorder.cs`](Editor/Recorder.cs): emits `walk.jsonl` and PNG frames ([`walk.schema.json`](contracts/walk.schema.json)) for [`stylus`](https://github.com/HeBtcd/stylus)
* .NET 8 `CoreE2E` harness and [DrivableWindow](Samples~/DrivableWindow/README.md) sample (CLI Unity flags: `-batchmode`, omit `-nographics`)

## Getting Started

.NET 8 SDK or Unity 2022.3+ ([`package.json`](package.json)):

```sh
dotnet run --project dotnet-tests~/CoreE2E/CoreE2E.csproj
dotnet run --project dotnet-tests~/CoreE2E/CoreE2E.csproj -- --emit-walk out/walkthrough
```

```jsonl
{"op":"find","name":"sample.increment"}
{"op":"event","at":"<data.els[0].at>","type":"click"}
{"op":"release"}
```

[Smoke tests](Samples~/DrivableWindow/Tests/Editor/DrivableSampleWindowSmokeTests.cs) · [Compile check](dotnet-tests~/UnityCompileCheck/UnityCompileCheck.csproj) · [MIT](LICENSE)
