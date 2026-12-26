# unity-editor-simulator

[English](README.md) / [简体中文](README.zh-CN.md)

Unity 2022.3+ package that drives live UI Toolkit `EditorWindow` trees from C# or a JSONL channel and reports why refused gestures failed.

* Finds controls by `name`, checks clipping, hit-testing, and focus in [`GateMath.cs`](Editor/Core/GateMath.cs), and runs events via [`Simulator.cs`](Editor/Simulator.cs)
* Serves external clients over [`Channel.cs`](Editor/Channel.cs) (`in.jsonl`/`out.jsonl`) per [`simulator.schema.json`](contracts/simulator.schema.json)
* Records `walk.jsonl` and PNG frames in [`Recorder.cs`](Editor/Recorder.cs) ([`walk.schema.json`](contracts/walk.schema.json)) for [`stylus`](https://github.com/HeBtcd/stylus)
* Includes .NET 8 `CoreE2E` tests and [DrivableWindow](Samples~/DrivableWindow/README.md) (CLI Unity needs `-batchmode`, not `-nographics`)

## Getting Started

Requires .NET 8 SDK for headless tests, or Unity 2022.3+ via [`package.json`](package.json):

```sh
dotnet run --project dotnet-tests~/CoreE2E/CoreE2E.csproj
dotnet run --project dotnet-tests~/CoreE2E/CoreE2E.csproj -- --emit-walk out/walkthrough
```

```jsonl
{"op":"find","name":"sample.increment"}
{"op":"event","at":"<data.els[0].at>","type":"click"}
{"op":"release"}
```

Tests: [smoke tests](Samples~/DrivableWindow/Tests/Editor/DrivableSampleWindowSmokeTests.cs), [compile check](dotnet-tests~/UnityCompileCheck/UnityCompileCheck.csproj). [MIT](LICENSE).
