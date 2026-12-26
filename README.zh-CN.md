# unity-editor-simulator

[English](README.md) / [简体中文](README.zh-CN.md)

通过 UI Toolkit 元素树操作真实的 Unity `EditorWindow`。测试可按名称定位控件、执行手势、检查操作结果，并读取操作被拒绝的原因。通过检查的事件会在编辑器内执行，可能修改项目资源。请使用独立测试工程。

## 在 Unity 外验证协议

在仓库根目录执行 [.NET 8 测试程序](dotnet-tests~/CoreE2E/Program.cs)。第二条命令还会生成可供 [stylus](https://github.com/HeBtcd/stylus) 读取的确定性回放样本。

```sh
dotnet run --project dotnet-tests~/CoreE2E/CoreE2E.csproj
dotnet run --project dotnet-tests~/CoreE2E/CoreE2E.csproj -- --emit-walk out/walkthrough
```

检查输出中的 `core-e2e: ok`、`out/walkthrough/walk.jsonl` 和 `frames` 目录。这里用合成输入验证协议解析、交互决策和通道状态。真实窗口行为需要下方的编辑器测试。

## 操作示例窗口

1. 在 Unity 2022.3 或更高版本的包管理器中添加本地 [package.json](package.json)，导入 **Drivable Window** 样例，再打开 **Window → Simulator → Drivable Sample**。
2. 在 Edit Mode 测试运行器中执行[冒烟测试](Samples~/DrivableWindow/Tests/Editor/DrivableSampleWindowSmokeTests.cs)。从命令行启动时可用 `-batchmode`，须保留图形环境。`-nographics` 会阻止窗口创建。
3. 点击 `sample.increment` 后计数应增加。点击 `sample.disabled` 应返回 `refused`，原因为 `disabled`，计数保持不变。

[示例窗口](Samples~/DrivableWindow/Editor/DrivableSampleWindow.cs) 为控件设置稳定且唯一的 `name`，并随窗口启停 `EditorSimulatorSession` 和 `FileChannel`。将以下请求逐条传给 `window.Simulator.Run(...)`。确认第一条响应只有一个匹配项后，用 `data.els[0].at` 替换 `<address>`。

```jsonl
{"op":"find","name":"sample.increment"}
{"op":"event","at":"<address>","type":"click"}
{"op":"release"}
```

[GateMath](Editor/Core/GateMath.cs) 检查可见性、裁剪、命中和键盘焦点。[Interaction](Editor/Core/Interaction.cs) 给出查询结果、拒绝原因或待执行的操作，由 [Simulator](Editor/Simulator.cs) 在窗口中执行。选择、滚动、键盘输入和拖拽的参数见[请求协议](contracts/simulator.schema.json)。

外部程序可通过 [FileChannel](Editor/Channel.cs) 提交 `in.jsonl`，从 `out.jsonl` 读取回复。`cursor.json` 保存消费进度。示例通道目录为 `Library/EditorSimulator/drivable-sample/`。[录制模块](Editor/Recorder.cs) 输出[操作记录](contracts/walk.schema.json)和按序号命名的 PNG 帧。运行[编译检查](dotnet-tests~/UnityCompileCheck/UnityCompileCheck.csproj) 时，需用 `UNITY_MANAGED_DIR` 或 `-p:UnityManagedDir=...` 指定 Unity 托管程序集目录。
