# unity-editor-simulator

[English](README.md) / [简体中文](README.zh-CN.md)

Unity 2022.3+ UI Toolkit `EditorWindow` 驱动包：C# API、JSONL IPC 通道、裁剪/命中/焦点诊断与 PNG/JSONL 录制器。

* 按 `name` 定位控件；[`GateMath.cs`](Editor/Core/GateMath.cs) 校验裁剪、命中与焦点；[`Simulator.cs`](Editor/Simulator.cs) 派发事件
* [`Channel.cs`](Editor/Channel.cs)：按 [`simulator.schema.json`](contracts/simulator.schema.json) 提供 `in.jsonl`/`out.jsonl` IPC
* [`Recorder.cs`](Editor/Recorder.cs)：按 [`walk.schema.json`](contracts/walk.schema.json) 输出 `walk.jsonl` 与 PNG 帧供 [`stylus`](https://github.com/HeBtcd/stylus) 合成
* .NET 8 `CoreE2E` 与 [DrivableWindow](Samples~/DrivableWindow/README.md) 示例（CLI 参数：`-batchmode`，禁用 `-nographics`）

## 快速开始

.NET 8 SDK 或 Unity 2022.3+（[`package.json`](package.json)）：

```sh
dotnet run --project dotnet-tests~/CoreE2E/CoreE2E.csproj
dotnet run --project dotnet-tests~/CoreE2E/CoreE2E.csproj -- --emit-walk out/walkthrough
```

```jsonl
{"op":"find","name":"sample.increment"}
{"op":"event","at":"<data.els[0].at>","type":"click"}
{"op":"release"}
```

[冒烟测试](Samples~/DrivableWindow/Tests/Editor/DrivableSampleWindowSmokeTests.cs) · [编译检查](dotnet-tests~/UnityCompileCheck/UnityCompileCheck.csproj) · [MIT](LICENSE)
