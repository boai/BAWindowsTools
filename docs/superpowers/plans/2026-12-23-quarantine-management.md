# 隔离区管理 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 补齐隔离区管理闭环：宿主级「隔离区」页查看已隔离文件，支持恢复（冲突时恢复并重命名）、二次确认的永久删除与过期清理，以及可配置保留期（默认 30 天）的启动自动清理。

**Architecture:** 扩展 SDK `IQuarantineService`（冲突专用异常、带 `QuarantineRestoreMode` 的恢复、单条删除）并在 `FileQuarantineService` 实现；Core 新增 `QuarantinePreferences` 包装 `IModuleSettings` 存保留天数；App 新增 `QuarantinePageViewModel` + `QuarantineView`，作为宿主级页面由 `MainWindowViewModel` 导航，与「关于与更新」同类，不新增模块工程。

**Tech Stack:** .NET 10、C#、Avalonia 12（Fluent2Theme）、CommunityToolkit.Mvvm 8.4.2、xUnit、System.Text.Json。

**Spec:** `docs/superpowers/specs/2026-12-23-quarantine-management-design.md`

## Global Constraints

- 严格按 spec 的签名、文案、行为与测试值；`QuarantineRestoreMode` / `QuarantineRestoreConflictException` / `QuarantinePreferences` 的命名与签名不得改动。
- 架构约束：SDK 不引用 Core/UI；Core 不引用 Avalonia；App 可引用 Core 与 SDK。不新增工程、不新增 NuGet 包。
- 构建 0 警告 0 错误（nullable 开启、warnings-as-errors）。测试与构建前先 `source scripts/env.sh`。
- 所有用户可见文案为中文；不留 TODO、占位、跳过测试。
- **每任务提交**：每个任务通过构建+测试后，由实现者在 `develop` 分支提交一次（中文 Conventional Commit；仓库本地身份 `boai <sunboyan@outlook.com>`）；不推送。
- `Geometry.Parse` 依赖 Avalonia 渲染后端，不在无渲染后端的单元测试中调用（图标只经构建与启动冒烟验证）。
- 恢复绝不覆盖现有文件；所有删除（`DeleteAsync`、`PurgeAsync`、恢复后的项目目录清理）只删隔离区根目录下的项目目录，不使用 manifest 的 `QuarantinedPath` 决定删除目标。

## Review Focus

- 恢复失败若不是「目标被占用」（如隔离文件已被外部删除抛 `FileNotFoundException`）：必须提示「恢复失败：…」且不得显示「恢复并重命名」→ Task 4 的 `Restore_failure_other_than_conflict_keeps_item_and_shows_error`。
- 保留期设置文件被手工写成越界值（如 500 或 0）：回退默认 30 天，页面仍能加载 → Task 2 的 `Retention_falls_back_to_default_for_out_of_range_stored_value`。
- 冲突目标是目录而非文件：同样重命名恢复，不覆盖目录 → Task 1 的 `Restore_with_rename_treats_existing_directory_as_conflict`。
- manifest 被篡改使 `QuarantinedPath` 指向隔离区根目录外：`PurgeAsync` 不得删除根目录外文件 → Task 1 的 `Purge_does_not_follow_manifest_path_outside_quarantine_root`。
- 确认执行删除时项目已在别处消失（`DeleteAsync` 返回 `false`）：刷新列表并提示，不误报已删除 → Task 4 的 `Confirm_delete_when_already_missing_reloads_and_reports`。

---

### Task 1: SDK 契约与 FileQuarantineService 扩展

**Files:**
- Create: `src/BAWindowsTools.Sdk/QuarantineRestoreMode.cs`
- Create: `src/BAWindowsTools.Sdk/QuarantineRestoreConflictException.cs`
- Modify: `src/BAWindowsTools.Sdk/IQuarantineService.cs`
- Modify: `src/BAWindowsTools.Core/Quarantine/FileQuarantineService.cs`
- Test: `tests/BAWindowsTools.Core.Tests/FileQuarantineServiceTests.cs`

**Interfaces:**
- Produces:
  - `namespace BAWindowsTools.Sdk; public enum QuarantineRestoreMode { FailIfExists = 0, Rename = 1 }`
  - `namespace BAWindowsTools.Sdk; public sealed class QuarantineRestoreConflictException : IOException`，构造函数 `(string originalPath)`，消息 `$"Restore target already exists: {originalPath}"`
  - `IQuarantineService` 新增：
    - `ValueTask<string> RestoreAsync(Guid id, QuarantineRestoreMode mode, CancellationToken cancellationToken = default)`
    - `ValueTask<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default)`
    - 原 `ValueTask RestoreAsync(Guid id, CancellationToken cancellationToken = default)` 保留，语义不变。
  - `FileQuarantineService` 实现上述全部成员。

- [ ] **Step 1: 写失败测试**

修改 `tests/BAWindowsTools.Core.Tests/FileQuarantineServiceTests.cs`：

文件顶部 using 改为：

```csharp
using System.Text.Json;

using BAWindowsTools.Core.Quarantine;
using BAWindowsTools.Sdk;
```

把现有 `Restore_fails_when_target_already_exists` 的断言替换为（其余保持不变）：

```csharp
var exception = await Assert.ThrowsAsync<QuarantineRestoreConflictException>(
    async () => await service.RestoreAsync(item.Id));
Assert.IsAssignableFrom<IOException>(exception);
Assert.Equal("new file", await File.ReadAllTextAsync(sourcePath));
Assert.Single(await service.ListAsync());
```

新增以下测试与私有辅助方法：

```csharp
[Fact]
public async Task Restore_with_rename_restores_original_path_when_free()
{
    var root = CreateTempDirectory();
    try
    {
        var (service, item, sourcePath) = await CreateQuarantinedAsync(root);

        var restoredPath = await service.RestoreAsync(item.Id, QuarantineRestoreMode.Rename);

        Assert.Equal(sourcePath, restoredPath);
        Assert.True(File.Exists(sourcePath));
        Assert.Equal("restore me", await File.ReadAllTextAsync(sourcePath));
        Assert.Empty(await service.ListAsync());
    }
    finally
    {
        Directory.Delete(root, recursive: true);
    }
}

[Fact]
public async Task Restore_with_rename_uses_numbered_suffix_on_conflict()
{
    var root = CreateTempDirectory();
    try
    {
        var (service, item, sourcePath) = await CreateQuarantinedAsync(root);
        await File.WriteAllTextAsync(sourcePath, "new file");

        var restoredPath = await service.RestoreAsync(item.Id, QuarantineRestoreMode.Rename);

        Assert.Equal(Path.Combine(root, "example (1).txt"), restoredPath);
        Assert.Equal("restore me", await File.ReadAllTextAsync(restoredPath));
        Assert.Equal("new file", await File.ReadAllTextAsync(sourcePath));
        Assert.Empty(await service.ListAsync());
    }
    finally
    {
        Directory.Delete(root, recursive: true);
    }
}

[Fact]
public async Task Restore_with_rename_increments_suffix_until_available()
{
    var root = CreateTempDirectory();
    try
    {
        var (service, item, sourcePath) = await CreateQuarantinedAsync(root);
        await File.WriteAllTextAsync(sourcePath, "a");
        await File.WriteAllTextAsync(Path.Combine(root, "example (1).txt"), "b");

        var restoredPath = await service.RestoreAsync(item.Id, QuarantineRestoreMode.Rename);

        Assert.Equal(Path.Combine(root, "example (2).txt"), restoredPath);
    }
    finally
    {
        Directory.Delete(root, recursive: true);
    }
}

[Theory]
[InlineData("README", "README (1)")]
[InlineData("archive.tar.gz", "archive.tar (1).gz")]
public async Task Restore_with_rename_preserves_name_and_last_extension(string fileName, string expectedName)
{
    var root = CreateTempDirectory();
    try
    {
        var (service, item, sourcePath) = await CreateQuarantinedAsync(root, fileName);
        await File.WriteAllTextAsync(sourcePath, "occupied");

        var restoredPath = await service.RestoreAsync(item.Id, QuarantineRestoreMode.Rename);

        Assert.Equal(Path.Combine(root, expectedName), restoredPath);
        Assert.Equal("restore me", await File.ReadAllTextAsync(restoredPath));
    }
    finally
    {
        Directory.Delete(root, recursive: true);
    }
}

[Fact]
public async Task Restore_with_rename_treats_existing_directory_as_conflict()
{
    var root = CreateTempDirectory();
    try
    {
        var (service, item, sourcePath) = await CreateQuarantinedAsync(root);
        Directory.CreateDirectory(sourcePath);

        var restoredPath = await service.RestoreAsync(item.Id, QuarantineRestoreMode.Rename);

        Assert.Equal(Path.Combine(root, "example (1).txt"), restoredPath);
        Assert.True(File.Exists(restoredPath));
        Assert.True(Directory.Exists(sourcePath));
    }
    finally
    {
        Directory.Delete(root, recursive: true);
    }
}

[Fact]
public async Task Delete_removes_item_directory_and_returns_true()
{
    var root = CreateTempDirectory();
    try
    {
        var (service, item, _) = await CreateQuarantinedAsync(root);

        Assert.True(await service.DeleteAsync(item.Id));
        Assert.False(File.Exists(item.QuarantinedPath));
        Assert.False(Directory.Exists(Path.GetDirectoryName(item.QuarantinedPath)!));
        Assert.Empty(await service.ListAsync());
        Assert.False(await service.DeleteAsync(item.Id));
    }
    finally
    {
        Directory.Delete(root, recursive: true);
    }
}

[Fact]
public async Task Purge_with_max_cutoff_removes_all_items()
{
    var root = CreateTempDirectory();
    try
    {
        var (service, item, _) = await CreateQuarantinedAsync(root);

        var purged = await service.PurgeAsync(DateTimeOffset.MaxValue);

        Assert.Equal(1, purged);
        Assert.Empty(await service.ListAsync());
        Assert.False(Directory.Exists(Path.GetDirectoryName(item.QuarantinedPath)!));
    }
    finally
    {
        Directory.Delete(root, recursive: true);
    }
}

[Fact]
public async Task Purge_does_not_follow_manifest_path_outside_quarantine_root()
{
    var root = CreateTempDirectory();
    try
    {
        var (service, item, _) = await CreateQuarantinedAsync(root);
        var victimPath = Path.Combine(root, "victim.txt");
        await File.WriteAllTextAsync(victimPath, "do not delete");

        var manifestPath = Path.Combine(Path.GetDirectoryName(item.QuarantinedPath)!, "manifest.json");
        var stored = JsonSerializer.Deserialize<QuarantineItem>(await File.ReadAllTextAsync(manifestPath))!;
        await File.WriteAllTextAsync(manifestPath, JsonSerializer.Serialize(stored with { QuarantinedPath = victimPath }));

        var purged = await service.PurgeAsync(DateTimeOffset.MaxValue);

        Assert.Equal(1, purged);
        Assert.True(File.Exists(victimPath));
        Assert.False(Directory.Exists(Path.GetDirectoryName(item.QuarantinedPath)!));
    }
    finally
    {
        Directory.Delete(root, recursive: true);
    }
}

private static async Task<(FileQuarantineService Service, QuarantineItem Item, string SourcePath)> CreateQuarantinedAsync(
    string root,
    string fileName = "example.txt")
{
    var sourcePath = Path.Combine(root, fileName);
    await File.WriteAllTextAsync(sourcePath, "restore me");
    var service = new FileQuarantineService(Path.Combine(root, "quarantine"));
    var item = await service.QuarantineAsync(sourcePath, "com.bawindowstools.cleaner");
    return (service, item, sourcePath);
}
```

- [ ] **Step 2: 运行测试确认编译失败**

Run: `bash -lc 'source scripts/env.sh && dotnet test tests/BAWindowsTools.Core.Tests --no-restore'`
Expected: 编译失败，`QuarantineRestoreMode` / `QuarantineRestoreConflictException` 未定义。

- [ ] **Step 3: 新增 SDK 类型并扩展接口**

创建 `src/BAWindowsTools.Sdk/QuarantineRestoreMode.cs`：

```csharp
namespace BAWindowsTools.Sdk;

public enum QuarantineRestoreMode
{
    FailIfExists = 0,
    Rename = 1
}
```

创建 `src/BAWindowsTools.Sdk/QuarantineRestoreConflictException.cs`：

```csharp
namespace BAWindowsTools.Sdk;

public sealed class QuarantineRestoreConflictException : IOException
{
    public QuarantineRestoreConflictException(string originalPath)
        : base($"Restore target already exists: {originalPath}")
    {
        OriginalPath = originalPath;
    }

    public string OriginalPath { get; }
}
```

在 `IQuarantineService` 中，保留现有 `RestoreAsync(Guid, CancellationToken)`，加入：

```csharp
ValueTask<string> RestoreAsync(
    Guid id,
    QuarantineRestoreMode mode,
    CancellationToken cancellationToken = default);

ValueTask<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default);
```

- [ ] **Step 4: 实现 FileQuarantineService**

在 `src/BAWindowsTools.Core/Quarantine/FileQuarantineService.cs` 中：

1. 私有辅助：
   - `private string GetItemDirectory(Guid id) => Path.Combine(QuarantineRoot, id.ToString("N"));`
   - `private static bool PathOccupied(string path) => File.Exists(path) || Directory.Exists(path);`
   - `private static string FindAvailableRestorePath(string originalPath)`：取 `Path.GetDirectoryName(originalPath) ?? string.Empty`、`Path.GetFileNameWithoutExtension(originalPath)`、`Path.GetExtension(originalPath)`，从 `index = 1` 递增，候选 `Path.Combine(directory, $"{name} ({index}){extension}")`，返回第一个 `!PathOccupied(candidate)` 的路径。
2. `RestoreAsync(Guid id, CancellationToken)` 改为委托：`await RestoreAsync(id, QuarantineRestoreMode.FailIfExists, cancellationToken).ConfigureAwait(false);`
3. `public async ValueTask<string> RestoreAsync(Guid id, QuarantineRestoreMode mode, CancellationToken cancellationToken = default)`：
   - 读 manifest（`ReadItemAsync(id, ...)`），缺失抛 `InvalidOperationException($"Quarantine item {id} was not found.")`（同现文案）。
   - 创建 `OriginalPath` 的父目录（若非空）。
   - `destination = item.OriginalPath`；若 `PathOccupied(destination)`：`FailIfExists` 抛 `new QuarantineRestoreConflictException(destination)`，`Rename` 则 `destination = FindAvailableRestorePath(destination)`。
   - 若 `!File.Exists(item.QuarantinedPath)` 抛 `FileNotFoundException("Quarantined file was not found.", item.QuarantinedPath)`。
   - `MoveOrCopy(item.QuarantinedPath, destination)`；删除项目目录 `GetItemDirectory(id)`（存在则 `Directory.Delete(..., recursive: true)`，不再用 `QuarantinedPath` 的父目录）；返回 `destination`。
4. `public ValueTask<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default)`：先 `cancellationToken.ThrowIfCancellationRequested()`；`var itemDirectory = GetItemDirectory(id);` 不存在返回 `ValueTask.FromResult(false)`；存在则递归删除并返回 `ValueTask.FromResult(true)`。
5. `PurgeAsync`：保留 `Directory.Exists(QuarantineRoot)` 早退与过滤条件 `item.QuarantinedAtUtc >= olderThanUtc` 跳过，但遍历 `Directory.EnumerateDirectories(QuarantineRoot)`，对每个目录读取其 `manifest.json`（可抽 `private async ValueTask<QuarantineItem?> ReadManifestAsync(string manifestPath, CancellationToken)` 供 `ReadItemAsync` 复用），满足条件时删除**枚举到的目录本身**，不再取 `QuarantinedPath` 的父目录。
6. `QuarantineAsync` 可复用 `GetItemDirectory(id)` 生成项目目录。

- [ ] **Step 5: 运行测试确认通过**

Run: `bash -lc 'source scripts/env.sh && dotnet test tests/BAWindowsTools.Core.Tests --no-restore'`
Expected: 全部通过（含既有 Cleaner/Files 相关调用仍编译）。

- [ ] **Step 6: 全量构建**

Run: `bash -lc 'source scripts/env.sh && dotnet build'`
Expected: 0 警告 0 错误（现有调用方通过旧 `RestoreAsync(id, ct)` 重载继续工作）。

---

### Task 2: 保留期设置 QuarantinePreferences

**Files:**
- Create: `src/BAWindowsTools.Core/Quarantine/QuarantinePreferences.cs`
- Test: `tests/BAWindowsTools.Core.Tests/QuarantinePreferencesTests.cs`

**Interfaces:**
- Consumes: `BAWindowsTools.Sdk.IModuleSettings`（`ValueTask<T?> GetAsync<T>(string key, CancellationToken)`、`ValueTask SetAsync<T>(string key, T value, CancellationToken)`）、`BAWindowsTools.Core.Settings.JsonModuleSettings(string filePath)`。
- Produces:
  - `namespace BAWindowsTools.Core.Quarantine; public sealed class QuarantinePreferences`
  - 常量/静态：`public const string RetentionDaysKey = "retentionDays";`、`DefaultRetentionDays = 30`、`MinRetentionDays = 1`、`MaxRetentionDays = 365`、`public static IReadOnlyList<int> RetentionDayOptions { get; } = [7, 14, 30, 60, 90];`
  - `public QuarantinePreferences(IModuleSettings settings)`
  - `public ValueTask<int> GetRetentionDaysAsync(CancellationToken cancellationToken = default)`：读取 `GetAsync<int?>(RetentionDaysKey)`，值在 `MinRetentionDays..MaxRetentionDays` 内返回值，否则返回 `DefaultRetentionDays`。
  - `public ValueTask SetRetentionDaysAsync(int days, CancellationToken cancellationToken = default)`：越界抛 `ArgumentOutOfRangeException(nameof(days))`；否则 `settings.SetAsync(RetentionDaysKey, days, cancellationToken)`。

- [ ] **Step 1: 写失败测试**

创建 `tests/BAWindowsTools.Core.Tests/QuarantinePreferencesTests.cs`：

```csharp
using BAWindowsTools.Core.Quarantine;
using BAWindowsTools.Core.Settings;

namespace BAWindowsTools.Core.Tests;

public sealed class QuarantinePreferencesTests
{
    [Fact]
    public async Task Retention_defaults_to_30_days_when_unset()
    {
        var root = CreateTempDirectory();
        try
        {
            var preferences = CreatePreferences(root);
            Assert.Equal(30, await preferences.GetRetentionDaysAsync());
            Assert.Equal(QuarantinePreferences.DefaultRetentionDays, await preferences.GetRetentionDaysAsync());
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Retention_roundtrips_saved_value()
    {
        var root = CreateTempDirectory();
        try
        {
            var preferences = CreatePreferences(root);
            await preferences.SetRetentionDaysAsync(14);

            Assert.Equal(14, await CreatePreferences(root).GetRetentionDaysAsync());
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Retention_falls_back_to_default_for_out_of_range_stored_value()
    {
        var root = CreateTempDirectory();
        try
        {
            var settings = new JsonModuleSettings(Path.Combine(root, "settings.json"));
            await settings.SetAsync(QuarantinePreferences.RetentionDaysKey, 500);
            var preferences = new QuarantinePreferences(settings);

            Assert.Equal(30, await preferences.GetRetentionDaysAsync());
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Set_rejects_out_of_range_days()
    {
        var root = CreateTempDirectory();
        try
        {
            var preferences = CreatePreferences(root);
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
                async () => await preferences.SetRetentionDaysAsync(0));
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
                async () => await preferences.SetRetentionDaysAsync(366));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Retention_options_are_7_14_30_60_90()
    {
        Assert.Equal(new[] { 7, 14, 30, 60, 90 }, QuarantinePreferences.RetentionDayOptions);
    }

    private static QuarantinePreferences CreatePreferences(string root)
    {
        return new QuarantinePreferences(new JsonModuleSettings(Path.Combine(root, "settings.json")));
    }

    private static string CreateTempDirectory()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            "bawt-quarantine-prefs-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }
}
```

- [ ] **Step 2: 运行测试确认编译失败**

Run: `bash -lc 'source scripts/env.sh && dotnet test tests/BAWindowsTools.Core.Tests --no-restore'`
Expected: 编译失败，`QuarantinePreferences` 未定义。

- [ ] **Step 3: 实现 QuarantinePreferences**

按 Interfaces 实现 `src/BAWindowsTools.Core/Quarantine/QuarantinePreferences.cs`（构造函数 `ArgumentNullException.ThrowIfNull(settings)`；读取用 `GetAsync<int?>`；`SetRetentionDaysAsync` 先校验范围再返回 `_settings.SetAsync(RetentionDaysKey, days, cancellationToken)`）。

- [ ] **Step 4: 运行测试确认通过**

Run: `bash -lc 'source scripts/env.sh && dotnet test tests/BAWindowsTools.Core.Tests --no-restore'`
Expected: 全部通过。

- [ ] **Step 5: 构建**

Run: `bash -lc 'source scripts/env.sh && dotnet build'`
Expected: 0 警告 0 错误。

---

### Task 3: 归档图标 AppIcon.Archive

**Files:**
- Modify: `src/BAWindowsTools.App/Icons/AppIcons.cs`

**Interfaces:**
- Produces: `AppIcon.Archive`（枚举成员）与 `AppIcons.Archive`（`Geometry` 属性，走现有 `Get(AppIcon.Archive)`），供 Task 5 侧栏入口与 Task 6 视图/空状态使用。

- [ ] **Step 1: 添加枚举成员与几何**

在 `AppIcon` 枚举末尾（`Close` 之后）加 `Archive`。在 `Geometries` 字典加一项 24×24 线性归档盒（stroke 1.6、圆头、不填充），可用：

```csharp
[AppIcon.Archive] = Create(
    "M4 7.5 A1.5 1.5 0 0 1 5.5 6 H18.5 A1.5 1.5 0 0 1 20 7.5 V9.5 A1 1 0 0 1 19 10.5 H5 A1 1 0 0 1 4 9.5 Z " +
    "M5.5 10.5 V18 A1.5 1.5 0 0 0 7 19.5 H17 A1.5 1.5 0 0 0 18.5 18 V10.5 " +
    "M9.5 14 H14.5"),
```

并加属性 `public static Geometry Archive => Get(AppIcon.Archive);`。不写单元测试（`Geometry.Parse` 需要渲染后端）。

- [ ] **Step 2: 构建**

Run: `bash -lc 'source scripts/env.sh && dotnet build'`
Expected: 0 警告 0 错误。

---

### Task 4: 隔离区页面 ViewModel

**Files:**
- Create: `src/BAWindowsTools.App/ViewModels/QuarantinePageViewModel.cs`
- Test: `tests/BAWindowsTools.UI.Tests/QuarantinePageViewModelTests.cs`

**Interfaces:**
- Consumes: `IQuarantineService`（Task 1 新成员）、`QuarantineRestoreMode`、`QuarantineRestoreConflictException`、`QuarantinePreferences`（Task 2）、`ByteFormatter`（现有，`BAWindowsTools.App.ViewModels` 命名空间）、`CommunityToolkit.Mvvm.ComponentModel` / `.Input`（`AsyncRelayCommand<T>`、`RelayCommand<T>`）。
- Produces（Task 5/6 依赖）：

```csharp
namespace BAWindowsTools.App.ViewModels;

public sealed partial class QuarantineItemViewModel : ObservableObject
{
    public QuarantineItemViewModel(QuarantineItem item);
    public QuarantineItem Item { get; }
    public Guid Id { get; }
    public string FileName { get; }              // Path.GetFileName(Item.OriginalPath)
    public string OriginalPath { get; }
    public string SizeText { get; }              // ByteFormatter.Format(Item.SizeBytes)
    public string QuarantinedAtLocalText { get; } // ToLocalTime().ToString("yyyy-MM-dd HH:mm")
    public string SourceModuleText { get; }      // cleaner→"清理"，files→"文件管理"，其他→ModuleId
    [ObservableProperty] private bool hasRestoreConflict;
}

public sealed class QuarantineRetentionOption
{
    public QuarantineRetentionOption(int days);  // Days = days; Label = $"{days} 天"
    public int Days { get; }
    public string Label { get; }
}

public sealed partial class QuarantinePageViewModel : ObservableObject
{
    public QuarantinePageViewModel(IQuarantineService quarantine, QuarantinePreferences preferences);

    public ObservableCollection<QuarantineItemViewModel> Items { get; }
    public ObservableCollection<QuarantineRetentionOption> RetentionOptions { get; }

    public IAsyncRelayCommand RefreshCommand { get; }
    public IAsyncRelayCommand<QuarantineItemViewModel> RestoreCommand { get; }
    public IAsyncRelayCommand<QuarantineItemViewModel> RestoreWithRenameCommand { get; }
    public IRelayCommand<QuarantineItemViewModel> DismissRestoreConflictCommand { get; }
    public IRelayCommand<QuarantineItemViewModel> RequestDeleteCommand { get; }
    public IRelayCommand RequestPurgeExpiredCommand { get; }
    public IRelayCommand RequestClearAllCommand { get; }
    public IAsyncRelayCommand ConfirmCommand { get; }
    public IRelayCommand CancelConfirmCommand { get; }

    [ObservableProperty] private bool isBusy;
    [ObservableProperty] private string statusText = "正在读取隔离区…";
    [ObservableProperty] private string summaryText = "暂无隔离项目";
    [ObservableProperty] private bool hasItems;
    [ObservableProperty] private string? confirmationText;
    [ObservableProperty] private QuarantineRetentionOption? selectedRetention;
    [ObservableProperty] private string retentionHintText = string.Empty;

    public bool HasPendingConfirmation => !string.IsNullOrEmpty(ConfirmationText);
    public bool HasExpiredItems { get; }   // Items 中 QuarantinedAtUtc < UtcNow.AddDays(-保留天数)
    public bool ShowEmptyState => !IsBusy && !HasItems;

    public Task LoadAsync();   // 可由 RefreshCommand 与 MainWindowViewModel 调用；IsBusy 时直接返回
}
```

行为要点（spec §6）：`LoadAsync` 首次加载保留期（预设 7/14/30/60/90 + 设置中存在的预设外合法值，升序，选中当前值），然后重建 `Items`（保留服务返回顺序）、更新 `HasItems`/`SummaryText`（`{count:N0} 个项目 · {ByteFormatter.Format(total)}`，空为「暂无隔离项目」）、`StatusText`（空「隔离区为空。」；非空「共 {count:N0} 个项目，可恢复原位置或永久删除。」），清除待确认与冲突标记；异常 → `StatusText = $"读取隔离区失败：{ex.Message}"`、清空列表。待确认操作同一时刻只有一个（单条删除 / 清理过期 / 清空全部共用确认栏），`ConfirmCommand` 执行后清除待确认并重新加载；`IsBusy` 期间全部命令不可执行。`ConfirmCommand` 内部重新加载走不带 `IsBusy` 守卫的私有 `LoadCoreAsync()`，避免自我阻塞。

- [ ] **Step 1: 写失败测试**

创建 `tests/BAWindowsTools.UI.Tests/QuarantinePageViewModelTests.cs`：

```csharp
using BAWindowsTools.App.ViewModels;
using BAWindowsTools.Core.Quarantine;
using BAWindowsTools.Sdk;

namespace BAWindowsTools.UI.Tests;

public sealed class QuarantinePageViewModelTests
{
    [Fact]
    public async Task Load_maps_items_and_summary()
    {
        var service = new FakeQuarantineService();
        var newer = CreateItem("com.bawindowstools.files", Path.Combine("photos", "IMG_0001.JPG"), 2048, DateTimeOffset.UtcNow.AddHours(-1));
        var older = CreateItem("com.bawindowstools.cleaner", Path.Combine("temp", "cache.dat"), 1024, DateTimeOffset.UtcNow.AddHours(-2));
        var viewModel = CreatePage(service);

        await viewModel.LoadAsync();

        Assert.Equal(2, viewModel.Items.Count);
        Assert.Equal(newer.Id, viewModel.Items[0].Id);
        Assert.Equal("IMG_0001.JPG", viewModel.Items[0].FileName);
        Assert.Equal("文件管理", viewModel.Items[0].SourceModuleText);
        Assert.Equal("2 KB", viewModel.Items[0].SizeText);
        Assert.Equal(newer.QuarantinedAtUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm"), viewModel.Items[0].QuarantinedAtLocalText);
        Assert.Equal("清理", viewModel.Items[1].SourceModuleText);
        Assert.Equal("2 个项目 · 3 KB", viewModel.SummaryText);
        Assert.True(viewModel.HasItems);
        Assert.False(viewModel.ShowEmptyState);
        Assert.Contains("2", viewModel.StatusText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Load_empty_shows_empty_state()
    {
        var viewModel = CreatePage(new FakeQuarantineService());

        await viewModel.LoadAsync();

        Assert.Empty(viewModel.Items);
        Assert.False(viewModel.HasItems);
        Assert.True(viewModel.ShowEmptyState);
        Assert.Equal("暂无隔离项目", viewModel.SummaryText);
        Assert.Equal("隔离区为空。", viewModel.StatusText);
    }

    [Fact]
    public async Task Load_failure_shows_error_and_empty_state()
    {
        var service = new FakeQuarantineService { ListException = new IOException("disk gone") };
        var viewModel = CreatePage(service);

        await viewModel.LoadAsync();

        Assert.Empty(viewModel.Items);
        Assert.True(viewModel.ShowEmptyState);
        Assert.StartsWith("读取隔离区失败：", viewModel.StatusText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Restore_success_removes_item_and_reports_path()
    {
        var service = new FakeQuarantineService();
        var item = CreateItem("com.bawindowstools.cleaner", Path.Combine("temp", "cache.dat"), 1024, DateTimeOffset.UtcNow);
        service.Items.Add(item);
        var viewModel = CreatePage(service);
        await viewModel.LoadAsync();

        await viewModel.RestoreCommand.ExecuteAsync(viewModel.Items[0]);

        Assert.Equal((item.Id, QuarantineRestoreMode.FailIfExists), Assert.Single(service.Restores));
        Assert.Empty(viewModel.Items);
        Assert.False(viewModel.HasItems);
        Assert.Contains("已恢复", viewModel.StatusText, StringComparison.Ordinal);
        Assert.Contains(item.OriginalPath, viewModel.StatusText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Restore_conflict_marks_item_for_rename()
    {
        var service = new FakeQuarantineService();
        var item = CreateItem("com.bawindowstools.cleaner", Path.Combine("temp", "cache.dat"), 1024, DateTimeOffset.UtcNow);
        service.Items.Add(item);
        service.RestoreException = new QuarantineRestoreConflictException(item.OriginalPath);
        var viewModel = CreatePage(service);
        await viewModel.LoadAsync();

        await viewModel.RestoreCommand.ExecuteAsync(viewModel.Items[0]);

        Assert.Single(viewModel.Items);
        Assert.True(viewModel.Items[0].HasRestoreConflict);
        Assert.Contains("恢复并重命名", viewModel.StatusText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Restore_failure_other_than_conflict_keeps_item_and_shows_error()
    {
        var service = new FakeQuarantineService();
        var item = CreateItem("com.bawindowstools.cleaner", Path.Combine("temp", "cache.dat"), 1024, DateTimeOffset.UtcNow);
        service.Items.Add(item);
        service.RestoreException = new FileNotFoundException("Quarantined file was not found.");
        var viewModel = CreatePage(service);
        await viewModel.LoadAsync();

        await viewModel.RestoreCommand.ExecuteAsync(viewModel.Items[0]);

        Assert.Single(viewModel.Items);
        Assert.False(viewModel.Items[0].HasRestoreConflict);
        Assert.StartsWith("恢复失败：", viewModel.StatusText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Restore_with_rename_removes_item_and_reports_new_path()
    {
        var service = new FakeQuarantineService();
        var item = CreateItem("com.bawindowstools.cleaner", Path.Combine("temp", "cache.dat"), 1024, DateTimeOffset.UtcNow);
        service.Items.Add(item);
        service.RenamedPath = Path.Combine("temp", "cache (1).dat");
        var viewModel = CreatePage(service);
        await viewModel.LoadAsync();
        viewModel.Items[0].HasRestoreConflict = true;

        await viewModel.RestoreWithRenameCommand.ExecuteAsync(viewModel.Items[0]);

        Assert.Equal((item.Id, QuarantineRestoreMode.Rename), Assert.Single(service.Restores));
        Assert.Empty(viewModel.Items);
        Assert.Contains(Path.Combine("temp", "cache (1).dat"), viewModel.StatusText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Dismiss_restore_conflict_clears_flag()
    {
        var service = new FakeQuarantineService();
        service.Items.Add(CreateItem("com.bawindowstools.cleaner", Path.Combine("temp", "cache.dat"), 1024, DateTimeOffset.UtcNow));
        var viewModel = CreatePage(service);
        await viewModel.LoadAsync();
        viewModel.Items[0].HasRestoreConflict = true;

        viewModel.DismissRestoreConflictCommand.Execute(viewModel.Items[0]);

        Assert.False(viewModel.Items[0].HasRestoreConflict);
    }

    [Fact]
    public async Task Request_delete_sets_confirmation_and_cancel_clears()
    {
        var service = new FakeQuarantineService();
        service.Items.Add(CreateItem("com.bawindowstools.cleaner", Path.Combine("temp", "cache.dat"), 1024, DateTimeOffset.UtcNow));
        var viewModel = CreatePage(service);
        await viewModel.LoadAsync();

        viewModel.RequestDeleteCommand.Execute(viewModel.Items[0]);
        Assert.True(viewModel.HasPendingConfirmation);
        Assert.Contains("cache.dat", viewModel.ConfirmationText!, StringComparison.Ordinal);
        Assert.Contains("不可恢复", viewModel.ConfirmationText!, StringComparison.Ordinal);

        viewModel.CancelConfirmCommand.Execute(null);
        Assert.False(viewModel.HasPendingConfirmation);
        Assert.Null(viewModel.ConfirmationText);
        Assert.Empty(service.DeletedIds);
    }

    [Fact]
    public async Task Confirm_delete_removes_item_and_reports()
    {
        var service = new FakeQuarantineService();
        var item = CreateItem("com.bawindowstools.cleaner", Path.Combine("temp", "cache.dat"), 1024, DateTimeOffset.UtcNow);
        service.Items.Add(item);
        var viewModel = CreatePage(service);
        await viewModel.LoadAsync();
        viewModel.RequestDeleteCommand.Execute(viewModel.Items[0]);

        await viewModel.ConfirmCommand.ExecuteAsync(null);

        Assert.Equal(item.Id, Assert.Single(service.DeletedIds));
        Assert.Empty(viewModel.Items);
        Assert.False(viewModel.HasPendingConfirmation);
        Assert.Equal("已永久删除：cache.dat", viewModel.StatusText);
    }

    [Fact]
    public async Task Confirm_delete_when_already_missing_reloads_and_reports()
    {
        var service = new FakeQuarantineService();
        var item = CreateItem("com.bawindowstools.cleaner", Path.Combine("temp", "cache.dat"), 1024, DateTimeOffset.UtcNow);
        service.Items.Add(item);
        var viewModel = CreatePage(service);
        await viewModel.LoadAsync();
        viewModel.RequestDeleteCommand.Execute(viewModel.Items[0]);
        service.Items.Clear();                 // 列表打开后被其他途径删除
        service.DeleteResult = false;

        await viewModel.ConfirmCommand.ExecuteAsync(null);

        Assert.Empty(viewModel.Items);
        Assert.Equal(2, service.ListCallCount);
        Assert.Equal("该项目已不存在，列表已刷新。", viewModel.StatusText);
    }

    [Fact]
    public async Task Confirm_delete_failure_shows_error()
    {
        var service = new FakeQuarantineService();
        service.Items.Add(CreateItem("com.bawindowstools.cleaner", Path.Combine("temp", "cache.dat"), 1024, DateTimeOffset.UtcNow));
        service.DeleteException = new IOException("locked");
        var viewModel = CreatePage(service);
        await viewModel.LoadAsync();
        viewModel.RequestDeleteCommand.Execute(viewModel.Items[0]);

        await viewModel.ConfirmCommand.ExecuteAsync(null);

        Assert.StartsWith("永久删除失败：", viewModel.StatusText, StringComparison.Ordinal);
        Assert.False(viewModel.HasPendingConfirmation);
    }

    [Fact]
    public async Task Confirm_clear_all_purges_with_max_cutoff_and_reloads()
    {
        var service = new FakeQuarantineService();
        service.Items.Add(CreateItem("com.bawindowstools.cleaner", Path.Combine("temp", "a.dat"), 1024, DateTimeOffset.UtcNow));
        service.Items.Add(CreateItem("com.bawindowstools.files", Path.Combine("photos", "b.jpg"), 2048, DateTimeOffset.UtcNow));
        var viewModel = CreatePage(service);
        await viewModel.LoadAsync();

        viewModel.RequestClearAllCommand.Execute(null);
        Assert.Contains("全部 2 个项目", viewModel.ConfirmationText!, StringComparison.Ordinal);

        await viewModel.ConfirmCommand.ExecuteAsync(null);

        Assert.Equal(DateTimeOffset.MaxValue, Assert.Single(service.PurgeCutoffs));
        Assert.Empty(viewModel.Items);
        Assert.Equal("已永久删除 2 个项目。", viewModel.StatusText);
    }

    [Fact]
    public async Task Purge_expired_requires_expired_items_and_uses_retention_cutoff()
    {
        var service = new FakeQuarantineService();
        var expired = CreateItem("com.bawindowstools.cleaner", Path.Combine("temp", "old.dat"), 1024, DateTimeOffset.UtcNow.AddDays(-40));
        var fresh = CreateItem("com.bawindowstools.cleaner", Path.Combine("temp", "new.dat"), 2048, DateTimeOffset.UtcNow.AddDays(-1));
        service.Items.Add(expired);
        service.Items.Add(fresh);
        var viewModel = CreatePage(service);
        await viewModel.LoadAsync();

        Assert.True(viewModel.HasExpiredItems);
        Assert.True(viewModel.RequestPurgeExpiredCommand.CanExecute(null));
        viewModel.RequestPurgeExpiredCommand.Execute(null);
        Assert.Contains("1 个过期项目", viewModel.ConfirmationText!, StringComparison.Ordinal);
        var before = DateTimeOffset.UtcNow.AddDays(-30);
        await viewModel.ConfirmCommand.ExecuteAsync(null);
        var after = DateTimeOffset.UtcNow.AddDays(-30);

        var cutoff = Assert.Single(service.PurgeCutoffs);
        Assert.InRange(cutoff, before.AddSeconds(-1), after.AddSeconds(1));
        Assert.Equal(fresh.Id, Assert.Single(viewModel.Items).Id);
        Assert.Equal("已永久删除 1 个过期项目。", viewModel.StatusText);
    }

    [Fact]
    public async Task Purge_expired_is_disabled_without_expired_items()
    {
        var service = new FakeQuarantineService();
        service.Items.Add(CreateItem("com.bawindowstools.cleaner", Path.Combine("temp", "new.dat"), 2048, DateTimeOffset.UtcNow.AddDays(-1)));
        var viewModel = CreatePage(service);
        await viewModel.LoadAsync();

        Assert.False(viewModel.HasExpiredItems);
        Assert.False(viewModel.RequestPurgeExpiredCommand.CanExecute(null));
    }

    [Fact]
    public async Task Retention_defaults_to_30_and_change_is_saved()
    {
        var settings = new FakeModuleSettings();
        var viewModel = CreatePage(new FakeQuarantineService(), settings);

        await viewModel.LoadAsync();

        Assert.Equal(30, viewModel.SelectedRetention!.Days);
        Assert.Equal(new[] { "7 天", "14 天", "30 天", "60 天", "90 天" }, viewModel.RetentionOptions.Select(o => o.Label));

        viewModel.SelectedRetention = viewModel.RetentionOptions.Single(o => o.Days == 14);

        Assert.Equal(14, await settings.GetAsync<int?>(QuarantinePreferences.RetentionDaysKey));
        Assert.Contains("14", viewModel.RetentionHintText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Retention_keeps_custom_stored_value_in_options()
    {
        var settings = new FakeModuleSettings();
        await settings.SetAsync(QuarantinePreferences.RetentionDaysKey, 45);
        var viewModel = CreatePage(new FakeQuarantineService(), settings);

        await viewModel.LoadAsync();

        Assert.Equal(45, viewModel.SelectedRetention!.Days);
        Assert.Contains(viewModel.RetentionOptions, option => option.Days == 45);
    }

    [Fact]
    public async Task Retention_save_failure_shows_error()
    {
        var settings = new FakeModuleSettings { SetException = new IOException("read-only") };
        var viewModel = CreatePage(new FakeQuarantineService(), settings);
        await viewModel.LoadAsync();

        viewModel.SelectedRetention = viewModel.RetentionOptions.Single(o => o.Days == 14);

        Assert.StartsWith("保存保留期失败：", viewModel.StatusText, StringComparison.Ordinal);
        Assert.Contains("14", viewModel.RetentionHintText, StringComparison.Ordinal);
    }

    private static QuarantinePageViewModel CreatePage(
        FakeQuarantineService service,
        FakeModuleSettings? settings = null)
    {
        return new QuarantinePageViewModel(
            service,
            new QuarantinePreferences(settings ?? new FakeModuleSettings()));
    }

    private static QuarantineItem CreateItem(string moduleId, string originalPath, long size, DateTimeOffset quarantinedAt)
    {
        return new QuarantineItem
        {
            OriginalPath = originalPath,
            QuarantinedPath = Path.Combine("/quarantine", Guid.NewGuid().ToString("N"), Path.GetFileName(originalPath)),
            ModuleId = moduleId,
            SizeBytes = size,
            QuarantinedAtUtc = quarantinedAt
        };
    }

    private sealed class FakeQuarantineService : IQuarantineService
    {
        public List<QuarantineItem> Items { get; } = [];
        public List<(Guid Id, QuarantineRestoreMode Mode)> Restores { get; } = [];
        public List<Guid> DeletedIds { get; } = [];
        public List<DateTimeOffset> PurgeCutoffs { get; } = [];
        public Exception? ListException { get; set; }
        public Exception? RestoreException { get; set; }
        public Exception? RestoreWithRenameException { get; set; }
        public Exception? DeleteException { get; set; }
        public Exception? PurgeException { get; set; }
        public string? RenamedPath { get; set; }
        public bool DeleteResult { get; set; } = true;
        public int ListCallCount { get; private set; }

        public ValueTask<QuarantineItem> QuarantineAsync(string path, string moduleId, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public ValueTask RestoreAsync(Guid id, CancellationToken cancellationToken = default)
        {
            Restores.Add((id, QuarantineRestoreMode.FailIfExists));
            if (RestoreException is not null)
            {
                throw RestoreException;
            }

            Items.RemoveAll(item => item.Id == id);
            return ValueTask.CompletedTask;
        }

        public ValueTask<string> RestoreAsync(Guid id, QuarantineRestoreMode mode, CancellationToken cancellationToken = default)
        {
            Restores.Add((id, mode));
            if (RestoreWithRenameException is not null)
            {
                throw RestoreWithRenameException;
            }

            Items.RemoveAll(item => item.Id == id);
            return ValueTask.FromResult(RenamedPath ?? $"/restored/{id:N}");
        }

        public ValueTask<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
        {
            DeletedIds.Add(id);
            if (DeleteException is not null)
            {
                throw DeleteException;
            }

            if (!DeleteResult)
            {
                return ValueTask.FromResult(false);
            }

            Items.RemoveAll(item => item.Id == id);
            return ValueTask.FromResult(true);
        }

        public ValueTask<IReadOnlyList<QuarantineItem>> ListAsync(CancellationToken cancellationToken = default)
        {
            ListCallCount++;
            if (ListException is not null)
            {
                throw ListException;
            }

            IReadOnlyList<QuarantineItem> items = Items.OrderByDescending(item => item.QuarantinedAtUtc).ToArray();
            return ValueTask.FromResult(items);
        }

        public ValueTask<int> PurgeAsync(DateTimeOffset olderThanUtc, CancellationToken cancellationToken = default)
        {
            PurgeCutoffs.Add(olderThanUtc);
            if (PurgeException is not null)
            {
                throw PurgeException;
            }

            return ValueTask.FromResult(Items.RemoveAll(item => item.QuarantinedAtUtc < olderThanUtc));
        }
    }

    private sealed class FakeModuleSettings : IModuleSettings
    {
        private readonly Dictionary<string, object?> _values = new(StringComparer.Ordinal);

        public Exception? SetException { get; set; }

        public ValueTask<T?> GetAsync<T>(string key, CancellationToken cancellationToken = default)
        {
            if (_values.TryGetValue(key, out var value) && value is not null)
            {
                var targetType = Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T);
                if (targetType.IsInstanceOfType(value))
                {
                    return ValueTask.FromResult((T?)value);
                }
            }

            return ValueTask.FromResult<T?>(default);
        }

        public ValueTask SetAsync<T>(string key, T value, CancellationToken cancellationToken = default)
        {
            if (SetException is not null)
            {
                throw SetException;
            }

            _values[key] = value;
            return ValueTask.CompletedTask;
        }
    }
}
```

- [ ] **Step 2: 运行测试确认编译失败**

Run: `bash -lc 'source scripts/env.sh && dotnet test tests/BAWindowsTools.UI.Tests --no-restore'`
Expected: 编译失败，`QuarantinePageViewModel` 未定义。

- [ ] **Step 3: 实现 QuarantinePageViewModel.cs**

按 Interfaces 创建三个类型。实现约束：

- 构造函数构造全部命令（`new AsyncRelayCommand(LoadAsync, () => !IsBusy)`、`new AsyncRelayCommand<QuarantineItemViewModel>(RestoreAsync, CanActOnItem)`、`new RelayCommand<QuarantineItemViewModel>(DismissRestoreConflict, CanActOnItem)` 等；`CanActOnItem(item) => !IsBusy && item is not null`；`RequestPurgeExpiredCommand` 可执行为 `!IsBusy && HasExpiredItems`；`RequestClearAllCommand` 为 `!IsBusy && HasItems`；`ConfirmCommand` 为 `!IsBusy && HasPendingConfirmation`；`CancelConfirmCommand` 为 `HasPendingConfirmation`）。
- 私有枚举 `PendingKind { None, DeleteItem, PurgeExpired, ClearAll }` + `_pendingItem`；`Request*` 设置 `ConfirmationText`（文案按 spec：`将永久删除「{FileName}」，此操作不可恢复。`、`将永久删除 {n:N0} 个过期项目（{size}），此操作不可恢复。`、`将永久删除全部 {n:N0} 个项目（{size}），此操作不可恢复。`）。
- `LoadAsync`：`if (IsBusy) return;` → `IsBusy = true` → 首次读取保留期并填充 `RetentionOptions`/`SelectedRetention`/`RetentionHintText = $"超过 {days} 天自动永久删除，应用启动时执行。"` → `LoadCoreAsync()`；捕获异常时清空 `Items`、`HasItems = false`、更新 `SummaryText`、`CancelConfirm()`，并设 `StatusText = $"读取隔离区失败：{ex.Message}"`；`finally { IsBusy = false; NotifyCommands(); }`。
- `LoadCoreAsync()`：`CancelConfirm()`、`Items.Clear()`、按服务顺序重建、更新 `HasItems`/`SummaryText`/`StatusText`、清空各行 `HasRestoreConflict`（重建即清空）；不捕获异常（由调用方处理）。
- 保留期加载用 `_suppressRetentionSave` 标志避免初始化写回；`OnSelectedRetentionChanged` 更新提示文案、`_ = SaveRetentionAsync(value.Days)`、`NotifyCommands()`；`SaveRetentionAsync` 捕获异常写 `StatusText = $"保存保留期失败：{ex.Message}"`。
- `RestoreCommand`：调 `RestoreAsync(item.Id)`；`catch (QuarantineRestoreConflictException)` → 清其他行冲突标记、置当前行 `HasRestoreConflict = true`、`StatusText = "目标位置已有同名文件，可选择「恢复并重命名」。"`；其他异常 `StatusText = $"恢复失败：{ex.Message}"`。
- `RestoreWithRenameCommand`：调 `RestoreAsync(item.Id, QuarantineRestoreMode.Rename)`，成功移除该行、`StatusText = $"目标位置已存在，已恢复为：{restoredPath}"`；异常 `StatusText = $"恢复失败：{ex.Message}"`。
- `RemoveItem(item)`：从 `Items` 移除、`CancelConfirm()`、更新 `HasItems` 与 `SummaryText`（不覆盖调用方随后设置的 `StatusText`）。
- `ConfirmAsync`：捕获 kind/item → `CancelConfirm()` → `IsBusy = true`；单条删除 `DeleteAsync` 为 `true` 移除并 `StatusText = $"已永久删除：{item.FileName}"`，`false` 重新 `LoadCoreAsync()` 后 `StatusText = "该项目已不存在，列表已刷新。"`；过期用 `PurgeAsync(DateTimeOffset.UtcNow.AddDays(-保留天数))`，全部用 `PurgeAsync(DateTimeOffset.MaxValue)`，两者 `LoadCoreAsync()` 后设 `已永久删除 {purged:N0} 个过期项目。` / `已永久删除 {purged:N0} 个项目。`；异常时先尽力调用 `LoadCoreAsync()` 刷新列表（再包一层 try/catch 忽略刷新自身异常），再设 `StatusText = $"永久删除失败：{ex.Message}"`；`finally { IsBusy = false; NotifyCommands(); }`。
- `HasExpiredItems`：保留天数取 `SelectedRetention?.Days ?? QuarantinePreferences.DefaultRetentionDays`，比较 `item.Item.QuarantinedAtUtc < DateTimeOffset.UtcNow.AddDays(-days)`。
- `NotifyCommands()`：对所有命令调用 `NotifyCanExecuteChanged()`，并通知 `HasExpiredItems`、`ShowEmptyState`；在 `OnIsBusyChanged`、`OnHasItemsChanged`、`OnConfirmationTextChanged`（同时通知 `HasPendingConfirmation`）、`OnSelectedRetentionChanged` 与状态变化处调用。

- [ ] **Step 4: 运行测试确认通过**

Run: `bash -lc 'source scripts/env.sh && dotnet test tests/BAWindowsTools.UI.Tests --no-restore'`
Expected: 全部通过。

- [ ] **Step 5: 构建**

Run: `bash -lc 'source scripts/env.sh && dotnet build'`
Expected: 0 警告 0 错误。

---

### Task 5: MainWindowViewModel 隔离区导航

**Files:**
- Modify: `src/BAWindowsTools.App/ViewModels/MainWindowViewModel.cs`
- Modify: `tests/BAWindowsTools.UI.Tests/MainWindowViewModelTests.cs`

**Interfaces:**
- Consumes: `QuarantinePageViewModel.LoadAsync()`（Task 4）。
- Produces: `MainWindowViewModel` 构造函数增加第 6 个参数 `QuarantinePageViewModel quarantinePage`；新增 `public IRelayCommand OpenQuarantinePageCommand { get; }` 与 `public bool IsQuarantineOpen { get; }`（`ReferenceEquals(CurrentPage, _quarantinePage)`，`OnCurrentPageChanged` 中通知变化）。

- [ ] **Step 1: 更新并新增测试**

在 `MainWindowViewModelTests.cs`：

0. 文件顶部加 `using BAWindowsTools.Core.Quarantine;`。
1. 现有 4 处 `new MainWindowViewModel(...)` 调用末尾加 `, CreateQuarantinePage()`。
2. 新增辅助：

```csharp
private static QuarantinePageViewModel CreateQuarantinePage(StubQuarantineService? service = null)
{
    return new QuarantinePageViewModel(
        service ?? new StubQuarantineService(),
        new QuarantinePreferences(new StubModuleSettings()));
}
```

3. 新增私有桩类：

```csharp
private sealed class StubQuarantineService : IQuarantineService
{
    public int ListCallCount { get; private set; }

    public ValueTask<QuarantineItem> QuarantineAsync(string path, string moduleId, CancellationToken cancellationToken = default)
        => throw new NotSupportedException();

    public ValueTask RestoreAsync(Guid id, CancellationToken cancellationToken = default)
        => ValueTask.CompletedTask;

    public ValueTask<string> RestoreAsync(Guid id, QuarantineRestoreMode mode, CancellationToken cancellationToken = default)
        => throw new NotSupportedException();

    public ValueTask<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
        => ValueTask.FromResult(false);

    public ValueTask<IReadOnlyList<QuarantineItem>> ListAsync(CancellationToken cancellationToken = default)
    {
        ListCallCount++;
        IReadOnlyList<QuarantineItem> items = [];
        return ValueTask.FromResult(items);
    }

    public ValueTask<int> PurgeAsync(DateTimeOffset olderThanUtc, CancellationToken cancellationToken = default)
        => ValueTask.FromResult(0);
}

private sealed class StubModuleSettings : IModuleSettings
{
    public ValueTask<T?> GetAsync<T>(string key, CancellationToken cancellationToken = default)
        => ValueTask.FromResult<T?>(default);

    public ValueTask SetAsync<T>(string key, T value, CancellationToken cancellationToken = default)
        => ValueTask.CompletedTask;
}
```

4. 新增测试：

```csharp
[Fact]
public void Open_quarantine_page_clears_selected_module_and_loads()
{
    var modules = new[] { CreateRuntime("com.bawindowstools.cleaner", "清理") };
    var service = new StubQuarantineService();
    var quarantinePage = CreateQuarantinePage(service);
    var viewModel = new MainWindowViewModel(
        modules, new StubPlatform(), "完整版", new StubPageFactory(), CreateAboutPage(), quarantinePage);

    viewModel.OpenQuarantinePageCommand.Execute(null);

    Assert.Null(viewModel.SelectedModule);
    Assert.Same(quarantinePage, viewModel.CurrentPage);
    Assert.True(viewModel.IsQuarantineOpen);
    Assert.Equal(1, service.ListCallCount);
}

[Fact]
public void Selecting_module_closes_quarantine_flag()
{
    var modules = new[] { CreateRuntime("com.bawindowstools.cleaner", "清理") };
    var viewModel = new MainWindowViewModel(
        modules, new StubPlatform(), "完整版", new StubPageFactory(), CreateAboutPage(), CreateQuarantinePage());
    viewModel.OpenQuarantinePageCommand.Execute(null);
    Assert.True(viewModel.IsQuarantineOpen);

    viewModel.SelectedModule = viewModel.Modules[0];

    Assert.False(viewModel.IsQuarantineOpen);
}

[Fact]
public void Open_about_page_clears_quarantine_flag()
{
    var modules = new[] { CreateRuntime("com.bawindowstools.cleaner", "清理") };
    var viewModel = new MainWindowViewModel(
        modules, new StubPlatform(), "完整版", new StubPageFactory(), CreateAboutPage(), CreateQuarantinePage());
    viewModel.OpenQuarantinePageCommand.Execute(null);

    viewModel.OpenAboutPageCommand.Execute(null);

    Assert.False(viewModel.IsQuarantineOpen);
    Assert.Null(viewModel.SelectedModule);
}
```

- [ ] **Step 2: 运行测试确认失败**

Run: `bash -lc 'source scripts/env.sh && dotnet test tests/BAWindowsTools.UI.Tests --no-restore'`
Expected: 编译失败，构造函数参数数量不匹配 / `OpenQuarantinePageCommand` 不存在。

- [ ] **Step 3: 实现导航**

修改 `MainWindowViewModel.cs`：

- 字段 `private readonly QuarantinePageViewModel _quarantinePage;`；构造函数末尾加 `QuarantinePageViewModel quarantinePage` 参数并 `_quarantinePage = quarantinePage ?? throw new ArgumentNullException(nameof(quarantinePage));`。
- 在构造函数中 `OpenQuarantinePageCommand = new RelayCommand(OpenQuarantinePage);`，属性 `public IRelayCommand OpenQuarantinePageCommand { get; }`。
- 实现：

```csharp
public bool IsQuarantineOpen => ReferenceEquals(CurrentPage, _quarantinePage);

private void OpenQuarantinePage()
{
    SelectedModule = null;
    CurrentPage = _quarantinePage;
    _ = _quarantinePage.LoadAsync();
}

partial void OnCurrentPageChanged(object? value)
{
    OnPropertyChanged(nameof(IsQuarantineOpen));
}
```

（`using CommunityToolkit.Mvvm.Input;` 已有；无需新增其他 using。）

- [ ] **Step 4: 运行测试确认通过**

Run: `bash -lc 'source scripts/env.sh && dotnet test tests/BAWindowsTools.UI.Tests --no-restore'`
Expected: 全部通过。

- [ ] **Step 5: 构建**

Run: `bash -lc 'source scripts/env.sh && dotnet build'`
Expected: 0 警告 0 错误。若单独执行本任务（Task 6 尚未做），在 `App.axaml.cs` 补上 `var quarantinePreferences = new QuarantinePreferences(settingsFactory.Create("app.quarantine"));` 与 `var quarantinePage = new QuarantinePageViewModel(quarantine, quarantinePreferences);`，并把它作为第 6 个参数传入 `MainWindowViewModel`，使应用仍可编译；视图模板与启动清理由 Task 6 完成。

---

### Task 6: 隔离区视图、侧栏入口、样式与应用接线

**Files:**
- Create: `src/BAWindowsTools.App/Views/QuarantineView.axaml`
- Create: `src/BAWindowsTools.App/Views/QuarantineView.axaml.cs`
- Modify: `src/BAWindowsTools.App/App.axaml`
- Modify: `src/BAWindowsTools.App/MainWindow.axaml`
- Modify: `src/BAWindowsTools.App/Styles/Controls.axaml`
- Modify: `src/BAWindowsTools.App/App.axaml.cs`

**Interfaces:**
- Consumes: `QuarantinePageViewModel` 全部公开成员（Task 4）、`MainWindowViewModel.IsQuarantineOpen` / `OpenQuarantinePageCommand`（Task 5）、`AppIcon.Archive`（Task 3）、`QuarantinePreferences`（Task 2）。
- Produces: 可导航的隔离区页面；启动后台过期清理。

- [ ] **Step 1: 创建 QuarantineView.axaml 与代码隐藏**

`QuarantineView.axaml` 根元素为 `Grid Margin="32,28,32,36" RowDefinitions="Auto,Auto,Auto,*" RowSpacing="16"`，`x:DataType="vm:QuarantinePageViewModel"`、`xmlns:icons="using:BAWindowsTools.App.Icons"`、`x:Class="BAWindowsTools.App.Views.QuarantineView"`：

- 第 0 行页头：`TextBlock Text="QUARANTINE · 隔离区" Classes="eyebrow"`、`TextBlock Text="隔离区" Classes="page-title"`、`TextBlock Text="清理或合并移入的文件暂存在这里，可恢复到原位置。文件在永久删除或过期清理前仍占用磁盘空间。" Classes="page-subtitle" MaxWidth="720" HorizontalAlignment="Left"`。
- 第 1 行工具条 `Border Classes="card"`：
  - 顶行 `Grid ColumnDefinitions="*,Auto" ColumnSpacing="16"`：左侧按钮组 `StackPanel Orientation="Horizontal" Spacing="8"`：
    - 刷新：`Button Classes="secondary" Command="{Binding RefreshCommand}"`，内含 `Path Data="{x:Static icons:AppIcons.Refresh}"`（15×15，Stroke `{DynamicResource TextSecondaryBrush}`，StrokeThickness 1.8，Round）+ `TextBlock Text="刷新"`；
    - 清理过期项：`Button Classes="secondary" Command="{Binding RequestPurgeExpiredCommand}"`，图标 `Trash`，Stroke `{DynamicResource DangerTextBrush}`，文字「清理过期项」；
    - 清空全部：`Button Classes="danger" Command="{Binding RequestClearAllCommand}"`，图标 `Trash`，Stroke `{DynamicResource DangerTextBrush}`，文字「清空全部」。
    右侧指标 `StackPanel Spacing="1" HorizontalAlignment="Right"`：`TextBlock Text="{Binding SummaryText}" Classes="metric"` + `TextBlock Text="已隔离（未释放空间）" Classes="metric-label"`。
  - 保留期行 `StackPanel Orientation="Horizontal" Spacing="8"`：`TextBlock Text="保留期限" Classes="muted" VerticalAlignment="Center"` + `ComboBox ItemsSource="{Binding RetentionOptions}" SelectedItem="{Binding SelectedRetention, Mode=TwoWay}" MinWidth="96"`（`ItemTemplate` 显示 `QuarantineRetentionOption.Label`，`DataTemplate x:DataType="vm:QuarantineRetentionOption"`）+ `TextBlock Text="{Binding RetentionHintText}" Classes="muted" VerticalAlignment="Center"`。
  - 状态行：`Ellipse Width="6" Height="6" Fill="{DynamicResource AccentBrush}" IsVisible="{Binding !IsBusy}"` + `TextBlock Text="{Binding StatusText}" Classes="status"`。
- 第 2 行确认栏：`Border Classes="card tight" IsVisible="{Binding HasPendingConfirmation}" Background="{DynamicResource DangerSoftBrush}" BorderBrush="{DynamicResource DangerBorderBrush}"`，内含 `Grid ColumnDefinitions="*,Auto" ColumnSpacing="12"`：左 `TextBlock Text="{Binding ConfirmationText}" Foreground="{DynamicResource DangerTextBrush}" TextWrapping="Wrap" VerticalAlignment="Center"`；右 `Button Content="确认永久删除" Classes="danger sm" Command="{Binding ConfirmCommand}"` + `Button Content="取消" Classes="ghost sm" Command="{Binding CancelConfirmCommand}"`。
- 第 3 行（`*`）：
  - 列表：外层 `Border Classes="list-card" IsVisible="{Binding HasItems}"`，内含 `ListBox Classes="groups" ItemsSource="{Binding Items}" Background="Transparent" BorderThickness="0" Padding="0" ScrollViewer.HorizontalScrollBarVisibility="Disabled"`，`ItemsPanel` 为 `VirtualizingStackPanel`；**不要**在 Grid 外再包 `ScrollViewer`（否则虚拟化失效）。`ItemTemplate`（`x:DataType="vm:QuarantineItemViewModel"`）为 `Border Classes="list-row"`，内含 `StackPanel Spacing="8"`：
    - 顶行 `Grid ColumnDefinitions="*,Auto" ColumnSpacing="16"`：左侧 `StackPanel Spacing="3"`：文件名行（`TextBlock Text="{Binding FileName}" FontSize="13" FontWeight="SemiBold" Foreground="{DynamicResource TextPrimaryBrush}" TextTrimming="CharacterEllipsis"` + `Border Classes="chip accent"` 内 `TextBlock Text="{Binding SourceModuleText}" Classes="chip-text accent"`）；原路径 `TextBlock Text="{Binding OriginalPath}" Classes="path" TextTrimming="CharacterEllipsis"`。右侧 `StackPanel HorizontalAlignment="Right" Spacing="3"`：`TextBlock Text="{Binding SizeText}" FontSize="12" FontWeight="SemiBold" Foreground="{DynamicResource TextPrimaryBrush}" HorizontalAlignment="Right"` + `TextBlock Text="{Binding QuarantinedAtLocalText}" Classes="muted" FontSize="11" HorizontalAlignment="Right"`。
    - 操作行（右对齐 `StackPanel Orientation="Horizontal" Spacing="8" HorizontalAlignment="Right"`）：
      - 正常操作 `StackPanel IsVisible="{Binding !HasRestoreConflict}"`：恢复 `Button Classes="secondary sm" Command="{Binding $parent[UserControl].DataContext.RestoreCommand}" CommandParameter="{Binding}"`（图标 `Undo`，Stroke `{DynamicResource AccentTextBrush}`）；永久删除 `Button Classes="danger sm" Command="{Binding $parent[UserControl].DataContext.RequestDeleteCommand}" CommandParameter="{Binding}"`（图标 `Trash`，Stroke `{DynamicResource DangerTextBrush}`）。
      - 冲突操作 `StackPanel IsVisible="{Binding HasRestoreConflict}"`：`TextBlock Text="目标位置已有同名文件" FontSize="11" Foreground="{DynamicResource WarningTextBrush}" VerticalAlignment="Center"` + `Button Classes="primary sm" Content="恢复并重命名" Command="{Binding $parent[UserControl].DataContext.RestoreWithRenameCommand}" CommandParameter="{Binding}"` + `Button Classes="ghost sm" Content="放弃" Command="{Binding $parent[UserControl].DataContext.DismissRestoreConflictCommand}" CommandParameter="{Binding}"`。
  - 空状态：`Border Classes="card" IsVisible="{Binding ShowEmptyState}" VerticalAlignment="Top"`，居中 `StackPanel Spacing="10" Margin="0,14"`：40×40 `Border CornerRadius="8" Background="{DynamicResource AccentSoftBrush}"` 内 `Path Data="{x:Static icons:AppIcons.Archive}"`（20×20，Stroke `{DynamicResource AccentTextBrush}`，1.6，Round）+ `TextBlock Text="隔离区是空的" Classes="empty-title"` + `TextBlock Text="清理或文件合并移入的文件会出现在这里，可随时恢复。" Classes="muted" TextWrapping="Wrap" TextAlignment="Center" MaxWidth="360"`。

`QuarantineView.axaml.cs`：

```csharp
using Avalonia.Controls;

namespace BAWindowsTools.App.Views;

public partial class QuarantineView : UserControl
{
    public QuarantineView()
    {
        InitializeComponent();
    }
}
```

- [ ] **Step 2: 注册模板、侧栏入口与样式**

`App.axaml` 的 `Application.DataTemplates` 中加：

```xml
<DataTemplate DataType="vm:QuarantinePageViewModel">
    <views:QuarantineView />
</DataTemplate>
```

`MainWindow.axaml`：

- 根元素加 `xmlns:icons="using:BAWindowsTools.App.Icons"`。
- 在底部 `StackPanel DockPanel.Dock="Bottom"` 内、软件更新 `Border` 之前加导航按钮：

```xml
<Button Classes="nav-entry"
        Classes.active="{Binding IsQuarantineOpen}"
        Command="{Binding OpenQuarantinePageCommand}"
        HorizontalAlignment="Stretch">
    <Grid ColumnDefinitions="18,*" ColumnSpacing="10">
        <Path Data="{x:Static icons:AppIcons.Archive}"
              Classes="nav-entry-icon"
              Width="18"
              Height="18"
              Stretch="Uniform"
              StrokeLineCap="Round"
              StrokeJoin="Round"
              HorizontalAlignment="Center"
              VerticalAlignment="Center" />
        <StackPanel Grid.Column="1" VerticalAlignment="Center" Spacing="1">
            <TextBlock Text="隔离区"
                       FontSize="12.5"
                       FontWeight="SemiBold"
                       Foreground="{DynamicResource SidebarTextBrush}" />
            <TextBlock Text="查看与恢复已隔离文件"
                       FontSize="10"
                       Foreground="{DynamicResource SidebarMutedBrush}"
                       TextTrimming="CharacterEllipsis" />
        </StackPanel>
    </Grid>
</Button>
```

`Controls.axaml` 在 `Button.sidebar` 相关样式附近新增：

```xml
<Style Selector="Button.nav-entry">
  <Setter Property="Background" Value="Transparent" />
  <Setter Property="Foreground" Value="{DynamicResource SidebarTextBrush}" />
  <Setter Property="BorderBrush" Value="Transparent" />
  <Setter Property="BorderThickness" Value="3,0,0,0" />
  <Setter Property="CornerRadius" Value="6" />
  <Setter Property="Padding" Value="10,9" />
  <Setter Property="Margin" Value="0,2" />
  <Setter Property="Height" Value="NaN" />
  <Setter Property="MinHeight" Value="0" />
  <Setter Property="HorizontalContentAlignment" Value="Stretch" />
  <Setter Property="VerticalContentAlignment" Value="Center" />
</Style>
<Style Selector="Button.nav-entry /template/ ContentPresenter#PART_ContentPresenter">
  <Setter Property="Background" Value="Transparent" />
  <Setter Property="BorderThickness" Value="3,0,0,0" />
  <Setter Property="BorderBrush" Value="Transparent" />
  <Setter Property="CornerRadius" Value="6" />
  <Setter Property="Transitions">
    <Transitions>
      <BrushTransition Property="Background" Duration="0:0:0.15" />
      <BrushTransition Property="BorderBrush" Duration="0:0:0.15" />
    </Transitions>
  </Setter>
</Style>
<Style Selector="Button.nav-entry:pointerover /template/ ContentPresenter#PART_ContentPresenter">
  <Setter Property="Background" Value="{DynamicResource SidebarHoverBrush}" />
</Style>
<Style Selector="Button.nav-entry.active /template/ ContentPresenter#PART_ContentPresenter">
  <Setter Property="Background" Value="{DynamicResource SidebarSelectedBrush}" />
  <Setter Property="BorderBrush" Value="{DynamicResource AccentBrush}" />
  <Setter Property="BoxShadow" Value="inset 0 1 0 0 #59FFFFFF" />
</Style>

<Style Selector="Path.nav-entry-icon">
  <Setter Property="Stroke" Value="{DynamicResource SidebarMutedBrush}" />
  <Setter Property="StrokeThickness" Value="1.6" />
</Style>
<Style Selector="Button.nav-entry.active Path.nav-entry-icon">
  <Setter Property="Stroke" Value="{DynamicResource AccentBrush}" />
</Style>
```

- [ ] **Step 3: 应用接线与启动清理**

`App.axaml.cs`：

- `using BAWindowsTools.Core.Quarantine;` 已有；确认 `BAWindowsTools.Sdk` using 已有（已有）。
- 在 `settingsFactory` 之后创建：

```csharp
var quarantinePreferences = new QuarantinePreferences(settingsFactory.Create("app.quarantine"));
```

- 在 `diskPage` 之后创建 `var quarantinePage = new QuarantinePageViewModel(quarantine, quarantinePreferences);`
- `MainWindowViewModel` 构造传入 `aboutPage, quarantinePage`。
- 在 `desktop.MainWindow.Activate();` 之后（以及已有的两个 `_ = ...` 初始化附近）启动后台清理：

```csharp
_ = PurgeExpiredQuarantineAsync(
    quarantine,
    quarantinePreferences,
    loggerFactory.Create("app.quarantine"));
```

并添加私有方法：

```csharp
private static async Task PurgeExpiredQuarantineAsync(
    IQuarantineService quarantine,
    QuarantinePreferences preferences,
    IModuleLogger logger)
{
    try
    {
        var days = await preferences.GetRetentionDaysAsync().ConfigureAwait(false);
        var purged = await quarantine.PurgeAsync(DateTimeOffset.UtcNow.AddDays(-days)).ConfigureAwait(false);
        if (purged > 0)
        {
            logger.Info($"Purged {purged} expired quarantine item(s) (retention {days} days).");
        }
    }
    catch (Exception exception)
    {
        logger.Warn($"Quarantine startup purge failed: {exception.Message}");
    }
}
```

- 若 Task 5 已加过最小编译修补，确保此处是最终版本（含 `quarantinePreferences` 变量复用，不重复创建）。

- [ ] **Step 4: 构建与 UI 测试**

Run: `bash -lc 'source scripts/env.sh && dotnet build'`
Expected: 0 警告 0 错误。

Run: `bash -lc 'source scripts/env.sh && dotnet test tests/BAWindowsTools.UI.Tests --no-restore'`
Expected: 全部通过。

---

### Task 7: 文档与变更记录

**Files:**
- Modify: `README.md`
- Modify: `docs/install.md`
- Modify: `CHANGELOG.md`

- [ ] **Step 1: 更新 README.md**

「当前状态」中把：

- `隔离区 Core 能力（移动/恢复/冲突检测/过期清理；应用内管理 UI 尚未提供）`

改为：

- `隔离区：查看已隔离项目、恢复到原位置（冲突时「恢复并重命名」）、二次确认的单个永久删除/清理过期项/清空全部；保留期可配置（默认 30 天），启动时自动清理过期项`

并在文件管理/清理条目附近保持现有描述不变。

- [ ] **Step 2: 更新 docs/install.md**

- 第 69 行附近：保留隔离区位置说明与「同卷移动不立即释放空间」说明，把「当前版本界面只显示“已隔离”，暂不提供应用内恢复、导出或永久删除隔离区文件的界面」改为说明应用内「隔离区」页可查看、恢复（含恢复并重命名）与永久删除，且默认保留 30 天（可在页面改为 7/14/30/60/90 天），过期项在应用启动时自动永久删除或点击「清理过期项」立即清理；永久删除与清空全部需二次确认。
- 第 90 行「当前版本没有应用内隔离区管理界面…」一条：改为提示若隔离区数据损坏或需绕过应用处理，仍可从 `%LOCALAPPDATA%\BAWindowsTools\quarantine` 手动复制文件；保留其他条目与后续注意事项。

- [ ] **Step 3: 更新 CHANGELOG.md**

在 `## [未发布]` 的 `### 新增` 中追加：

- 新增「隔离区」管理页：列出已隔离文件（原路径、大小、隔离时间、来源模块与总占用），支持恢复到原位置、冲突时「恢复并重命名」、二次确认的单个永久删除、清理过期项与清空全部。
- 隔离区保留期可配置（默认 30 天，可选 7 / 14 / 30 / 60 / 90 天），应用启动时自动清理过期项目。

- [ ] **Step 4: 检查文案一致性**

Run: `bash -lc 'grep -n "隔离区" README.md docs/install.md CHANGELOG.md'`
Expected: 不再出现「尚未提供」「没有应用内隔离区管理界面」「只显示“已隔离”」等过时说法。

---

### Task 8: 全量验证与冒烟

**Files:** 无（只读验证与临时测试数据）。

- [ ] **Step 1: 全量构建与测试**

Run: `bash -lc 'source scripts/env.sh && dotnet build'`
Expected: 0 警告 0 错误。

Run: `bash -lc 'source scripts/env.sh && dotnet test'`
Expected: 全部通过（0 失败），记录通过总数。

- [ ] **Step 2: Store 渠道构建**

Run: `bash -lc 'source scripts/env.sh && dotnet build src/BAWindowsTools.App/BAWindowsTools.App.csproj -p:Channel=Store'`
Expected: 0 错误。

- [ ] **Step 3: macOS 启动冒烟（含启动自动清理验证）**

1. 先查看 `~/Library/Application Support/BAWindowsTools/quarantine` 是否已有内容；记录现有目录列表，不触碰已有项目。
2. 用脚本创建两个临时测试项目（只记录新目录名，结束后只删除这两个目录）：
   - 新鲜项 `fresh`：文件内容 "fresh"，manifest `QuarantinedAtUtc` 为当前时间（ISO 8601，如 `2026-12-23T10:00:00+00:00`），`ModuleId` `com.bawindowstools.cleaner`，`OriginalPath` 指向一个不存在的临时路径。
   - 过期项 `expired`：`QuarantinedAtUtc` 为 40 天前（超过默认保留期 30 天）。
   manifest 字段名与 `QuarantineItem` JSON 一致：`Id`、`OriginalPath`、`QuarantinedPath`、`ModuleId`、`SizeBytes`、`QuarantinedAtUtc`；每个项目目录名为 32 位十六进制 Id。
3. 后台启动应用并捕获输出：`bash -lc 'source scripts/env.sh && dotnet run --project src/BAWindowsTools.App -c Debug'`（运行约 8–10 秒后结束进程）。
4. 检查：输出中无 XAML/绑定异常日志；进程存活；`expired` 项目目录在启动后已被删除，`fresh` 项目仍在；`~/Library/Application Support/BAWindowsTools/logs/app.quarantine.log` 中出现 `Purged 1 expired quarantine item(s) (retention 30 days).`。
5. 清理：删除本次创建的 `fresh` 项目目录；若 `app.quarantine.log` 是本次新建且仅含测试行则删除；不触碰其他既有数据。

- [ ] **Step 4: 汇报**

输出改动文件列表、测试数量与结果、Store 构建结果、冒烟结论与未覆盖的视觉风险（页面实际点击交互未自动化，仅由单元测试覆盖 ViewModel 行为；视觉布局建议在 Windows 完整版手动脉冲验收）。
