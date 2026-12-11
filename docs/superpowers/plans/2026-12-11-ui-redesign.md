# BAWindowsTools 界面重设计（Fluent · 360 绿）Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 把现有界面重做成 Windows 原生 Fluent 结构 + 360 风格绿色主题，替换全部文字符号图标，统一控件与排版，并保持现有功能与交互不变。

**Architecture:** 只改表现层：`Theme.axaml` 提供 Light/Dark 设计令牌，`Controls.axaml` 定义控件样式，`Icons/AppIcons.cs` 提供共享矢量图标，ViewModel 只新增 `Geometry` 图标属性；六个视图按新样式调整布局与图标，业务命令和状态不变。

**Tech Stack:** .NET 10、Avalonia 12、Fluent2Theme、CommunityToolkit.Mvvm、xUnit。

**Spec:** `docs/superpowers/specs/2026-12-11-ui-redesign-design.md`

## Global Constraints

- 颜色、字号、圆角、间距严格按 spec 的令牌值；Light/Dark 两套 `ThemeDictionaries` 必须同时定义所有被引用的资源键。
- 不修改扫描/合并/清理/去广告的业务逻辑与命令语义。
- 新增图标统一为 24×24、stroke 1.6 的线性几何，不引入图片资源或第三方图标包。
- 每个任务结束运行 `source scripts/env.sh && dotnet build`，0 警告 0 错误才算完成。
- 不提交 commit，除非用户明确要求。
- 中文文案与现有 `Classes` 命名尽量保留，减少无谓 diff。

## Review Focus

- **XAML 运行时资源缺失**：任何 `DynamicResource` 键在 Light/Dark 中缺失都只会在启动时暴露 → 最终任务必须启动应用冒烟。
- **自定义 CheckBox 模板**：重写模板可能破坏点击、空格键切换、禁用态 → 冒烟时逐项验证。
- **ComboBox 下拉**：覆盖样式后弹出层、选中项、键盘操作不能回退 → 冒烟时打开下拉。
- **最小窗口 980×640**：标题增大到 26、卡片内边距增大后，工具条与文件卡片可能被裁切 → 手动缩窗检查。
- **图标描边**：`Geometry.Parse` 失败或坐标越界会显示空白 → 冒烟时检查导航、分类、空状态与按钮图标。

---

### Task 1: 设计令牌与主题资源

**Files:**
- Modify: `src/BAWindowsTools.App/Styles/Theme.axaml`

**Interfaces:**
- Produces: 资源键 `AppBackgroundBrush`、`SurfaceBrush`、`SurfaceAltBrush`、`SurfaceMutedBrush`、`CardBorderBrush`、`DividerBrush`、`TextPrimaryBrush`、`TextSecondaryBrush`、`TextTertiaryBrush`、`AccentBrush`、`AccentHoverBrush`、`AccentSoftBrush`、`AccentTextBrush`、`Danger*`、`Warning*`、`Success*`、`SidebarBackgroundBrush`、`SidebarTextBrush`、`SidebarMutedBrush`、`SidebarDividerBrush`、`SidebarHoverBrush`、`SidebarSelectedBrush`、`SidebarSelectedShadowBrush`。

- [ ] **Step 1: 替换浅色字典**

按 spec 写入：画布 `#F3F5F3`、卡片 `#FFFFFF`、次级面 `#F5F8F5`、三级面 `#E9EFEA`、描边 `#E1E7E2` / `#D0D9D2`、主文字 `#18201B`、次文字 `#58645C`、弱文字 `#748078`、强调绿 `#0E8A43` / hover `#0B7839` / soft `#E8F7EE` / text `#0A6B34`、危险 `#C42B1C` / soft `#FDE7E9`、警告 `#9D5D00` / soft `#FFF4CE`、成功 `#0F7B0F` / soft `#DFF6DD`；侧栏 `#ECF2ED`、文字 `#1B241E`、弱文字 `#5F6D64`、分隔 `#DCE5DE`、hover `rgba(14,138,67,.06)`、选中 `#FFFFFF`。浅色卡片描边设为 `Transparent`（用阴影分层）。

- [ ] **Step 2: 替换深色字典**

画布 `#161B18`、卡片 `#1E2420`、次级面 `#232B26`、三级面 `#2A332D`、描边 `#303A33` / `#3E4A41`、主文字 `#EDF4EF`、次文字 `#C4D0C8`、弱文字 `#9AA79F`、强调绿 `#3DDC7A` / hover `#69E995` / soft `#123322` / text `#9BF0B8`、侧栏 `#141A16`、选中 `#2A332D`。

- [ ] **Step 3: 字体与系统强调色**

`UiFontFamily` = `Segoe UI Variable Text, Segoe UI, Inter, Microsoft YaHei UI, PingFang SC`；`MonoFontFamily` = `Cascadia Mono, Consolas, SF Mono, Menlo`；`SystemAccentColor` = `#0E8A43`（深色 `#3DDC7A`）。新增纯色键 `SidebarBackgroundBrush`、`SidebarSelectedBrush`；旧渐变资源（`PrimaryGradient*`、`BrandGradientBrush`、`SidebarGradientBrush`）暂时保留，避免本任务构建失败，Task 8 统一替换引用后删除。

- [ ] **Step 4: 构建**

Run: `source scripts/env.sh && dotnet build`
Expected: 0 warnings / 0 errors。

---

### Task 2: 矢量图标目录

**Files:**
- Create: `src/BAWindowsTools.App/Icons/AppIcons.cs`

**Interfaces:**
- Produces: `public static class AppIcons`，属性均为 `Avalonia.Media.Geometry`：
  `Spark, Shield, Files, Pie, Info, Scan, FolderOpen, Trash, Refresh, Apply, Undo, ArrowUp, Image, Document, Film, Music, Grid, Check, ChevronDown, Close`。

- [ ] **Step 1: 创建图标类**

使用 `Geometry.Parse` 静态初始化；统一 24×24 坐标、stroke 1.6、圆头；线性图标不填充。图标语义：Spark=清理、Shield=去广告、Files=文件管理、Pie=磁盘空间、Grid=全部/模块兜底、Scan=扫描、FolderOpen=选择文件夹、Trash=清理/合并、Refresh=刷新、Apply=应用、Undo=恢复、Image/Document/Film/Music=分类。

- [ ] **Step 2: 构建**

Run: `source scripts/env.sh && dotnet build`
Expected: 0 errors。

---

### Task 3: ViewModel 图标属性

**Files:**
- Modify: `src/BAWindowsTools.App/ViewModels/MainWindowViewModel.cs`
- Modify: `src/BAWindowsTools.App/ViewModels/FileCategory.cs`
- Modify: `src/BAWindowsTools.App/ViewModels/FilesPageViewModel.cs`
- Test: `tests/BAWindowsTools.UI.Tests/MainWindowViewModelTests.cs`
- Test: `tests/BAWindowsTools.UI.Tests/FilesPageViewModelTests.cs`

**Interfaces:**
- `ModuleItemViewModel.Icon: Geometry`（新增；旧 `Glyph` / `GlyphForeground` / `GlyphBackground` 暂时保留，Task 8 清理）。
- `FileCategoryClassifier.GetIcon(FileCategory? category): Geometry`（`null` → Grid）。
- `FileCategoryTabViewModel(FileCategory? category, string name)`，新增 `Icon: Geometry`（旧 `Glyph` 暂时保留）。
- `DuplicateFileEntryViewModel.CategoryIcon: Geometry` 与 `FileDuplicateGroupViewModel.CategoryIcon: Geometry`（新增；旧 `CategoryGlyph` 暂时保留）。

- [ ] **Step 1: 写失败测试**

在 `MainWindowViewModelTests` 增加：

```csharp
[Fact]
public void Modules_expose_vector_icons()
{
    var modules = new[]
    {
        CreateRuntime("com.bawindowstools.cleaner", "清理"),
        CreateRuntime("com.bawindowstools.files", "文件管理")
    };

    var viewModel = new MainWindowViewModel(
        modules, new StubPlatform(), "完整版", new StubPageFactory(), CreateAboutPage());

    Assert.All(viewModel.Modules, module => Assert.NotNull(module.Icon));
}
```

在 `FilesPageViewModelTests` 增加：

```csharp
[Fact]
public void Category_tabs_expose_vector_icons()
{
    var viewModel = new FilesPageViewModel(new FakeFileDedupService());

    Assert.All(viewModel.CategoryTabs, tab => Assert.NotNull(tab.Icon));
}
```

- [ ] **Step 2: 运行测试确认失败**

Run: `source scripts/env.sh && dotnet test tests/BAWindowsTools.UI.Tests --no-restore`
Expected: 编译失败，`Icon` 属性不存在。

- [ ] **Step 3: 实现图标属性**

`ModuleItemViewModel` 用 `GetIcon(string id)` 映射模块 id → `AppIcons.*`，新增 `Icon`，保留旧 Glyph 属性。`FileCategoryClassifier` 增加 `GetIcon`，复用 `AppIcons.Image/Document/Film/Music/Grid`。`FilesPageViewModel` 中：
- `CategoryTabs` 构造改为 `new FileCategoryTabViewModel(null, "全部")` 等；
- 新增 `DuplicateFileEntryViewModel.CategoryIcon => FileCategoryClassifier.GetIcon(Category)`；
- 新增 `FileDuplicateGroupViewModel.CategoryIcon`，保留旧 `CategoryGlyph`。

- [ ] **Step 4: 运行测试确认通过**

Run: `source scripts/env.sh && dotnet test tests/BAWindowsTools.UI.Tests --no-restore`
Expected: 全部通过。

- [ ] **Step 5: 构建**

Run: `source scripts/env.sh && dotnet build`
Expected: 0 errors（旧 Glyph 属性暂时保留，视图不受影响）。

---

### Task 4: 基础控件样式

**Files:**
- Modify: `src/BAWindowsTools.App/Styles/Controls.axaml`

**Interfaces:**
- Produces: 供所有视图使用的 classes：`page-title/page-subtitle/eyebrow/section-title/metric/metric-label/muted/subtle/path/status/value/empty-title`、`card/card.flat/card.tight/list-card/list-row`、`chip` 及语义变体、`btn.primary/secondary/ghost/danger-outline/sm/icon-only`、`tabs`、`nav`、`inner-row`、`thumb`、`keep`、`tile-card`。

- [ ] **Step 1: 排版与卡片**

标题 26 SemiBold；区块 15 SemiBold；正文 13；辅助 12；微型 11；`path` 使用 Mono 11。`.card`：圆角 8、内边距 16、`BoxShadow="0 1 3 0 #12000000"`、描边 `CardBorderBrush`（浅色透明、深色可见）。新增 `.list-card`（内边距 0）与 `.list-row`（内边距 12,16；`+ .list-row` 上边框 1px divider；`:pointerover` 背景 `SurfaceAltBrush`）。

- [ ] **Step 2: 按钮**

统一圆角 4、高度 32、FontWeight 500。`.primary` 实心 `AccentBrush`（无渐变），hover `AccentHoverBrush`；`.secondary` 白底 + 描边 + `BoxShadow="0 1 1 0 #0A000000"`；`.ghost` 透明；`.danger-outline` 白底 + `DangerBorder` 描边 + Danger 文字；focus-visible 使用 accent 描边/外环。

- [ ] **Step 3: 标签、复选框、下拉、提示**

`.chip` 胶囊（999）、高度 20、11px；语义色沿用 soft 背景。`CheckBox` 自定义模板：根 Grid 32×32 命中区，内部 Border 16×16、圆角 3，`Path#PART_Check` 默认隐藏；`:checked` 背景/描边 `AccentBrush` 且 Check 可见；`:focus-visible` 外环；`:disabled` 透明度。`ComboBox` 圆角 4、白底、描边 `BorderStrong`、轻阴影；`ComboBoxItem` 内边距 10,6，选中 `AccentSoftBrush`。`ToolTip` 白底/描边/11.5px。`ProgressBar` 高 4、圆角 3。

- [ ] **Step 4: 导航与分类标签**

`ListBox.nav`：项目圆角 6、内边距 9,10；`:selected` 时对 `ContentPresenter#PART_ContentPresenter` 设置背景白（深色 `SidebarSelectedBrush`）、`BoxShadow` 轻阴影、`BorderThickness="3,0,0,0"` 与 `BorderBrush=AccentBrush`；`.nav-icon` 默认 `SidebarMutedBrush`，选中 `AccentBrush`。`ListBox.tabs`：透明背景，选中项 `ContentPresenter#PART_ContentPresenter` 底部 2px `AccentBrush` 描边，文字 accent；计数 chip 用小胶囊。

- [ ] **Step 5: 构建**

Run: `source scripts/env.sh && dotnet build`
Expected: 0 errors。

---

### Task 5: 主窗口

**Files:**
- Modify: `src/BAWindowsTools.App/MainWindow.axaml`

- [ ] **Step 1: 侧栏与品牌区**

列宽 284 → 260；移除两个装饰性 `Ellipse` 光斑与 `SidebarGradientBrush`，改用 `SidebarBackgroundBrush`；品牌块 34×34、`AccentBrush` 底、白色「博」；版本 chip 保留但改小。

- [ ] **Step 2: 导航图标**

`ModuleItemViewModel` 模板移除 32×32 Glyph 色块，改为 `Path Data="{Binding Icon}" Classes="nav-icon" Stroke=... Width=18 Height=18`；名称 12.5 SemiBold、描述 10；选中态由 Task 4 样式提供。

- [ ] **Step 3: 底部卡片**

「关于与更新」卡片使用侧栏 hover 底、1px 描边、圆角 8；按钮改 `.sidebar` 样式；平台信息 9px。

- [ ] **Step 4: 构建**

Run: `source scripts/env.sh && dotnet build`
Expected: 0 errors。

---

### Task 6: 清理与去广告页

**Files:**
- Modify: `src/BAWindowsTools.App/Views/CleanerView.axaml`
- Modify: `src/BAWindowsTools.App/Views/DebloatView.axaml`

- [ ] **Step 1: 工具条图标**

扫描按钮加 `AppIcons.Scan`、清理/合并加 `AppIcons.Trash`、刷新加 `AppIcons.Refresh`、应用加 `AppIcons.Apply`、恢复加 `AppIcons.Undo`；图标 `Path` stroke 使用所在按钮前景色（主按钮白色、描边按钮 `Danger`/`TextSecondary`）。

- [ ] **Step 2: 结果列表改为单卡片分隔行**

把 `ItemsControl` 包进 `Border Classes="card list-card"`；每个条目改为 `Border Classes="list-row"`，内部保持复选框/名称/风险 chip/描述/大小结构；行高约 56。

- [ ] **Step 3: 空状态与页头**

空状态图标改用 `AppIcons.Spark` / `AppIcons.Shield`（40×40 soft 底），删除 `✦`、`◎` 文本；页头文字沿用 class 样式，不再内联大字号。

- [ ] **Step 4: 构建**

Run: `source scripts/env.sh && dotnet build`
Expected: 0 errors。

---

### Task 7: 文件管理页

**Files:**
- Modify: `src/BAWindowsTools.App/Views/FilesView.axaml`

- [ ] **Step 1: 工具条与分类切换**

扫描/合并/选择文件夹/默认位置加图标；分类 `ListBox.tabs` 的 `DataTemplate` 用 `Path Data="{Binding Icon}"` 替换 `Glyph` 文本，选中项文字/图标变 accent，计数使用小胶囊。

- [ ] **Step 2: 分组卡片**

分组头部加 `CategoryIcon`；chip 改胶囊；元信息 11px；「合并此组」`.secondary.sm`；保留项行路径使用 `.path`；分隔线保留。

- [ ] **Step 3: 文件卡片**

tile 宽度 188 → 180；缩略图高度 112 → 116、圆角 8；推荐卡片白底 + 1px 绿色描边 + 1px 内环；`推荐` 角标胶囊；文件名字号 11.5、路径 9.5–11（按空间）；保留按钮胶囊。

- [ ] **Step 4: 空状态与预览弹层**

空状态图标换成 `AppIcons.Files` / `AppIcons.Grid`（删除 `❏`、`⌁`）；预览弹层头部关闭按钮改图标 `AppIcons.Close`，圆角 8，保持遮罩。

- [ ] **Step 5: 构建**

Run: `source scripts/env.sh && dotnet build`
Expected: 0 errors。

---

### Task 8: 磁盘、关于、模块概览与自绘控件

**Files:**
- Modify: `src/BAWindowsTools.App/Views/DiskView.axaml`
- Modify: `src/BAWindowsTools.App/Views/AboutView.axaml`
- Modify: `src/BAWindowsTools.App/Views/ModuleOverviewView.axaml`
- Modify: `src/BAWindowsTools.App/Controls/TreemapControl.cs`
- Modify: `src/BAWindowsTools.App/Controls/ScanRadarControl.cs`

- [ ] **Step 1: 磁盘页**

工具条按钮加 `Scan`/`ArrowUp` 图标；空状态图标改 `AppIcons.Pie`；Treemap 容器圆角 8、无阴影；子项行用 `.inner-row` hover 样式。

- [ ] **Step 2: 关于与模块概览**

品牌块改 `AccentBrush`（去渐变）；版本/渠道 chip 胶囊；按钮样式统一；模块概览图标改用 `ModuleItemViewModel.Icon`（或 `AppIcons.Grid` 兜底），删除文字 Glyph。

- [ ] **Step 3: 自绘控件配色**

`ScanRadarControl`：浅色 accent `#0E8A43`、深色 `#3DDC7A`（保留 15fps 与失焦暂停）。`TreemapControl` 调色板首色改为 `#0E8A43`，其余保持可区分。

- [ ] **Step 4: 构建**

Run: `source scripts/env.sh && dotnet build`
Expected: 0 errors。

- [ ] **Step 5: 清理旧图标与渐变资源**

所有视图切换完成后：删除 `ModuleItemViewModel.Glyph/GlyphForeground/GlyphBackground`、`FileCategoryClassifier.GetGlyph`、`FileCategoryTabViewModel.Glyph`、`DuplicateFileEntryViewModel.CategoryGlyph`、`FileDuplicateGroupViewModel.CategoryGlyph`，以及 `Theme.axaml` 中不再被引用的 `PrimaryGradient*`、`BrandGradientBrush`、`SidebarGradientBrush`；删除 `Controls.axaml` 中对渐变键的引用。运行 `source scripts/env.sh && dotnet build`，Expected: 0 errors。

---

### Task 9: 全量验证与冒烟

- [ ] **Step 1: 全量测试**

Run: `source scripts/env.sh && dotnet test --no-build`
Expected: 全部通过（0 failed）。

- [ ] **Step 2: 启动冒烟**

Run: `source scripts/env.sh && dotnet run --project src/BAWindowsTools.App -c Debug`（后台运行）
检查：窗口正常出现、无 XAML 异常日志；导航切换各页；文件页分类切换与空状态；清理页勾选框点击/空格；去广告刷新；磁盘页下拉；浅色/深色（系统主题）下文字可读。结束后关闭进程。

- [ ] **Step 3: 最小窗口检查**

把窗口缩到 980×640，确认工具条按钮不换行裁切、文件卡片不重叠、预览弹层可关闭。

- [ ] **Step 4: 汇报**

输出改动文件列表、测试结果、冒烟结论与仍存在的视觉风险；不提交 commit。
