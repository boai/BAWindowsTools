# BAWindowsTools

博爱 Windows 工具集。面向 Windows 11 22H2+ 的轻量系统工具箱，设计目标是清理、去广告、磁盘空间可视化、重复/相似图片与 AI 最佳照片选择。

设计文档：[docs/superpowers/specs/2026-12-07-bawindowstools-design.md](docs/superpowers/specs/2026-12-07-bawindowstools-design.md)

## 技术栈

- C# / .NET 10 LTS
- Avalonia 12（桌面 UI）
- NativeAOT（Windows 发布，后续接入）
- ONNX Runtime（可选本地 AI，后续接入）
- xUnit + 架构测试

## 开发环境（macOS）

需要 .NET 10 SDK。Homebrew 安装方式：

```bash
brew install dotnet@10
source scripts/env.sh
dotnet --version
```

`scripts/env.sh` 会设置 Homebrew 的 keg-only `dotnet@10` 路径，并把 NuGet HTTP 缓存指到可写目录（这台机器上 `~/.local/share/NuGet` 属于 root，默认不可写）。

## 构建与测试

```bash
source scripts/env.sh
dotnet restore
dotnet build
dotnet test
dotnet run --project src/BAWindowsTools.App
```

Store 渠道（只加载 `storeSafe` 模块）：

```bash
dotnet build src/BAWindowsTools.App/BAWindowsTools.App.csproj -p:Channel=Store
```

## 项目结构

```text
src/
  BAWindowsTools.Sdk/              # 公共契约、模块清单
  BAWindowsTools.App/              # Avalonia 壳
  BAWindowsTools.Core/             # 模块宿主、变更中心、隔离区、设置、IPC
  BAWindowsTools.Helper/           # 提权 Helper（M1 为普通进程）
  BAWindowsTools.Platform.Windows/ # Windows 平台实现
  BAWindowsTools.Platform.Mac/     # macOS 开发期实现
  BAWindowsTools.Modules.Cleaner/  # 清理模块
  BAWindowsTools.Modules.Debloat/  # 去广告模块
  BAWindowsTools.Modules.Photos/   # 图片模块
  BAWindowsTools.Modules.Disk/     # 磁盘模块
tests/
  BAWindowsTools.Core.Tests/          # Core 单元/集成测试
  BAWindowsTools.Architecture.Tests/  # 分层与 DllImport 约束
  BAWindowsTools.UI.Tests/            # ViewModel 测试
```

## 当前状态

M1 骨架已完成：

- SDK 契约与模块清单（渠道、权限、`storeSafe`、SDK 版本校验）
- 模块宿主（懒加载接口、失败隔离、Store 渠道过滤）
- 文件变更中心（持久化 + 撤销处理器）
- 隔离区（移动/恢复/冲突检测/过期清理）
- 模块设置（JSON 持久化）
- Helper IPC（JSON 行协议 + 命名管道客户端/服务端 + 端到端测试）
- Avalonia 壳（侧边导航、模块状态、平台/渠道信息）
- 架构测试（模块只依赖 SDK、Core 不依赖 UI、DllImport 限制在 Platform.Windows）
- CI：Windows/macOS 构建、测试、格式检查、Store 渠道构建

测试：39 个通过（Core 33、UI 2、Architecture 4）。

## License

[MIT](LICENSE) © 2026 孙博岩
