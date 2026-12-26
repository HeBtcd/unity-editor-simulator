# unity-editor-simulator

[English](README.md) / [简体中文](README.zh-CN.md)

Unity 2022.3+ 包，通过 C# 或 JSONL 通道驱动实时 UI Toolkit `EditorWindow` 并报告拒因。

* 按 `name` 找控件，在 [`GateMath.cs`](Editor/Core/GateMath.cs) 校验裁剪、命中与焦点，由 [`Simulator.cs`](Editor/Simulator.cs) 执行事件
* 通过 [`Channel.cs`](Editor/Channel.cs)（`in.jsonl`/`out.jsonl`）按 [`simulator.schema.json`](contracts/simulator.schema.json) 接外部脚本
* 用 [`Recorder.cs`](Editor/Recorder.cs) 按 [`walk.schema.json`](contracts/walk.schema.json) 输出 `walk.jsonl` 与 PNG 帧供 [`stylus`](https://github.com/HeBtcd/stylus) 回放
* 含 .NET 8 `CoreE2E` 与 [DrivableWindow](Samples~/DrivableWindow/README.md) 样例（CLI 须带 `-batchmode` 且勿用 `-nographics`）

## 快速开始

需要 .NET 8 SDK 或 Unity 2022.3+（[`package.json`](package.json)）：

```sh
dotnet run --project dotnet-tests~/CoreE2E/CoreE2E.csproj
dotnet run --project dotnet-tests~/CoreE2E/CoreE2E.csproj -- --emit-walk out/walkthrough
```

```jsonl
{"op":"find","name":"sample.increment"}
{"op":"event","at":"<data.els[0].at>","type":"click"}
{"op":"release"}
```

测试见[冒烟测试](Samples~/DrivableWindow/Tests/Editor/DrivableSampleWindowSmokeTests.cs)与[编译检查](dotnet-tests~/UnityCompileCheck/UnityCompileCheck.csproj)。[MIT](LICENSE)。
