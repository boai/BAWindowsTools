# 隔离区管理：查看、恢复与永久删除

- 日期：2026-12-23
- 状态：待批准
- 范围：`BAWindowsTools.Sdk`（扩展 `IQuarantineService`）、`BAWindowsTools.Core`（实现与保留期设置）、`BAWindowsTools.App`（宿主级「隔离区」页、侧栏入口、启动清理）、文档与测试
- 依据：`docs/superpowers/specs/2026-12-07-bawindowstools-design.md` §7.1.4、§14.1「隔离区」

## 意图

清理与文件合并会把文件移入隔离区，但应用里一直没有出口：用户看不到隔离了什么，也无法恢复或永久删除（去广告的「恢复」操作的是注册表，不经过隔离区）。本次给隔离区补上完整的管理闭环：查看已隔离文件 → 恢复原位置（冲突时可「恢复并重命名」）→ 永久删除或按保留期清理，让「每个修改可撤销」真正落地。

## 现状

- `IQuarantineService`（SDK）：`QuarantineAsync`、`RestoreAsync(Guid)`、`ListAsync`、`PurgeAsync(olderThanUtc)`。
- `FileQuarantineService`（Core）：项目存放在 `<数据目录>/quarantine/<id:N>/`，含原文件与 `manifest.json`（`QuarantineItem`：Id、OriginalPath、QuarantinedPath、ModuleId、SizeBytes、QuarantinedAtUtc）。恢复时目标存在直接抛 `IOException`；没有删除单个项目的方法。
- 清理服务（`com.bawindowstools.cleaner`）与文件合并（`com.bawindowstools.files`）调用隔离区并写变更记录，但界面没有恢复入口。
- 导航由 `MainWindowViewModel` 驱动：侧栏模块列表 + 底部「关于与更新」。后者是宿主级页面，不在模块列表中。
- 应用没有弹窗确认基础设施；文件管理用虚拟化 `ListBox` 应对大量条目。
- 设置通过 `ModuleSettingsFactory.Create(id)` 生成 `settings/<id>.json`（`JsonModuleSettings`，键值 JSON）。

## 目标

1. 应用内「隔离区」页：列出全部已隔离项目（文件名、原路径、大小、隔离时间、来源模块），显示项目数与总占用，并提供刷新。
2. 恢复：恢复到原路径；目标已被占用时提示并可「恢复并重命名」。
3. 永久删除：单个删除、清理过期项、清空全部；三者都必须二次确认。
4. 保留期：默认 30 天，用户可选 7 / 14 / 30 / 60 / 90 天；应用启动时在后台清理过期项目，页面上也可手动触发。
5. 界面明确区分「已隔离（尚未释放空间）」与永久删除，避免虚报已释放空间。

## 非目标

- 不做 10GB 上限按时间淘汰、隔离区位置选择/迁移（非系统卷优先）、元数据哈希与恢复时哈希校验（§7.1.4 其余项留待后续）。
- 不做模块筛选、搜索、排序切换、导出、打开文件所在位置。
- 不在清理页/文件页内嵌隔离区入口，也不改动它们的清理与合并流程。
- 不新增模块工程、不改模块宿主与页面工厂；隔离区是宿主级页面（与「关于与更新」同类），完整版与 Store 版都可使用。
- 不处理损坏的 manifest（保持现状：读取失败交由页面提示）。

## 反目标

- 任何永久删除绕过二次确认。
- 恢复时覆盖用户现有文件（冲突必须走重命名，绝不覆盖）。
- 删除路径越出隔离区根目录：所有删除（`DeleteAsync`、`PurgeAsync`、恢复后的项目目录清理）都按「隔离区根目录 + 项目目录」推导目录，不使用 manifest 里的 `QuarantinedPath` 决定删除目标。

## 约束

- 架构约束：SDK 不引用 Core/UI；Core 不引用 Avalonia；模块不引用 Core。本次不新增工程。
- 视觉与控件沿用现有 Fluent · 360 绿设计令牌与 `Controls.axaml` 的 `card / list-card / list-row / chip / btn` 等 class；图标沿用 24×24、stroke 1.6 线性风格。
- 构建 0 警告 0 错误；xUnit 覆盖新增 Core 与 ViewModel 行为；中文文案。
- 版本号不升级；改动记录写入 `CHANGELOG.md` 的 `[未发布]`。

## 方案选择

| 方案 | 做法 | 取舍 |
|---|---|---|
| **A. 宿主页 + 扩展服务（已选）** | 新增 `QuarantinePageViewModel` / `QuarantineView`，侧栏加入口；扩展 `IQuarantineService`；保留期用宿主设置；启动后台清理 | 隔离区本就是 SDK 宿主能力，由宿主管理最自然；两渠道自动可用；范围可控 |
| B. 独立模块 | 新建 `Modules.Quarantine` 工程实现 `IModule` | 需额外工程、清单、权限、架构测试与宿主服务注入，收益只是导航自动生成 |
| C. 嵌入各模块页 | 清理页、文件页各自展示本模块隔离项 | 两套入口、看不到全局、保留期与清理策略没有落点 |

选定 A。理由：隔离区跨模块共享，属于基础底座而非某个模块的业务；宿主页与「关于与更新」现有模式一致，改动面最小。

## 详细设计

### 1. SDK 契约

新增 `src/BAWindowsTools.Sdk/QuarantineRestoreMode.cs`：

```csharp
public enum QuarantineRestoreMode
{
    FailIfExists = 0,
    Rename = 1
}
```

`IQuarantineService` 增加（保留现有成员与旧重载）：

```csharp
// 现有：冲突时抛 IOException（行为不变）
ValueTask RestoreAsync(Guid id, CancellationToken cancellationToken = default);

// 新增：返回实际恢复到的路径；Rename 模式下目标被占用时自动改名
ValueTask<string> RestoreAsync(
    Guid id,
    QuarantineRestoreMode mode,
    CancellationToken cancellationToken = default);

// 新增：永久删除单个项目；项目目录不存在时返回 false
ValueTask<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default);
```

新增 `src/BAWindowsTools.Sdk/QuarantineRestoreConflictException.cs`：

```csharp
// FailIfExists 模式下原路径被占用（文件或目录）时抛出
public sealed class QuarantineRestoreConflictException : IOException
{
    public QuarantineRestoreConflictException(string originalPath)
        : base($"Restore target already exists: {originalPath}") { }
}
```

- `PurgeAsync(olderThanUtc)` 语义不变：删除 `QuarantinedAtUtc < olderThanUtc` 的项目并返回删除数量。「清空全部」直接传 `DateTimeOffset.MaxValue`（所有项目都早于该值），不新增方法。
- 旧 `RestoreAsync(id, ct)` 委托给 `RestoreAsync(id, FailIfExists, ct)` 并丢弃返回值，现有清理/合并的撤销处理器无需改动（它们不区分异常类型）。
- 调用方用 `QuarantineRestoreConflictException` 区分「目标被占用」与其他 IO 失败（文件丢失、共享冲突、磁盘满等）。

**我的决定（与 builder 核对后确定）**：原实现 `PurgeAsync` 与 `RestoreAsync` 的项目目录清理使用 manifest 里的 `QuarantinedPath`，与上述反目标矛盾；本次一并改为按根目录 + 项目目录推导：`PurgeAsync` 删除枚举到的项目目录本身，`RestoreAsync` 删除 `Path.Combine(QuarantineRoot, id.ToString("N"))`。manifest 的 `QuarantinedPath` 只用于定位被隔离文件本身。

### 2. FileQuarantineService 行为

- **Restore(mode)**：
  - `FailIfExists`：目标（文件或目录）存在时抛 `QuarantineRestoreConflictException`（原测试改为断言该类型，并保留其是 `IOException` 子类的检查），原文件与现有目标均不修改。
  - `Rename`：原路径空闲则恢复到原路径；被占用时按 `name (1).ext`、`name (2).ext`… 递增，取第一个文件与目录都不存在的候选路径。扩展名处理用 `Path.GetFileNameWithoutExtension` / `Path.GetExtension`（`archive.tar.gz` → `archive.tar (1).gz`；无扩展名 `README` → `README (1)`）。
  - 两种模式成功后都删除项目目录（文件 + manifest），返回实际恢复路径。冲突判断同时检查 `File.Exists` 与 `Directory.Exists`。
- **DeleteAsync(id)**：项目目录固定由 `QuarantineRoot` + `id.ToString("N")` 推导（不使用 manifest 中的 `QuarantinedPath`），目录不存在返回 `false`；存在则递归删除并返回 `true`。
- **PurgeAsync**：过滤条件不变；删除的是枚举得到的项目目录本身，不再取 manifest 的 `QuarantinedPath` 的父目录。

### 3. 保留期设置

新增 `src/BAWindowsTools.Core/Quarantine/QuarantinePreferences.cs`，包装 `IModuleSettings`：

- 常量：`DefaultRetentionDays = 30`、`MinRetentionDays = 1`、`MaxRetentionDays = 365`；`RetentionDayOptions = [7, 14, 30, 60, 90]`（只读列表，页面下拉选项来源）。
- 设置键：`"retentionDays"`；设置文件由 `settingsFactory.Create("app.quarantine")` 生成（`settings/app.quarantine.json`）。
- `ValueTask<int> GetRetentionDaysAsync(CancellationToken)`：未设置或值不在 `1..365` 时返回默认 30。
- `ValueTask SetRetentionDaysAsync(int days, CancellationToken)`：超出 `1..365` 抛 `ArgumentOutOfRangeException`。

### 4. 启动自动清理

`App.axaml.cs` 组装完成后启动一个后台任务（不阻塞窗口显示）：读取保留天数 → `quarantine.PurgeAsync(DateTimeOffset.UtcNow.AddDays(-days))` → 用 `loggerFactory.Create("app.quarantine")` 记录清理数量或异常。任务内部捕获全部异常，绝不导致启动失败。两个渠道都执行。

### 5. 导航与主窗口

- `MainWindowViewModel` 构造函数增加 `QuarantinePageViewModel quarantinePage` 参数，保存字段并新增：
  - `OpenQuarantinePageCommand`：`SelectedModule = null; CurrentPage = _quarantinePage; _ = _quarantinePage.LoadAsync();`
  - `IsQuarantineOpen => ReferenceEquals(CurrentPage, _quarantinePage)`；在 `OnCurrentPageChanged` 中通知该属性变化（切到模块页或关于页时自动为 false）。
- `MainWindow.axaml`：在底部 StackPanel（平台文字上方、软件更新卡片上方或同区）加一个导航按钮，结构同模块导航项：图标 `AppIcon.Archive` + 名称「隔离区」+ 副标题「查看与恢复已隔离文件」。`Classes="nav-entry"`，`Classes.active="{Binding IsQuarantineOpen}"`，`Command="{Binding OpenQuarantinePageCommand}"`。
- `Controls.axaml` 新增 `Button.nav-entry`：透明底、圆角 6、内边距 `10,9`、左侧 3px 透明描边、hover `SidebarHoverBrush`；`Button.nav-entry.active`：`SidebarSelectedBrush` 底、`AccentBrush` 左描边、`inset 0 1 0 0 #59FFFFFF` 高光（与 `.nav` 选中态一致）；`Path.nav-entry-icon` 默认 `SidebarMutedBrush`，active 时 `AccentBrush`。
- `App.axaml`：注册 `QuarantinePageViewModel → QuarantineView` 数据模板。
- `App.axaml.cs`：创建 `QuarantinePreferences`（`settingsFactory.Create("app.quarantine")`）与 `QuarantinePageViewModel(quarantine, preferences)`，传入 `MainWindowViewModel`。

### 6. 隔离区页面

**ViewModel**：`QuarantinePageViewModel(IQuarantineService quarantine, QuarantinePreferences preferences)`，`data` 为 `ObservableCollection<QuarantineItemViewModel> Items`。

`QuarantineItemViewModel`（包装 `QuarantineItem`）：`Id`、`FileName`（`Path.GetFileName(OriginalPath)`）、`OriginalPath`、`SizeText`（`ByteFormatter.Format`）、`QuarantinedAtLocalText`（`QuarantinedAtUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm")`）、`SourceModuleText`（`com.bawindowstools.cleaner` →「清理」，`com.bawindowstools.files` →「文件管理」，其他显示原始 ModuleId）、`HasRestoreConflict`（可观察）。

页面状态与命令：

| 成员 | 行为 |
|---|---|
| `LoadAsync()` / `RefreshCommand` | 加载保留期（首次）与 `ListAsync()`，重建 `Items`（保持服务返回的倒序）；更新 `HasItems`、`SummaryText`（`{n:N0} 个项目 · {size}`）、`StatusText`（空：「隔离区为空。」；否则「共 {n} 个项目，可恢复原位置或永久删除。」）；清除待确认与冲突提示；异常 → `StatusText = $"读取隔离区失败：{ex.Message}"` |
| `RestoreCommand(item)` | 调 `RestoreAsync(id)`；成功移除该行并 `StatusText = $"已恢复：{item.OriginalPath}"`；`QuarantineRestoreConflictException` → 该行 `HasRestoreConflict = true`（同时清除其他行的冲突标记），状态「目标位置已有同名文件，可选择「恢复并重命名」。」；其他异常 → `StatusText = $"恢复失败：{ex.Message}"` |
| `RestoreWithRenameCommand(item)` | 调 `RestoreAsync(id, Rename)` 取返回路径；成功移除该行，`StatusText = $"目标位置已存在，已恢复为：{path}"`；失败保留该行并提示 |
| `DismissRestoreConflictCommand(item)` | 清除该行冲突提示 |
| `RequestDeleteCommand(item)` | 设置待确认操作（单个删除），`ConfirmationText = $"将永久删除「{item.FileName}」，此操作不可恢复。"` |
| `RequestPurgeExpiredCommand` | 仅当存在过期项可执行；`ConfirmationText = $"将永久删除 {n} 个过期项目（{size}），此操作不可恢复。"` |
| `RequestClearAllCommand` | 仅当有项目可执行；`ConfirmationText = $"将永久删除全部 {n} 个项目（{size}），此操作不可恢复。"` |
| `ConfirmCommand` | 执行待确认操作：单个 → `DeleteAsync(id)`（`true` 移除并「已永久删除：{filename}」，`false` 重新加载并「该项目已不存在，列表已刷新。」）；过期 → `PurgeAsync(UtcNow.AddDays(-保留天数))`；全部 → `PurgeAsync(DateTimeOffset.MaxValue)`；后两者完成后重新加载，`StatusText = $"已永久删除 {purged} 个过期项目。"` / `$"已永久删除 {purged} 个项目。"`；异常 → 提示错误并重新加载 |
| `CancelConfirmCommand` | 清除待确认状态 |
| `RetentionOptions` / `SelectedRetention` / `RetentionHintText` | 选项来自预设 7/14/30/60/90 天（标签 `"{days} 天"`）；若设置里存有预设外的合法值，加入选项并选中。用户切换时保存到 `QuarantinePreferences` 并更新提示「超过 {days} 天自动永久删除，应用启动时执行。」（保存失败只在状态栏提示，不改回选项） |

- 待确认操作同一时刻只有一个（单条删除、清理过期、清空全部共用一条确认栏），`HasPendingConfirmation` 控制确认栏可见性。
- `HasExpiredItems` 由当前 `Items` 中 `QuarantinedAtUtc < UtcNow.AddDays(-保留天数)` 计算；加载、确认执行后、保留期变化时重新计算并通知命令可执行状态。
- `IsBusy` 期间所有操作与刷新命令不可执行；操作完成后统一 `NotifyCommands()`。
- `ShowEmptyState => !IsBusy && !HasItems`。
- 所有服务异常都在 ViewModel 捕获并写入 `StatusText`，不向 UI 线程抛出。

**视图** `Views/QuarantineView.axaml`（**我的决定**：不用 CleanerView 的整页 `ScrollViewer` + `StackPanel`，改用与文件页相同的受限高度 `Grid` 布局，因为 `ListBox` 放在无限高度的 `ScrollViewer` 里会失去虚拟化，而清理一次可能产生上千条隔离项）：根元素为 `Grid RowDefinitions="Auto,Auto,Auto,*"`，`Margin="32,28,32,36"`，行间距 16；第 0 行页头，第 1 行工具条卡片，第 2 行确认栏（`IsVisible` 绑定），第 3 行（`*`）为列表或空状态卡片——列表自身滚动。

```text
QUARANTINE · 隔离区
隔离区
清理或合并移入的文件暂存在这里，可恢复到原位置。文件在永久删除或过期清理前仍占用磁盘空间。

┌ card ───────────────────────────────────────────────────────────────┐
│ [刷新] [清理过期项] [清空全部]        2 个项目 · 1.2 MB              │
│ 保留期限 [30 天 ▾] 自动永久删除       已隔离（未释放空间）            │
│ ● 共 2 个项目，可恢复原位置或永久删除。                               │
└─────────────────────────────────────────────────────────────────────┘
[确认栏：将永久删除全部 2 个项目（1.2 MB），此操作不可恢复。 [确认永久删除] [取消]]

┌ list-card（虚拟化 ListBox，行用 Border.list-row）─────────────────────┐
│ cache.dat                                [清理]  12.3 MB             │
│ C:\Users\me\AppData\Local\...\cache.dat  2026-12-23 15:46            │
│                                          [恢复] [永久删除]            │
├──────────────────────────────────────────────────────────────────────┤
│ IMG_0001.JPG                           [文件管理]  2.1 MB            │
│ D:\照片\IMG_0001.JPG                     2026-12-22 09:10             │
│ 目标位置已有同名文件                     [恢复并重命名] [放弃]          │
└──────────────────────────────────────────────────────────────────────┘
```

- 工具条：刷新（secondary，Refresh 图标）；清理过期项（secondary，Trash 图标，无过期项时禁用）；清空全部（danger，Trash 图标，无项目时禁用）。右侧显示 `SummaryText` 与标签「已隔离（未释放空间）」，与清理页的指标区样式一致。
- 保留期行放在工具条卡片内：`保留期限` 标签 + `ComboBox`（`RetentionOptions`）+ 说明文字。
- 确认栏：`Border` 卡片（danger-soft 底、危险色文字）+ 确认按钮 `danger.sm` + 取消按钮 `ghost.sm`。
- 空状态卡片：`AppIcon.Archive` 40px soft 底 + 标题「隔离区是空的」+ 说明「清理或文件合并移入的文件会出现在这里，可随时恢复。」。
- 列表：`ListBox Classes="groups"` + `VirtualizingStackPanel`（与文件页一致），`ScrollViewer.HorizontalScrollBarVisibility="Disabled"`，位于 `*` 行内自身滚动并填满剩余高度；空状态卡片占据同一 `*` 行居中显示。行内文件名 13 SemiBold 省略、原路径 `.path` 省略、来源 chip（`.chip.accent`）、大小右对齐等宽、时间 `.muted` 11px；右侧操作按钮 `.secondary.sm`（恢复）/ `.danger.sm`（永久删除）。行内按钮通过 `$parent[UserControl].DataContext.<Command>` 取命令，参数为当前行项。
- 加载/操作时 `IsBusy` 禁用按钮；无需模态遮罩（操作通常是毫秒级）。

### 7. 图标

`AppIcon` 新增 `Archive`：24×24 线性归档盒（盒盖矩形 + 盒身 + 中间短横把手线），stroke 1.6、圆头；在 `AppIcons.Geometries` 中添加，经现有 `AppIconConverter` 使用。

### 8. 文档与变更记录

- `README.md`：当前状态中「隔离区 Core 能力（…应用内管理 UI 尚未提供）」改为包含应用内隔离区页（查看、恢复、恢复并重命名、永久删除、保留期与启动清理）。
- `docs/install.md`：更新隔离区段落与「没有应用内隔离区管理界面」的说明：页面入口、恢复/删除、默认 30 天自动清理、`%LOCALAPPDATA%\BAWindowsTools\quarantine` 位置不变、系统卷不立即释放空间的提示保留。
- `CHANGELOG.md` 的 `[未发布]` → `新增`：隔离区管理页与保留期自动清理。

## 错误与边界情况

- 列表为空、隔离目录不存在：`ListAsync` 返回空，页面显示空状态，不报错。
- 恢复时原目录已被删除：创建原目录后再移动（沿用现有行为）。
- 单个项目在打开页面后已被其他途径改变（文件不存在/已被删）：操作失败写入状态栏并重新加载列表。
- 同名冲突目标是目录：同样视为冲突，`Rename` 模式跳过。
- 保留期保存失败：状态栏提示，页面保留用户选择但下次启动仍按旧值。
- 启动清理与页面操作并发：写操作均为独立项目目录，互不影响；页面刷新以最新列表为准。

## 测试计划

**Core.Tests / `FileQuarantineServiceTests`（补充）**
- `RestoreAsync(id, Rename)` 目标空闲时恢复到原路径并返回该路径。
- 目标存在时生成 `example (1).txt`、再次冲突生成 `example (2).txt`，原目标内容不变，隔离项被移除。
- 无扩展名 `README` → `README (1)`；多点文件名 `archive.tar.gz` → `archive.tar (1).gz`。
- 目标位置是目录时视为冲突并重命名。
- `RestoreAsync(id)` 冲突时抛 `QuarantineRestoreConflictException`，且它是 `IOException` 的子类。
- `DeleteAsync` 删除文件与项目目录并返回 `true`，列表不再包含；未知 id 返回 `false`。
- `PurgeAsync(DateTimeOffset.MaxValue)` 清空全部。
- 篡改 manifest 使 `QuarantinedPath` 指向隔离区根目录之外时，`PurgeAsync` 仍只删除隔离区根目录下的项目目录，不触碰根目录外文件。
- 新增 `QuarantinePreferencesTests`：默认 30 天、写入后读取、越界存储值回退 30、`Set` 越界抛 `ArgumentOutOfRangeException`（用临时目录中的 `JsonModuleSettings`）。

**UI.Tests**
- 新增 `QuarantinePageViewModelTests`（内存 Fake `IQuarantineService` + 内存 Fake `IModuleSettings`）：加载映射与汇总/空状态；恢复成功、冲突标记与「恢复并重命名」、放弃冲突；单条删除确认/取消/执行、`DeleteAsync` 返回 false 时刷新；清空全部确认/取消/执行；清理过期项的启用条件与截止时间；保留期默认值、选项、切换保存；服务异常写入状态栏。
- `MainWindowViewModelTests`（更新构造参数）：打开隔离区页清空 `SelectedModule`、`CurrentPage` 为该页且 `IsQuarantineOpen` 为真并触发加载；选中模块或打开关于页后 `IsQuarantineOpen` 为假。
- `AppIcon.Archive` 的几何不写单元测试（`Geometry.Parse` 依赖 Avalonia 渲染后端），由构建与启动冒烟验证。

## 验证

1. `source scripts/env.sh && dotnet build`：0 警告 0 错误。
2. `source scripts/env.sh && dotnet test`：全量通过；`dotnet build src/BAWindowsTools.App/BAWindowsTools.App.csproj -p:Channel=Store` 通过。
3. macOS 启动冒烟：向 `~/Library/Application Support/BAWindowsTools/quarantine/` 预置若干测试项目，启动应用，进入隔离区页，检查列表、汇总、空状态、无 XAML/绑定异常日志；验证启动自动清理（预置一条超过保留期的项目，启动后应被清除）。结束后清理测试数据。

## 留给构建者

- 具体 XAML 布局细节、列宽与间距，按现有 `.card / .list-row / .btn` 样式微调，确保 980×640 最小窗口下第 0–2 行不溢出、列表区域仍可用。
- `Confirm` / `Cancel` 等命令的具体实现方式（Toolkit `[RelayCommand]` 或手工构造），保持现有 ViewModel 风格。
- `Button.nav-entry` 的具体样式值与图标几何坐标，遵循现有 `.nav` 选中态与 24×24 线性图标风格。
