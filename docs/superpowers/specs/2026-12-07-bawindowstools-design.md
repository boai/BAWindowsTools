# BAWindowsTools 设计文档

> 状态：草案 v0.4（文件管理范围修订，待终审）
> 日期：2026-12-07（v0.4 更新于 2026-12-09）
> 作者：孙博岩、Claude
> 变更：v0.2 评审修订；v0.3 组件化/质量流程/Store 双通道；v0.4 将图片模块扩展为文件管理（跨格式重复文件 + 相似图片最佳选择 + 合并/撤销）
> 许可：MIT（见仓库 LICENSE）
> 说明：本文档是设计阶段产物，不包含实现代码；任何实现都必须先通过本文档评审。

## 0. 摘要

BAWindowsTools 是一个面向 Windows 11 及后续版本的轻量系统工具箱。第一版聚焦四件事：**垃圾清理、一键去广告/减负、磁盘空间可视化、文件管理（重复文件 + 相似图片 AI 选优）**。

设计原则：轻量、本地优先、所有系统修改可回滚、默认不碰用户数据、不捆绑不弹窗。

技术栈：**C# / .NET 10 LTS + Avalonia（NativeAOT 发布）**。Rust 仅作为可选的性能核心（全盘扫描、哈希、感知哈希、图片解码），通过 P/Invoke 调用，不是第一版必选项。

## 1. 背景与目标

### 1.1 问题

Windows 清理/优化工具市场两极分化：

- 单点工具很强，但分散：WizTree 做空间分析、Everything 做搜索、Dism++ 做系统维护，用户要装一堆。
- 一站式工具普遍存在捆绑安装、广告弹窗、不可逆修改、误删风险；用户不敢点「一键清理」。
- 国内用户还有两个特殊痛点：微信/QQ 占用巨大、C 盘告急；系统广告和预装应用多。

结果是：用户需要的是「敢用、看得懂、能撤销」的工具，而不是又一个清理大师。

### 1.2 产品定位

一个中文优先、本地优先、可回滚的 Windows 工具箱：

- 清理 + 去广告 + 磁盘 + 文件管理（含图片 AI）四件事一站式完成。
- 每个操作都能预览、能解释、能撤销。
- 轻量：不常驻、不偷跑、不弹广告。
- 对国内软件（微信/QQ/钉钉）有缓存清理规则；聊天数据库和接收文件默认只读展示，不删除。

### 1.3 目标（MVP）

1. 用户能在 10 分钟内完成一次安全的 C 盘清理，并确认结果可恢复。
2. 一键关闭 Windows 主要广告/推荐位，且能一键恢复；Windows 更新重置后能检测并提示。
3. 全盘空间可视化的速度达到「秒级出图、可下钻」的体验。
4. 文件管理：不同文件名的重复文件按内容识别（覆盖办公文档/音频/视频/图片等常用格式），相似图片给出最佳选择；支持一键合并全部或按组单独合并。
5. 基础安装包目标 < 40MB（验收允许约 60MB；AI 运行时/编解码/模型可选下载）、空闲内存 < 120MB、冷启动 < 1s。
6. 组件化：第一方功能全部以模块实现，模块边界由架构测试强制；扩展点稳定，第三方二进制插件为 P2（仅完整版）。
7. Store 就绪：架构从 M1 起支持 Microsoft Store 双通道；Store 版为功能子集，完整版仍是主渠道。

### 1.4 非目标

- 不做杀毒、不做防火墙、不做驱动更新（驱动源不可靠且风险高）。
- 不做系统激活/破解、不做反作弊绕过、不做内核驱动注入。
- 不做游戏加速器的内核态功能。
- 不做云盘/同步。
- 不做完整的跨平台产品；Avalonia 保留跨平台能力，但 MVP 只支持 Windows 11 22H2+ x64。

### 1.5 反目标（宁可失败也不能出现）

- 删除/损坏用户文档、照片、聊天记录等个人数据。
- 静默上传用户文件、照片、路径或使用数据。
- 任何不可逆的系统修改且没有备份/还原点。
- 捆绑安装、广告弹窗、诱导付费。
- 触碰 Windows 激活、反作弊、安全组件（Defender 等）。

## 2. 用户与场景

### 2.1 用户画像

- 主力：Windows 11 个人用户（中文），C 盘 128–512GB，装了微信/QQ/游戏/办公软件。
- 次级：帮家人朋友维护电脑的「懂一点」用户；开发者/玩家。
- 共同点：怕误删、怕广告、希望「点一下就好」，但需要看得懂在做什么。

### 2.2 核心场景

1. **新机初始化**：去广告、卸预装、装常用软件、基础优化，一次跑完。
2. **C 盘告急**：扫描 → 给出「删什么/迁什么」建议 → 执行 → 可回滚。
3. **文件/照片整理**：找出不同名字的重复文件、相似照片，给出推荐保留项，一键或按组合并。
4. **磁盘空间分析**：Treemap 下钻，定位大文件/大目录。
5. **系统变慢/广告变多**：一键体检，列出可安全优化的项。

### 2.3 开发与测试环境

- 开发机：macOS（Avalonia UI 和大部分逻辑可直接运行/调试）。
- 测试机：家中 Windows 11 台式机 + 笔记本；必要时用 Windows 11 虚拟机。
- CI：GitHub Actions `windows-latest` 负责 Windows 构建、单测、打包；macOS runner 负责 UI 构建和静态检查。
- Windows 专属模块（注册表/服务/VDS/MFT）集中在平台层，Mac 上用只读 stub 或 mock 保证 UI 可跑。

## 3. 约束

- **系统版本**：最低 Windows 11 22H2（build 22621）x64；不兼容 Windows 10。通过能力探测（build number + API 存在性）适配后续版本（含 Windows 12，若发布）。规则和条目数据带版本范围，不把版本号写死在代码里。
- **签名**：MVP 发未签名便携版；代码签名和 SmartScreen 白名单作为 M6 之后的工作（见 §7.7、§12）。
- **轻量指标**：安装包 < 40MB（不含模型）；空闲内存 < 120MB；冷启动 < 1s；默认无后台常驻。
- **本地 AI 优先**：照片评分默认本地推理；任何云端 AI 必须默认关闭、显式同意。
- **权限最小化**：主界面 asInvoker；高危操作才弹 UAC。
- **单人 + AI 开发**：模块边界清晰、文档先行、测试自动化，控制复杂度。
- **开源许可**：MIT；第三方依赖和 AI 模型必须做许可证审计。
- **组件化**：模块只依赖 SDK 契约，不互相引用；禁止模块直接 P/Invoke；架构测试强制边界。
- **质量流程**：每个 PR 评审 + 自动化测试 + 安全扫描；破坏性测试只在一次性 Windows VM 快照中执行。
- **Store 约束**：从 M1 起，每个模块/条目声明 `storeSafe`、权限和渠道；Store 版必须在普通用户权限下完整可用，不包含提权 Helper，不加载第三方二进制代码。

## 4. 技术选型

### 4.1 结论

| 层 | 选择 |
|---|---|
| 语言/运行时 | C# / .NET 10 LTS |
| UI | Avalonia（最新稳定版）+ CommunityToolkit.Mvvm |
| 发布 | NativeAOT 单文件（Windows x64）；必要时裁剪 + ReadyToRun 兜底 |
| 本地 AI | ONNX Runtime（CPU，DirectML 可选）+ ONNX Runtime GenAI（P2 自然语言） |
| 安装/更新 | Velopack（完整版）+ MSIX（Store 版，Store 管理更新） |
| 性能核心（可选） | Rust cdylib（扫描/哈希/感知哈希/图片解码），第一版不引入 |

### 4.2 备选方案与取舍

| 方案 | 优势 | 代价 | 结论 |
|---|---|---|---|
| **C# + Avalonia** | Windows API 生态最全；桌面 UI 成熟；Mac 上可开发；AOT 够轻 | 包体 30–60MB；不是「最潮」语言 | **选中** |
| C# + WinUI 3 | 最原生的 Win11 观感（Mica/Fluent） | 只能在 Windows 构建；包体 100MB+；不支持 NativeAOT | 备选；观感优先时再评估 |
| Rust + Tauri 2 | 包体最小、内存安全、性能上限高 | VDS/COM/WMI/ETW 开发与调试成本高；需要维护 Rust + Web 前端两套 | 不选；可作为未来重写选项 |
| Go + Wails/Fyne | 后端/CLI 强 | 桌面 GUI 生态弱；COM 互操作成本高；ONNX 绑定不成熟 | 不选 |
| Electron / Python / Flutter | 生态熟 | 重、启动慢、误报/分发差、系统集成弱 | 不选 |

### 4.3 为什么即使不考虑开发难度，也不选 Rust/Go

产品的瓶颈不是语言性能，而是三件事：

1. **Windows API 的广度**：VDS/存储管理 API、WMI、ETW、计划任务、服务、注册表、Shell 集成。C# 有官方库或成熟的 COM 互操作路线，案例多；Rust 多为社区绑定，Go 的 COM 生态更弱。
2. **验证成本**：分区、服务、注册表操作的风险在运行时行为，不在编译期。C# 的调试链、符号、文档更成熟；AI 在资料少的 API 上更容易生成「看起来对但跑不通」的代码。
3. **桌面 UI 原生度**：Avalonia/WinUI 3 为 Windows 桌面设计，输入法、DPI、无障碍、Mica 现成；Tauri 的 Web UI 需要额外补原生感。

Rust 的正确位置是性能核心（扫描/哈希/图片处理），而不是整个产品的主体。

### 4.4 关键依赖

- CsWin32：Win32 P/Invoke 源码生成。
- CommunityToolkit.Mvvm：MVVM。
- ImageSharp / SkiaSharp：图片解码与缩略图；HEIC/AVIF 走 Windows WIC 兜底。
- ONNX Runtime：本地 AI 推理。
- Velopack：安装与更新。
- LibreHardwareMonitor：温度/硬件信息（P1）。
- BLAKE3：高速哈希（C# 绑定或 Rust 核心）。

## 5. 产品范围与路线图

### 5.1 MVP（P0）

| 模块 | 范围 | 验收要点 |
|---|---|---|
| 清理引擎 | 系统垃圾、浏览器缓存、微信/QQ 等应用缓存（仅缓存）；大文件/空目录只读展示与建议；规则随版本签名发布；隔离区可恢复 | 扫描准确、可预览、可恢复、不碰聊天记录/接收文件/用户目录 |
| 一键去广告 | 开始菜单推荐、锁屏推广、设置建议、搜索热点、资源管理器推广、Edge/Copilot 推广、通知小贴士、遥测/广告 ID | 逐项可开关、可一键恢复、更新重置后可检测 |
| 预装应用卸载 | Appx/winget 卸载，附包名和恢复说明 | 可卸载、可恢复（能恢复的才提供） |
| 磁盘空间可视化 | NTFS MFT 解析 + Treemap，下钻、搜索、打开/定位 | 1M 文件 < 15s，UI 不卡 |
| 文件管理 | 任一常用格式精确重复（内容哈希，不同文件名可识别）+ 相似图片分组 + 最佳选择；一键合并全部 / 按组单独合并；删除进隔离区 | 精确重复 100% 召回；相似图片可解释；合并保留推荐项并可撤销 |
| 基础底座 | SDK/模块宿主、模块清单校验、提权 Helper、变更中心、隔离区、设置、自动更新（先 GitHub，可切换源） | 每个修改可撤销；Helper 拒绝非白名单命令；模块可禁用/隔离 |

**清理边界（安全红线）**：微信/QQ 只清缓存（图片/视频/临时文件）；聊天数据库、接收文件、Documents/Desktop/Downloads 一律只读展示，不删除。大文件扫描只给建议，执行删除必须逐项确认且默认不勾选。

**定时清理不在 MVP**：P1 才提供可选的计划任务，且只生成建议/预览，不自动删除。

### 5.2 P1

- C 盘搬家助手（微信/QQ/下载/浏览器缓存迁到其他盘，junction + 回滚）。
- 分区安全子集（新建/删除/格式化/扩容/收缩；不做数据搬移）。
- 启动项 / 服务 / 计划任务管理（带解释和安全预设）。
- 可选的定时清理（默认关闭，只生成建议/预览，不自动删）。
- 系统修复（SFC/DISM/CHKDSK 可视化）、蓝屏 minidump 分析。
- 文件管理进阶（音频/视频指纹、Office 近似文档、人脸聚类、ONNX 美学模型）。
- 网络诊断（连通性/DNS/端口/连接列表）。
- Microsoft Store 版（MSIX，非管理员功能子集；不包含提权 Helper；完整版仍是主渠道）。

### 5.3 P2

- 无损移动分区、磁盘克隆/迁移（最高风险，单独设计）。
- 极速文件搜索（USN Journal）。
- 自然语言操作（本地小模型 → 工具调用）。
- 按进程流量监控、文件粉碎。
- 第三方二进制插件生态（仅完整版；Store 版不支持）。

### 5.4 明确不做

- 激活/破解、反作弊绕过、驱动注入、关闭 Defender。
- 驱动更新、系统封装、PE 工具。
- 浏览器插件、移动端。

## 6. 架构

### 6.1 总体结构

```mermaid
flowchart LR
    UI[Avalonia UI 进程<br/>asInvoker] -->|命名管道| H[Helper 进程<br/>按需提权]
    UI --> MH[模块宿主]
    MH --> CL[清理模块]
    MH --> DB[去广告模块]
    MH --> FM[文件管理]
    MH --> DK[磁盘模块]
    MH --> CC[变更中心]
    CC --> Q[隔离区]
    H --> WA[Windows API<br/>注册表/服务/存储/WMI/ETW]
    MH --> RU[签名规则库]
    MH --> AI[ONNX Runtime]
```

### 6.2 进程与权限模型

- **UI 进程**：`asInvoker`，负责界面、扫描编排、预览、结果展示。
- **Helper 进程**：只在需要时通过 UAC 启动，执行高危操作；命名管道通信（ACL：当前用户 + Administrators）。
- **命令白名单**：Helper 只接受类型化命令（如 `Cleaner.DeleteFiles`、`Debloat.ApplyItem`、`Disk.CreatePartition`），校验 payload；不提供任意 shell/进程执行。
- **批量提权**：一次操作会话内合并多个请求，减少 UAC 弹窗；会话结束即退出。
- **MVP 不常驻服务**：不做定时清理，也不安装常驻服务；P1 才提供可选的计划任务，且只生成建议/预览，不自动删除。

### 6.3 模块系统

- `IModule` 契约：id、名称、描述、图标、所需权限、风险等级、初始化、页面、命令。
- 第一版模块编译进主程序；外部插件（P2）必须签名并声明权限。
- 模块隔离：独立设置命名空间、日志、规则命名空间；单模块异常不拖垮宿主。
- 功能开关：按模块/条目灰度发布。

### 6.4 规则即数据

- 清理规则、去广告条目、模型清单都是带版本的 JSON，独立于程序更新。
- 规则库使用 Ed25519 签名；客户端内置公钥，支持密钥轮换。
- 更新流程：HTTPS 下载 → 验签 → schema 校验 → 原子替换 → 可回滚。
- MVP 规则随应用版本发布，由发布流水线签名；密钥由维护者持有；热更新通道预留，但 MVP 不收社区规则。
- 规则带 `minWindowsBuild` / `maxWindowsBuild`，适配 Win11/Win12 不重发程序。

### 6.5 变更中心与隔离区

- 每次特权修改生成 undo 记录（before/after 快照、撤销处理器、时间、模块）。
- 系统级修改前尝试创建系统还原点；系统保护关闭时提示用户，不强制开启。
- 写前日志（WAL）：崩溃/断电后启动时检测未完成操作，提供回滚。
- 删除默认进隔离区。隔离区优先放在非系统卷；只有 C 盘时，用户选择「保留 7 天后释放」或「立即永久删除（二次确认）」。
- 同卷移动是重命名，不释放空间；报告必须区分「已隔离」和「已实际释放」，不能虚报释放空间。
- 元数据记录原始路径、时间、大小；默认 30 天/10GB 上限，按时间淘汰。

### 6.6 平台抽象与开发环境

- `Platform/Windows`：注册表、服务、任务计划、存储、MFT、ETW。
- `Platform/Mac`：开发期只读 stub/mock（目录扫描、UI 预览），保证 UI 可在 Mac 跑。
- 平台能力通过 `IPlatformService` 暴露，模块不直接 P/Invoke。

### 6.7 建议目录结构

```text
src/
  BAWindowsTools.Sdk/              # 公共契约、扩展点、清单模型（NuGet）
  BAWindowsTools.App/              # Avalonia 壳与导航
  BAWindowsTools.Core/             # 宿主核心：模块宿主、规则引擎、变更中心、隔离区
  BAWindowsTools.Helper/           # 提权 Helper + IPC
  BAWindowsTools.Platform.Windows/ # Win32/COM/WMI/ETW/MFT
  BAWindowsTools.Platform.Mac/     # 开发期 stub
  BAWindowsTools.Modules.Cleaner/
  BAWindowsTools.Modules.Debloat/
  BAWindowsTools.Modules.Files/
  BAWindowsTools.Modules.Disk/
plugins/                            # 第三方插件（完整版，P2）
tests/
  BAWindowsTools.Architecture.Tests/
  BAWindowsTools.Core.Tests/
  BAWindowsTools.Platform.Tests/
  BAWindowsTools.UI.Tests/
  BAWindowsTools.Performance.Tests/
  fixtures/
rules/
  schema/
  core/
docs/
```

### 6.8 组件化与扩展架构

**分层与依赖方向**

```text
App（壳） ──► Core（宿主） ──► Sdk（契约）
                 │                 ▲
                 ├──► Modules ─────┘
                 └──► Platform 实现 Sdk 接口
```

- `Sdk` 只包含契约、清单模型、扩展点，不依赖 UI/平台。
- `Modules` 只依赖 `Sdk`，不引用其他模块，不直接 P/Invoke、调注册表或起进程。
- `Core` 负责模块发现、加载、服务注入、变更中心，以及规则/模型/插件存储。
- `Platform.Windows` 实现 `Sdk` 中的平台接口；`Platform.Mac` 是开发期 stub。
- 架构测试强制：模块之间互相引用、模块直接 P/Invoke、跨层依赖，都会让 CI 失败。

**模块即插件**

第一方功能全部以模块实现，使用和第三方插件相同的契约；这样 SDK 从第一天就被真实使用，而不是事后补。

模块清单（嵌入包内或 sidecar JSON）：

```json
{
  "id": "com.bawindowstools.cleaner",
  "name": "清理",
  "version": "1.0.0",
  "sdkVersion": "1.0",
  "minHostVersion": "1.0.0",
  "entry": "BAWindowsTools.Modules.Cleaner.dll",
  "capabilities": ["nav.page", "dashboard.card", "scan.provider", "rule.pack"],
  "permissions": ["filesystem.read", "filesystem.delete", "elevation.broker"],
  "storeSafe": true,
  "channels": ["full", "store"]
}
```

**稳定扩展点（SDK 1.x）**

- 导航页面 / 设置分区
- 仪表盘卡片
- 扫描提供者（向清理/体检贡献结果）
- 清理规则包（数据）
- 去广告条目包（数据）
- 文件/照片右键动作
- 报告导出器
- 后台维护任务（P1，可选、可关闭）

**宿主提供的服务契约**

`IShell`、`INavigation`、`IDialog`、`INotification`、`ISettingsStore`、`ILog`、`IChangeJournal`、`IQuarantine`、`IElevationBroker`、`IRuleStore`、`IModelStore`、`IPlatformInfo`。

**模块隔离与生命周期**

- 每个模块独立 `AssemblyLoadContext`，按需懒加载，保证冷启动 < 1s。
- 模块初始化失败只禁用该模块，不影响宿主；提供「安全模式」（只加载核心）。
- UI 通过 Avalonia `ViewLocator`/`DataTemplate` + 区域管理器组合，模块不直接操作主窗口。
- 设置按模块命名空间隔离；日志按模块分区、结构化、脱敏、按大小轮转。
- 可卸载模块（collectible ALC）在 MVP 不强制，但设计上避免静态事件和未释放资源。

**SDK 交付**

- NuGet 包 `BAWindowsTools.Sdk` + `dotnet new bawt-module` 模板 + 示例模块 + API 文档。
- 公共 API 用 `Microsoft.CodeAnalysis.PublicApiAnalyzers` 锁定；破坏性变更必须升主版本。
- 兼容策略：宿主 1.x 支持 SDK 1.x 构建的模块；主版本不兼容时在加载前明确拒绝并提示。

### 6.9 插件权限、签名与供应链

- 清单声明权限：文件系统范围、注册表范围、网络、提权、后台任务；首次使用时由宿主向用户展示并征得同意。
- 第一方模块随应用签名；第三方插件（P2）要求发布者签名 + 用户信任提示；未签名插件只允许开发者模式，且绝不出现在 Store 版。
- 插件包校验：签名 + 哈希 + SBOM；加载前验证清单与宿主版本范围。
- Store 版禁止加载第三方二进制代码；只允许第一方模块 + 签名的数据包（规则/条目/模型清单）。
- 供应链：依赖锁定、漏洞扫描、SBOM（CycloneDX）、构建来源可追溯。

### 6.10 双通道：完整版与 Store 版

Microsoft Store 对系统工具类应用有硬约束：MSIX 按用户安装、full-trust 以 mediumIL 运行，WACK 的 UAC 测试要求应用不得请求管理员提权或 UIAccess；不能下载执行会改变已描述功能的远程代码；更新必须走 Store。因此采用双通道。

| 能力 | 完整版（便携/安装包） | Store 版（MSIX） |
|---|---|---|
| 第一方模块 | 全部 | 仅 `storeSafe: true`，且无管理员依赖 |
| 第三方二进制插件 | 支持（P2） | 禁止 |
| 规则/条目/模型清单（数据） | 支持 | 支持（签名数据；不驱动任意代码） |
| 自动更新 | Velopack | Microsoft Store 管理 |
| 提权 Helper | 支持 | **不提供**（不得请求管理员提权） |
| 分区/服务/机器级注册表/计划任务 | 支持 | 禁止（需管理员） |
| MFT 直读（空间可视化） | 支持 | 不支持；降级为目录遍历 |
| 去广告 | HKLM/HKCU/计划任务/hosts | 仅 HKCU + 文档化设置，逐项用户确认 |
| AI 模型下载 | 支持 | 支持（签名数据；功能描述需覆盖） |
| 打包/签名 | Velopack + 自签名（后续 OV/EV） | MSIX，Store 重新签名 |

- 同一个代码库，编译期 `Channel=Full|Store`；Store 构建由 CI 生成功能清单，只包含 `storeSafe` 且无管理员依赖的模块。
- Store 版数据目录遵守 MSIX：只写 `ApplicationData`/`LocalCache`，不写安装目录、不写 HKLM（会被拒绝或虚拟化）。
- Store 版不创建系统还原点、不写 HKLM；变更中心只记录可撤销的用户级变更（HKCU/文件）。
- Store 版的核心路径必须在普通用户权限下完整可用；取消 UAC/无管理员时不得崩溃或静默降级。
- 不在运行时用开关绕过 Store 限制；被政策禁止的能力在 Store 版中不编译/不暴露。
- 完整版仍是主渠道；Store 版用于发现、信任和轻量用户，功能子集要在商店描述中明确。
- 如果某个卖点无法满足 Store 政策，不为了上架弱化完整版；在 Store 版中隐藏并说明。

## 7. 关键设计

### 7.1 清理引擎

#### 7.1.1 规则模型

规则是数据，不是代码。每条规则至少包含：

```json
{
  "id": "system.temp.user",
  "name": "用户临时文件",
  "category": "system",
  "risk": "safe",
  "roots": ["%TEMP%"],
  "include": ["**/*"],
  "exclude": ["**/important/**"],
  "fileAgeDays": 1,
  "requiresElevation": false,
  "storeSafe": true,
  "deleteMode": "quarantine",
  "minWindowsBuild": 22621,
  "description": "当前用户临时目录中超过 1 天的文件"
}
```

- `risk`：`safe`（安全）/ `caution`（谨慎）/ `protected`（只展示，不建议删）。
- `storeSafe`：该规则是否适合 Store 版（无管理员、使用文档化方法）；Store 构建只加载 `storeSafe: true` 且 `requiresElevation: false` 的规则。
- `roots` 必须显式声明；引擎拒绝删除 roots 之外的路径。
- 支持环境变量展开、通配符、排除项、文件年龄、大小上限、属性过滤（隐藏/系统/只读）。
- 规则库带版本号和签名；更新不影响已保存的用户选择。

#### 7.1.2 扫描与执行流程

1. 加载规则 → 按当前 Windows 版本过滤。
2. 扫描：并行遍历，统计大小、文件数、最后修改时间；跳过重解析点（junction/symlink）。
3. 安全检查：受保护目录、文件占用（Restart Manager）、年龄阈值、白名单。
4. 预览：按规则分组展示，用户逐项勾选；默认只勾选 `safe`。
5. 执行：Helper 校验 → 移动到隔离区（或永久删除，需二次确认）→ 写 undo 记录。
6. 报告：释放空间、跳过项、错误项；可导出/复制。

#### 7.1.3 安全策略

- 受保护路径硬编码拒绝：系统目录、用户文档、桌面、下载、微信/QQ 聊天数据库与接收文件目录。这些位置只允许只读展示，不允许删除。
- 微信/QQ 只清缓存目录（图片/视频/临时文件）；不碰聊天记录和接收文件。
- 不删除正在使用的文件；不删除小于年龄阈值的临时文件（默认 1 天）。
- 默认跳过隐藏/系统文件，除非规则显式声明。
- 所有删除可恢复（隔离区），永久删除必须逐项确认。
- 规则上线前在测试 VM 上跑 fixture（见 §11）。

#### 7.1.4 隔离区

- 位置：优先非系统卷（如 `D:\BAWindowsTools\Quarantine\<id>\`）；只有 C 盘时放在 `%LOCALAPPDATA%\BAWindowsTools\Quarantine\<id>\`，并提示空间不会立即释放。
- 元数据：原始路径、删除时间、规则 id、大小、哈希。
- 恢复：校验目标路径未被占用，冲突时提供「恢复并重命名」。
- 自动清理：默认 30 天；用户可配置；上限 10GB，超出按时间淘汰。系统卷隔离区在清理前不释放空间，UI 必须明确显示「已隔离」而非「已释放」。

### 7.2 一键去广告

#### 7.2.1 条目模型

```json
{
  "id": "ads.startmenu.recommendations",
  "name": "开始菜单推荐内容",
  "category": "ads",
  "risk": "safe",
  "storeSafe": true,
  "apply": [
    { "type": "registry", "hive": "HKCU", "path": "Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced", "name": "Start_IrisRecommendations", "kind": "dword", "value": 0 }
  ],
  "restore": [
    { "type": "registry", "hive": "HKCU", "path": "Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced", "name": "Start_IrisRecommendations", "kind": "dword", "value": 1 }
  ],
  "verify": [
    { "type": "registryEquals", "hive": "HKCU", "path": "Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced", "name": "Start_IrisRecommendations", "value": 0 }
  ],
  "minWindowsBuild": 22621,
  "requiresElevation": false,
  "notes": "Windows 更新可能重置，需复检"
}
```

- 机制类型：注册表、计划任务禁用/删除、服务禁用、Appx 卸载、hosts 条目、防火墙规则。
- 条目同样携带 `storeSafe`；Store 版只加载 HKCU/用户态、且使用文档化方法的条目。
- 每个条目必须有 `apply` / `restore` / `verify`；没有恢复方案的条目不允许上线。
- 风险分级：安全（推荐默认勾选）/ 谨慎（需说明）/ 不推荐（仅高级模式）。

#### 7.2.2 应用、恢复与复检

- 应用前导出受影响注册表键，写入变更中心。
- 应用后立即 `verify`；失败则回滚并报告。
- 启动时/每 24h 复检一次已应用条目；发现被 Windows 更新重置，提示「有 N 项被重置，是否重新应用」。
- 「恢复 Windows 默认」按条目 restore，或按变更中心整体撤销。
- 不修改安全组件、不关闭 Defender、不碰激活相关键。

### 7.3 文件管理与重复/相似文件

#### 7.3.1 处理流程

1. 用户选择扫描范围（默认用户目录：图片、文档、下载、音乐、视频；可扩展到自定义目录）。
2. **精确重复（所有常用格式）**：按文件大小预筛 → 内容哈希（M4 用 SHA-256；后续可换 BLAKE3）→ 内容完全相同即同一组；文件名、扩展名、路径不同也能识别。覆盖 Office 文档、PDF、音频、视频、压缩包、图片、安装包等。
3. **相似图片**：仅对图片（JPG/PNG/BMP/GIF 等）解码 → 64 位 dHash（后续 pHash/aHash 投票）→ 汉明距离聚类（默认阈值 8）→ 分组；已进入精确重复组的图片不重复参与相似分组。
4. **最佳选择**：
   - 精确重复：按「位置优先、文件名质量、最早创建时间」打分，选出推荐保留项；内容相同，评分只用于避免误删原始文件。
   - 相似图片：本地质量评分（清晰度/拉普拉斯方差、曝光、分辨率）；ONNX 美学/人脸模型作为可替换评分器接入（模型许可证审计后再启用）。
5. 组内展示每个文件的路径、大小、分数和推荐理由；用户确认后执行合并。
6. **合并 = 保留推荐项，其余文件移入隔离区**；支持「一键合并全部」和「按组单独合并」；默认不自动删除。

#### 7.3.2 重复分组

- 枚举：跳过重解析点、隐藏/系统文件、零字节文件；只读扫描。
- 精确重复：按大小分组，仅对同大小候选计算 SHA-256；不同文件名/扩展名不影响识别。
- 相似图片：dHash + 4×16 位分带候选，汉明距离 ≤ 8 的并查集聚类；EXIF 方向后续处理。
- 排除：图标、超小图片、系统目录；大组分批展示。

#### 7.3.3 最佳选择规则

- 精确重复评分：
  - 位置优先级：Documents/Pictures/Music/Videos > Desktop > Downloads > 用户目录其他位置 > Temp/AppData/ProgramData。
  - 文件名质量：不含 copy/副本/(1)/- 复制；名字更短更干净加分。
  - 时间：组内最早创建时间加分（视为原始文件）。
  - 总分排序，最高分为推荐保留；同分按路径序。
- 相似图片评分：
  - 清晰度、曝光、分辨率加权；分数和推荐理由必须展示。
  - 评分是辅助建议，不是事实；可手动改选（P1）。
- ONNX 美学/人脸闭眼模型：接口预留，模型必须商用+再分发许可明确；默认本地推理。

#### 7.3.4 合并与撤销

- 每组保留一个文件（推荐项或用户改选），其余移入隔离区。
- 每个组合并写一条变更记录，UndoKind `files.merge`，撤销时从隔离区恢复全部文件。
- 合并前预览组内文件；默认不自动执行；报告区分「已隔离」和「已释放」。
- 「一键合并全部」只处理推荐项明确的组；「单独合并」按组执行。

#### 7.3.5 性能与隐私

- 哈希并行、限制并发；只对同大小候选做哈希；相似图片只处理图片。
- 目标：10,000 个候选文件精确去重 < 60s（NVMe SSD）；相似图片评分只跑候选组。
- 文件路径/图片只在本机处理；日志可脱敏；不上传。

### 7.4 磁盘空间可视化

- NTFS：直接读取 `$MFT` 构建文件树（只读，需要管理员）；非 NTFS/无权限时降级为目录遍历。
- 解析要点：FILE 记录 fixup、属性列表、父引用；跳过元文件；处理硬链接（按引用计数去重）。
- UI：squarified Treemap，按类型着色，支持下钻、面包屑、搜索、右键打开/定位/删除到回收站。
- 性能目标：1M 文件 < 15s；增量刷新（P1 用 USN Journal）。
- Store 版无管理员权限时降级为目录遍历，性能目标单独设定（不承诺 MFT 级速度），UI 显示进度、可取消。
- 只读；删除走回收站并二次确认，不做原始磁盘写入。

### 7.5 分区（P1，安全子集）

**第一版不做分区**；P1 只做 Windows 原生能安全完成的操作，且必须单独评审。

- API：优先 Windows Storage Management API（WMI），VDS 作为兜底。
- 支持：列出磁盘/分区/卷；在未分配空间新建分区；格式化（NTFS/exFAT）；分配/修改盘符；删除分区；扩大到相邻未分配空间；Windows 原生收缩。
- 不支持：搬移数据的分区调整、MBR/GPT 转换、动态磁盘、系统/引导分区修改。
- 预检：管理员权限、BitLocker 状态、磁盘健康（SMART）、目标卷占用、页面文件/休眠文件、待重启、外接盘识别、备份提醒。
- 交互：dry-run 摘要 + 输入确认词 + 变更中心记录；不允许无人值守。
- P2 再考虑无损移动/克隆，单独设计、单独测试。

### 7.6 本地 AI 基础设施

- 推理：ONNX Runtime，CPU ExecutionProvider 默认；DirectML 可选（GPU）。
- 模型清单：id、版本、大小、SHA-256、许可证、下载地址、最低内存。
- 模型按需下载到 `%ProgramData%\BAWindowsTools\models\`（完整版）或 MSIX `ApplicationData`（Store 版）；安装包不内置大模型。
- 模型下载验哈希；支持离线导入。
- P2 自然语言：Qwen3 小参数 / Phi-4-mini，ONNX Runtime GenAI 或 llama.cpp；0.5–3GB，可选下载；工具调用必须二次确认，不允许直接执行危险操作。

### 7.7 更新与签名

- 应用更新：Velopack，MVP 以未签名便携版为主；更新前备份设置/规则状态。
- 分发：先 GitHub Releases，下载源抽象为可替换接口；后续可切国内 CDN/对象存储。
- 规则/模型清单独立更新，Ed25519 签名，原子替换，可回滚。
- 发布流水线：构建 → 单测 → 生成 SHA-256 校验和/更新清单 → GitHub Release；签名与 SmartScreen 白名单作为 M6 之后的工作。
- 未签名分发需在下载页明确说明，并提供校验和与构建来源；签名后置计划见 §12。

### 7.8 Microsoft Store 合规设计（目标）

> 政策基线：Microsoft Store Policies 7.20（2026-09-15 发布，2026-10-22 生效）。条款编号会随版本调整，提交前以现行页面为准。

**7.8.1 包与签名**

- 格式：MSIX / msixbundle / msixupload；单包或 bundle ≤ 25GB；Release 构建；四段版本号（Windows 包 Revision 必须为 0）；包名、发布者、显示名与 Partner Center 完全一致；`resources.pri` 位于包根目录并包含所有声明语言；图标为真实 PNG；包内不得含 `.pfx`/`.snk` 私钥；文件名使用 ANSI 字符。
- MSIX 走 Store 不需要自备 CA 证书：认证通过后由 Microsoft 重新签名；侧载/完整版才需要自签名。
- 若评估 MSI/EXE 通道（政策 10.2.9），安装器必须由受信任根 CA 的 Authenticode 签名，且 Store 不会重签。

**7.8.2 提权约束（最大风险）**

- MSIX 按用户安装，full-trust 以 mediumIL 运行；WACK 的 UAC 测试要求应用不得请求管理员提权或 UIAccess。
- 官方打包指南明确：应用任何部分如果需要提权，Store 不会接受。→ **Store 版不包含提权 Helper**；所有 Store 功能必须在普通用户权限下可用。
- `allowElevation` 是受限能力，仅面向 Microsoft 合作伙伴/企业维持既有自动提权场景，审核严格，不作为默认方案。
- 若未来必须让 Store 版具备运行时提权：评估 MSI/EXE 通道（10.2.9）或放弃 Store 渠道；不为了上架弱化完整版。

**7.8.3 能力声明**

- 全信任桌面应用声明 `runFullTrust`（rescap 受限能力），并在 Partner Center → Submission options → Restricted capabilities 逐项说明用途；声明必须与实际功能一致（政策 10.6）。
- 只声明必要能力；不使用 `allowElevation`、`uiAccess`、`modifiableApp` 等受限能力，除非有明确批准路径。
- 不安装驱动/NT 服务；P1 的用户态计划任务也需在商店描述中披露。

**7.8.4 动态代码与插件（政策 10.2.2）**

- 不得通过动态代码从根本上改变/扩展已描述功能，或引入违规功能；不得隐藏下载并执行远程代码。
- Store 版：第一方模块编译进包并随包签名；不加载第三方二进制插件；不把生成代码写入磁盘执行。
- 规则/条目/模型是签名数据包；只要不驱动任意代码执行，通常不构成动态代码；商店描述必须覆盖规则包的作用。
- 第三方插件只在完整版/侧载渠道提供。

**7.8.5 用户同意与系统修改（政策 10.2.8）**

- 修改用户 Windows 设置/偏好/设置 UI 前必须获得用户同意，且只能使用受支持的方法/API；不得使用未文档化/不受支持的 API，不得借无障碍 API 静默改设置。
- Store 版去广告/优化条目必须逐项用户确认、可撤销，优先使用文档化的注册表策略/设置；依赖未文档化技巧的条目可能不适合 Store 版。
- 用户取消 UAC 或拒绝时，不得静默改用另一种修改。

**7.8.6 隐私（政策 10.5）**

- Desktop Bridge/Win32 应用**始终**需要隐私政策 URL，即使不收集个人信息；说明访问/收集/传输哪些数据、用途、存储与保护、第三方披露、用户控制、如何访问。
- 默认无遥测；诊断/崩溃上报可选、明示；共享个人信息需 opt-in 并可撤回；传输加密。
- 本地 AI 不上传照片/文件；未来云 AI 必须单独 opt-in 并在隐私政策中披露。
- 生成式 AI（P2 自然语言助手）需在 Product declarations 中声明，并遵守内容政策 11.16。

**7.8.7 无障碍、素材与认证**

- 无障碍不是独立强制条款；勾选 "Accessible" 声明前必须完成 accessible name/role/value、完整键盘操作、对比度 ≥4.5:1、Narrator/Magnifier/高对比度/DPI 验证。未测试不要勾选。
- 素材：名称、描述、截图、图标、年龄分级、支持联系方式、隐私政策 URL；中英文文案。
- 认证材料：Submission options 说明 `runFullTrust` 及提权设计；Notes for certification 写清测试账号、提权 Helper 的触发/取消/降级、危险操作保护。
- 认证流程：预处理 → 安全扫描 → WACK → 内容合规 → 发布；通常最长 3 个工作日，预留整改时间。

**7.8.8 对 Store 版的结论**

- Store 版 = 非管理员功能子集：用户缓存清理、HKCU 去广告、照片去重/选优、目录遍历式空间分析。
- 不包含：分区、服务、机器级注册表、计划任务、MFT 直读、提权 Helper、第三方二进制插件、Velopack 自更新。
- 完整版/便携版 = 全功能，主渠道。
- 若 Store 政策导致核心卖点无法保留，优先保完整版，不扭曲产品。

**参考**

- Microsoft Store Policies 7.20: https://learn.microsoft.com/windows/apps/publish/store-policies
- App package requirements: https://learn.microsoft.com/windows/apps/publish/publish-your-app/msix/app-package-requirements
- Store readiness checklist: https://learn.microsoft.com/windows/apps/publish/store-readiness-checklist
- App capability declarations: https://learn.microsoft.com/windows/apps/package-and-deploy/app-capability-declarations
- Prepare to package a desktop application: https://learn.microsoft.com/windows/msix/desktop/desktop-to-uwp-prepare
- WACK Desktop Bridge tests: https://learn.microsoft.com/windows/uwp/debug-test-perf/windows-desktop-bridge-app-tests
- Manage submission options: https://learn.microsoft.com/windows/apps/publish/publish-your-app/manage-submission-options
- Accessibility in the Store: https://learn.microsoft.com/windows/apps/design/accessibility/accessibility-in-the-store

## 8. 非功能指标

| 指标 | 目标 |
|---|---|
| 基础安装包 | 目标 < 40MB，验收允许 ≤ 60MB；AI 运行时/编解码/模型可选下载 |
| 空闲内存 | < 120MB（UI 进程） |
| 冷启动 | < 1s（热缓存），< 2s（冷缓存） |
| 全盘清理扫描 | 1M 文件 < 3 分钟（元数据扫描） |
| 空间可视化 | 1M 文件 < 15s |
| 文件去重 | 10k 个候选文件 < 60s（内容哈希，不含相似图片评分） |
| 后台常驻 | 默认无；MVP 不做定时清理；P1 计划任务默认关闭且只生成建议 |
| 支持架构 | Windows 11 22H2+（22621）x64 优先；ARM64 P1 |
| 语言 | 简体中文优先；英文 P1 |

## 9. 安全、隐私与合规

- **最小权限**：UI asInvoker；Helper 仅白名单命令；命名管道 ACL 限制。
- **路径安全**：规则 roots 白名单；拒绝 `..`、重解析点穿越；删除前规范化路径。
- **数据安全**：默认隔离区；永久删除二次确认；变更中心可撤销；系统修改前尝试还原点。
- **隐私**：默认无遥测、无云上传；日志本地保存；诊断包导出前脱敏。
- **AI 隐私**：照片/文件默认本地处理；云端 AI 必须显式开启并说明上传内容。
- **合规**：不碰激活/破解/反作弊；不关闭安全组件；不内置来源不明的驱动/工具。
- **供应链**：依赖锁定版本、校验哈希；模型/规则签名；构建可复现（尽量）。

## 10. 风险与缓解

| 风险 | 影响 | 缓解 |
|---|---|---|
| 清理误删 | 用户数据丢失 | 隔离区、规则 roots 白名单、受保护目录、默认不自动删、测试 fixture |
| 分区操作损坏数据 | 最高 | MVP 不做；P1 仅安全子集 + 预检 + 确认词 + 日志 |
| 杀软误报 / SmartScreen | 无法分发 | 早期小范围内测；提供 SHA-256/构建来源；M6 后购买签名证书、提交白名单、避免静默修改/加壳 |
| 隔离区不释放空间 | 用户以为没清干净 | 优先非系统卷；区分「已隔离」与「已释放」；提供立即彻底删除选项 |
| Windows 更新重置去广告 | 体验差 | verify + 复检 + 提示重放 |
| 规则误报 | 删错文件 | 规则灰度、用户反馈、可回滚规则版本 |
| NativeAOT + COM 兼容性 | 构建/运行问题 | M1 先做 VDS/COM 的 AOT 验证；必要时对相关模块关闭 AOT |
| AI 模型许可证 | 法律风险 | 模型清单做许可证审计，只内置许可明确的模型 |
| 范围蔓延 | 延期 | MVP 边界写死，模块开关，P1/P2 后置 |
| 单人维护压力 | 质量下降 | 模块化、自动化测试、规则/程序分离 |
| Store 认证被拒 / 提权限制 | Store 版无法上架或功能受限 | Store 版限定非管理员子集；完整版保留全功能；提交前按 Policies 7.20 预检；必要时放弃 Store 渠道 |

## 11. 验收标准（MVP）

### 11.1 清理

- 在测试 VM（Win11 22H2/23H2/24H2）上，规则能识别预置的垃圾样本；受保护目录零删除。
- 删除进入隔离区，恢复后文件哈希一致。
- 微信/QQ 聊天数据库、接收文件、Documents/Desktop/Downloads 零删除；大文件只读展示。
- 隔离区在系统卷时，报告不得声称已释放空间；只有用户选择立即永久删除或隔离区清理后才计为释放。
- 规则更新可验签、可回滚；非法签名被拒绝。
- 扫描 1M 文件 < 3 分钟；UI 可取消、可继续。

### 11.2 去广告

- 所有条目在干净 Win11 上 apply → verify 通过；restore → 系统恢复默认。
- 模拟 Windows 更新重置后，复检能发现并提示。
- 不修改 Defender/激活相关键；有自动化检查。

### 11.3 空间可视化

- 1M 文件卷扫描 < 15s；结果与资源管理器抽样一致。
- Treemap 下钻流畅；删除走回收站；无管理员权限时给出明确降级提示。

### 11.4 文件管理

- 精确重复：不同文件名/扩展名、Office/PDF/音频/视频/压缩包等测试集 100% 召回、0 误报。
- 相似图片：标注集 precision ≥ 90%（阈值可调）；最佳选择 Top-1 与人工选择一致率 ≥ 70%。
- 合并：一键全部/按组单独合并均保留推荐项，其余进隔离区；撤销后文件哈希一致。
- 默认不自动删除；批量操作需确认。

### 11.5 底座

- 每个特权修改都有 undo 记录，撤销后系统状态一致。
- Helper 拒绝非白名单命令/非法路径；IPC 有集成测试。
- 基础安装包 ≤ 60MB（目标 < 40MB）；内存/启动达标；无后台常驻（任务管理器验证）。
- 未签名版本提供 SHA-256 校验和；无静默删除、无定时清理。
- 无网络请求（除用户主动更新/下载模型）；抓包验证。

### 11.6 组件化

- 第一方功能全部通过 SDK 契约加载；禁用任一模块不影响宿主。
- 架构测试通过：模块零互相引用、零越界 P/Invoke、零跨层依赖。
- 模块清单校验：版本、权限、storeSafe 缺失或非法时拒绝加载。
- `dotnet new bawt-module` 模板能生成一个可运行的最小模块，并通过兼容性测试。

### 11.7 Store 就绪

- 能生成 Store 功能清单（只包含 storeSafe 且无管理员依赖的模块）；Store 构建不含提权 Helper 和第三方二进制加载路径。
- Store 版在普通用户权限下核心流程可用；取消 UAC/无管理员时不崩溃、不静默降级。
- MSIX 包通过 Windows App Certification Kit，包括 UAC 测试（不请求管理员提权/UIAccess）。
- `runFullTrust` 能力说明、隐私政策 URL、商店素材、年龄分级齐全；Accessible 声明仅在完成无障碍测试后勾选（详见 §6.10、§7.8）。

## 12. 里程碑

| 里程碑 | 内容 | 出口条件 |
|---|---|---|
| M1 骨架 | Avalonia 壳、SDK/模块宿主、模块清单与权限、Helper IPC、变更中心、设置、CI/架构测试 | Mac 可跑 UI；Windows 可构建；IPC 与模块隔离测试通过 |
| M2 清理 | 规则引擎、核心规则、隔离区、清理 UI | 验收 §11.1 通过 |
| M3 去广告 | 条目库、应用/恢复/复检、预装卸载 | 验收 §11.2 通过 |
| M4 文件管理 | 跨格式精确重复、相似图片最佳选择、合并/撤销 | 验收 §11.4 通过 |
| M5 空间 | MFT 解析、Treemap、下钻 | 验收 §11.3 通过 |
| M6 发布 | 打包、校验和、自动更新、安装引导、文档 | 可对外 beta；未签名便携版 + SHA-256；签名/SmartScreen 后置 |
| M7 签名 | OV/EV 证书、SmartScreen 白名单、签名安装包 | 签名分发无警告 |
| M8 Store 版 | MSIX 打包、Store 功能子集、隐私/无障碍/认证 | 通过 Store 认证并上架 |

P1 从 M6 之后开始，按「C 盘搬家 → 分区安全子集 → 启动项/服务 → 系统修复 → AI 进阶」排序。代码签名、SmartScreen 信任和 Store 上架作为 M7–M8（后置），不影响 M6 内测发布；M1 起所有模块必须声明 storeSafe、权限和渠道。

## 13. 开发、测试与发布流程

### 13.1 分支与评审

- `main` 保持可发布；`develop` 集成；`feature/*` 短分支；PR 合并，禁止直接推 `main`。
- 每个 PR 必须有独立评审（人工或 `code-reviewer` 代理）；系统修改/提权代码必须二次评审 + 测试。
- 不允许自我批准；AI 生成的代码按「未验证代码」对待，必须走测试和评审。
- Conventional Commits + 自动 changelog；PR 模板要求写清风险、测试、回滚。

### 13.2 PR 质量门禁

| 门禁 | 工具/做法 |
|---|---|
| 构建 | `dotnet build`，warnings-as-errors，nullable 开启 |
| 格式 | `dotnet format --verify-no-changes` |
| 架构 | 架构测试（分层/模块引用/禁止 P/Invoke 越界） |
| 单元测试 | xUnit；Core 覆盖率 ≥ 80%，Platform ≥ 60%（例外需说明） |
| UI 测试 | Avalonia.Headless 冒烟 + 关键流程 |
| 安全 | CodeQL/SAST、依赖漏洞扫描、secret scanning、SBOM |
| 本地化 | 资源键完整性、硬编码字符串检查 |
| 性能 | BenchmarkDotNet 基线，关键路径回退 >10% 失败 |

### 13.3 集成与验收矩阵

- Windows 11 22H2 / 23H2 / 24H2 x64，干净 VM 快照；中文 + en-US；100%/150% DPI。
- GitHub Actions `windows-latest` 跑构建、单测、无破坏性集成；需要快照/重启/分区/服务操作的测试跑在本地 Hyper-V 或 Azure Windows VM 上，由手动或夜间流水线触发。
- 管理员/非管理员两种运行方式；NTFS + 非 NTFS；BitLocker 开/关。
- 破坏性测试（清理、去广告、分区）只在一次性 VM/虚拟磁盘上执行，绝不在开发机或真实数据盘上跑。
- 照片流水线用标注集回归；MFT 用构造的 NTFS 镜像；规则用 fixture 目录树。
- 每个版本在干净 VM 上做一次安装 → 使用 → 升级 → 卸载全流程。

### 13.4 破坏性操作的额外流程

- 先写「预检 + dry-run + 回滚」三件套，再写执行。
- 每个危险命令必须有集成测试证明：非法路径被拒、非白名单命令被拒、失败可回滚。
- 上线前在 VM 快照上跑「故意失败」场景（断电/磁盘满/文件占用/权限不足）。
- 规则/条目变更走审核：schema 校验 → fixture → 签名 → 灰度。

### 13.5 发布门禁

- 所有自动化测试通过；验收标准（§11）逐条勾选。
- 性能预算达标；安全评审通过；SBOM/校验和生成。
- 干净 VM 人工探索测试 + 回滚演练。
- 先内测 → beta → stable；规则包独立灰度，可回滚。
- Store 版额外过 Windows App Certification Kit、隐私政策、无障碍、商店政策检查（见 §6.10、§7.8）。

### 13.6 Definition of Done

- 代码 + 测试 + 文档 + 变更记录齐全；无 TODO/占位/跳过测试。
- 危险代码有测试和评审；性能在预算内；本地化资源完整。
- 用户可见行为有验收步骤；发布说明写清风险与回滚方式。

### 13.7 AI 辅助开发的边界

- AI 可以生成代码/测试/文档，但不能替代验证；生成物按普通代码评审。
- 提权、分区、删除、签名相关代码必须人工复核 + 集成测试。
- 不把密钥、证书、用户数据放进提示词；AI 产出的模型/代码依赖要查许可证。

## 14. 决定与待定

### 14.1 已决定（v0.3）

- **分发模式**：开源免费（MIT）；MVP 发未签名便携版，代码签名/SmartScreen 后置。
- **最低系统**：Windows 11 22H2（build 22621）及以上，x64；不兼容 Windows 10。
- **ARM64**：P1 再评估，MVP 只做 x64。
- **清理边界**：微信/QQ 只清缓存；聊天数据库、接收文件、Documents/Desktop/Downloads 只读展示，不删除。
- **包体**：<40MB 是目标，验收允许基础包 ≤60MB；AI 运行时/编解码/模型可选下载。
- **分发托管**：先 GitHub Releases，下载源抽象为可替换接口；后续可切国内 CDN。
- **分区**：确认放 P1；MVP 不做；若必须进 MVP，需单独立项做风险评审。
- **AI 模型许可**：只允许商用 + 再分发许可明确的权重；研究-only 不内置。
- **规则运营**：MVP 规则随版本发布、由发布流水线签名；密钥由维护者持有；热更新通道预留但 MVP 不收社区规则。
- **定时清理**：MVP 不做；P1 可选，只生成建议/预览，不自动删。
- **遥测/云 AI**：默认关闭；云 AI 为 P2 可选，需显式同意。
- **隔离区**：优先非系统卷；只有 C 盘时用户选「7 天后释放」或「立即永久删除」；报告区分「已隔离/已释放」。
- **Store**：作为 M8 目标；Store 版必须在普通用户权限下完整可用，只含 storeSafe 模块，不包含提权 Helper，不加载第三方二进制代码；分区/服务/机器级修改/MFT 直读不提供；完整版为主渠道。

### 14.2 仍需拍板

- **品牌**：产品名、图标、官网/发布页、是否需要中文名「博爱」。
- **商业化**：是否长期开源免费，还是未来做付费版（影响授权/更新/支付设计）。
- **规则更新运营**：GitHub 之外的国内镜像/CDN 何时上、由谁维护。

## 15. 留给构建者

以下内容不需要产品负责人拍板，构建者可按工程判断决定：

- 具体 UI 布局、视觉细节、图标风格（遵循 Fluent/Win11 语言）。
- IPC 消息格式、超时/重试、日志格式。
- 初始规则库的具体清单和测试 fixture。
- AI 模型的基准测试与最终选型（在许可证允许范围内）。
- 安装包格式细节（Velopack 配置）、CI 流水线。
- 测试矩阵的具体 VM 组合。
- 代码结构、命名、依赖注入方式。

## 附录 A：术语

- **VDS**：Virtual Disk Service，Windows 磁盘/卷管理的 COM 接口。
- **MFT**：NTFS Master File Table，记录卷上所有文件/目录的元数据。
- **pHash**：感知哈希，用于判断图片视觉相似度。
- **ETW**：Event Tracing for Windows，系统事件追踪。
- **ONNX**：开放神经网络交换格式；ONNX Runtime 是其推理引擎。
- **NativeAOT**：.NET 提前编译为原生代码，无需运行时、启动快、体积可控。
- **UAC**：用户账户控制，提权时弹窗。
- **隔离区**：删除文件的暂存区，可恢复。

## 附录 B：清理规则示例

```json
{
  "schemaVersion": 1,
  "rulesetVersion": "2026.12.1",
  "rules": [
    {
      "id": "system.temp.user",
      "name": "用户临时文件",
      "category": "system",
      "risk": "safe",
      "roots": ["%TEMP%"],
      "include": ["**/*"],
      "exclude": [],
      "fileAgeDays": 1,
      "requiresElevation": false,
      "storeSafe": true,
      "deleteMode": "quarantine",
      "minWindowsBuild": 22621,
      "description": "当前用户临时目录中超过 1 天的文件"
    },
    {
      "id": "system.wu.download",
      "name": "Windows 更新下载缓存",
      "category": "system",
      "risk": "caution",
      "roots": ["%SystemRoot%\\SoftwareDistribution\\Download"],
      "include": ["**/*"],
      "fileAgeDays": 7,
      "requiresElevation": true,
      "storeSafe": false,
      "deleteMode": "quarantine",
      "description": "更新完成后可清理；正在更新时跳过"
    }
  ]
}
```

## 附录 C：去广告条目示例

```json
{
  "schemaVersion": 1,
  "items": [
    {
      "id": "ads.lockscreen.spotlight",
      "name": "锁屏 Spotlight 推广",
      "category": "ads",
      "risk": "safe",
      "storeSafe": true,
      "apply": [
        { "type": "registry", "hive": "HKCU", "path": "Software\\Microsoft\\Windows\\CurrentVersion\\ContentDeliveryManager", "name": "RotatingLockScreenOverlayEnabled", "kind": "dword", "value": 0 }
      ],
      "restore": [
        { "type": "registry", "hive": "HKCU", "path": "Software\\Microsoft\\Windows\\CurrentVersion\\ContentDeliveryManager", "name": "RotatingLockScreenOverlayEnabled", "kind": "dword", "value": 1 }
      ],
      "verify": [
        { "type": "registryEquals", "hive": "HKCU", "path": "Software\\Microsoft\\Windows\\CurrentVersion\\ContentDeliveryManager", "name": "RotatingLockScreenOverlayEnabled", "value": 0 }
      ],
      "minWindowsBuild": 22621,
      "requiresElevation": false,
      "notes": "Windows 更新可能重置"
    }
  ]
}
```
