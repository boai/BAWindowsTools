# BAWindowsTools

博爱 Windows 工具集。面向 Windows 11 22H2+ 的轻量系统工具箱，设计目标是清理、去广告、磁盘空间可视化、文件管理（跨格式重复文件 + 相似图片 AI 选优）。

设计文档：[docs/superpowers/specs/2026-12-07-bawindowstools-design.md](docs/superpowers/specs/2026-12-07-bawindowstools-design.md)

## 技术栈

- C# / .NET 10 LTS
- Avalonia 12（桌面 UI）
- NativeAOT（Windows 发布，后续接入）
- ONNX Runtime（可选本地 AI，后续接入）
- xUnit + 架构测试

## 下载与安装

Windows 完整版从 [GitHub Releases](https://github.com/boai/BAWindowsTools/releases) 下载 `BAWindowsTools-win-x64.zip` 与同页的 `SHA256SUMS`，下载后请校验 SHA-256。适用于 Windows 11 22H2（build 22621）及以上 x64；当前为未签名便携版，免费且采用 MIT 许可。

详细步骤（校验、SmartScreen、更新、数据位置、卸载）见 [docs/install.md](docs/install.md)。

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

打包 Windows 自包含便携版（需要 `zip`，以及 `shasum` 或 `sha256sum`）：

```bash
VERSION=1.0.0-beta.2 ./scripts/pack-windows.sh
```

产物：`artifacts/release/BAWindowsTools-win-x64.zip` 和 `artifacts/release/SHA256SUMS`。推送 `v*` 标签会触发 GitHub Actions 发布流水线并自动创建 Release。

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
  BAWindowsTools.Modules.Files/    # 文件管理模块
  BAWindowsTools.Modules.Disk/     # 磁盘模块
tests/
  BAWindowsTools.Core.Tests/          # Core 单元/集成测试
  BAWindowsTools.Architecture.Tests/  # 分层与 DllImport 约束
  BAWindowsTools.UI.Tests/            # ViewModel 测试
```

## 当前状态

M1 骨架 + M2 清理 + M3 去广告 + M4 文件管理 + M5 磁盘空间可视化 + M6 发布工程已完成：

- SDK 契约与模块清单（渠道、权限、`storeSafe`、SDK 版本校验）
- 模块宿主（懒加载接口、失败隔离、Store 渠道过滤）
- 文件变更中心（持久化 + 撤销处理器）
- 隔离区：查看已隔离项目、恢复到原位置（冲突时「恢复并重命名」）、二次确认的单个永久删除/清理过期项/清空全部；保留期可配置（默认 30 天），启动时自动清理过期项
- 模块设置、文件日志、Helper IPC（命名管道端到端测试）
- 清理引擎：规则库、扫描、预览、隔离执行、撤销；默认系统/浏览器缓存规则
- 去广告引擎：HKCU 注册表条目、应用/恢复/验证、撤销；默认 12 个广告/建议/搜索条目
- 文件管理引擎：跨格式精确重复（内容哈希，不同文件名可识别）+ 相似图片 dHash/质量评分最佳选择；一键合并全部 / 按组单独合并；合并进隔离区可撤销
- 文件管理预览：图片缩略图对比、Office/文本内容摘要、点击缩略图打开预览弹层；PDF 等暂以文档占位预览展示
- 文件管理分类：全部/图片/文档/视频/音乐/其他 Tab；每组可选择保留项（默认智能推荐），合并全部仅作用于当前分类
- 扫描范围：Windows 可选磁盘或文件夹，macOS 选文件夹；支持恢复默认用户目录
- 文件扫描在后台执行，提供页内雷达扫描动画、进度与取消，避免大目录扫描时 UI 卡死
- 磁盘空间可视化：目录扫描与体积聚合 + Treemap；点击下钻/上一级；NTFS MFT 直读后续接入
- 界面视觉：Windows 11 Fluent 风格（墨绿强调色、分层卡片、侧栏品牌区、空状态与浅/深色主题适配）
- Avalonia 壳：清理页、去广告页、文件管理页、磁盘页、模块导航与状态
- 架构测试、CI（Windows/macOS、Store 渠道、Windows artifact）
- 发布工程：版本 `1.0.0-beta.2`；打包脚本与 GitHub Actions 发布流水线；自包含 win-x64 便携 zip 与 SHA-256 校验和；中文安装文档
- 应用内“关于与更新”页：手动检查更新、下载并校验 SHA-256（暂不支持静默自动替换）

测试：见 CI 输出（Windows/macOS 矩阵，覆盖 Core、各功能模块、UI 与架构测试）。

## License

[MIT](LICENSE) © 2026 孙博岩
