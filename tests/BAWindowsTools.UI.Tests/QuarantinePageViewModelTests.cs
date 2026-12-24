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
        service.Items.Add(newer);
        service.Items.Add(older);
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
    public async Task Load_failure_shows_error_without_empty_state()
    {
        var service = new FakeQuarantineService { ListException = new IOException("disk gone") };
        var viewModel = CreatePage(service);

        await viewModel.LoadAsync();

        Assert.Empty(viewModel.Items);
        Assert.True(viewModel.HasLoadError);
        Assert.False(viewModel.ShowEmptyState);
        Assert.StartsWith("读取隔离区失败：", viewModel.StatusText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Load_failure_after_success_clears_items_and_sets_error_state()
    {
        var service = new FakeQuarantineService();
        service.Items.Add(CreateItem("com.bawindowstools.cleaner", Path.Combine("temp", "cache.dat"), 1024, DateTimeOffset.UtcNow));
        var viewModel = CreatePage(service);
        await viewModel.LoadAsync();
        Assert.Single(viewModel.Items);

        service.ListException = new IOException("disk gone");
        await viewModel.LoadAsync();

        Assert.Empty(viewModel.Items);
        Assert.False(viewModel.HasItems);
        Assert.True(viewModel.HasLoadError);
        Assert.False(viewModel.ShowEmptyState);
        Assert.StartsWith("读取隔离区失败：", viewModel.StatusText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Successful_load_clears_previous_error()
    {
        var service = new FakeQuarantineService { ListException = new IOException("disk gone") };
        var viewModel = CreatePage(service);
        await viewModel.LoadAsync();
        Assert.True(viewModel.HasLoadError);

        service.ListException = null;
        await viewModel.LoadAsync();

        Assert.False(viewModel.HasLoadError);
        Assert.True(viewModel.ShowEmptyState);
        Assert.Equal("隔离区为空。", viewModel.StatusText);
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

        Assert.Equal(2, service.ListCallCount);
        Assert.Single(viewModel.Items);
        Assert.False(viewModel.Items[0].HasRestoreConflict);
        Assert.StartsWith("恢复失败：", viewModel.StatusText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Restore_with_rename_failure_reloads_and_reports_error()
    {
        var service = new FakeQuarantineService();
        var item = CreateItem("com.bawindowstools.cleaner", Path.Combine("temp", "cache.dat"), 1024, DateTimeOffset.UtcNow);
        service.Items.Add(item);
        service.RestoreWithRenameException = new IOException("access denied");
        var viewModel = CreatePage(service);
        await viewModel.LoadAsync();
        Assert.Equal(1, service.ListCallCount);

        await viewModel.RestoreWithRenameCommand.ExecuteAsync(viewModel.Items[0]);

        Assert.Equal(2, service.ListCallCount);
        Assert.Single(viewModel.Items);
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
    public async Task Restore_conflict_clears_previous_row_conflict_flag()
    {
        var service = new FakeQuarantineService();
        var first = CreateItem("com.bawindowstools.cleaner", Path.Combine("temp", "a.dat"), 1024, DateTimeOffset.UtcNow.AddMinutes(-1));
        var second = CreateItem("com.bawindowstools.files", Path.Combine("photos", "b.jpg"), 2048, DateTimeOffset.UtcNow);
        service.Items.Add(first);
        service.Items.Add(second);
        service.RestoreException = new QuarantineRestoreConflictException("target exists");
        var viewModel = CreatePage(service);
        await viewModel.LoadAsync();
        var firstRow = viewModel.Items.Single(row => row.Id == first.Id);
        var secondRow = viewModel.Items.Single(row => row.Id == second.Id);

        await viewModel.RestoreCommand.ExecuteAsync(firstRow);
        Assert.True(firstRow.HasRestoreConflict);

        await viewModel.RestoreCommand.ExecuteAsync(secondRow);
        Assert.False(firstRow.HasRestoreConflict);
        Assert.True(secondRow.HasRestoreConflict);
    }

    [Fact]
    public async Task Restore_sets_busy_and_disables_commands_while_running()
    {
        var service = new FakeQuarantineService();
        service.Items.Add(CreateItem("com.bawindowstools.cleaner", Path.Combine("temp", "cache.dat"), 1024, DateTimeOffset.UtcNow));
        var viewModel = CreatePage(service);
        await viewModel.LoadAsync();
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        service.RestoreGate = gate;

        var restoreTask = viewModel.RestoreCommand.ExecuteAsync(viewModel.Items[0]);

        Assert.True(viewModel.IsBusy);
        Assert.False(viewModel.RefreshCommand.CanExecute(null));
        Assert.False(viewModel.RequestClearAllCommand.CanExecute(null));
        Assert.False(viewModel.RestoreCommand.CanExecute(viewModel.Items[0]));

        gate.SetResult();
        await restoreTask;

        Assert.False(viewModel.IsBusy);
        Assert.Empty(viewModel.Items);
        Assert.True(viewModel.RefreshCommand.CanExecute(null));
    }

    [Fact]
    public async Task Restore_with_rename_sets_busy_while_running()
    {
        var service = new FakeQuarantineService();
        service.Items.Add(CreateItem("com.bawindowstools.cleaner", Path.Combine("temp", "cache.dat"), 1024, DateTimeOffset.UtcNow));
        var viewModel = CreatePage(service);
        await viewModel.LoadAsync();
        viewModel.Items[0].HasRestoreConflict = true;
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        service.RestoreGate = gate;

        var restoreTask = viewModel.RestoreWithRenameCommand.ExecuteAsync(viewModel.Items[0]);

        Assert.True(viewModel.IsBusy);
        Assert.False(viewModel.RefreshCommand.CanExecute(null));

        gate.SetResult();
        await restoreTask;

        Assert.False(viewModel.IsBusy);
        Assert.Empty(viewModel.Items);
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

        Assert.Equal(2, service.ListCallCount);
        Assert.Single(viewModel.Items);
        Assert.StartsWith("永久删除失败：", viewModel.StatusText, StringComparison.Ordinal);
        Assert.False(viewModel.HasPendingConfirmation);
    }

    [Fact]
    public async Task Confirm_purge_failure_reports_error_and_clears_confirmation()
    {
        var service = new FakeQuarantineService();
        service.Items.Add(CreateItem("com.bawindowstools.cleaner", Path.Combine("temp", "cache.dat"), 1024, DateTimeOffset.UtcNow));
        var viewModel = CreatePage(service);
        await viewModel.LoadAsync();
        viewModel.RequestClearAllCommand.Execute(null);
        service.PurgeException = new IOException("purge failed");

        await viewModel.ConfirmCommand.ExecuteAsync(null);

        Assert.Equal(2, service.ListCallCount);
        Assert.Single(viewModel.Items);
        Assert.StartsWith("永久删除失败：", viewModel.StatusText, StringComparison.Ordinal);
        Assert.False(viewModel.HasPendingConfirmation);
    }

    [Fact]
    public async Task Purge_success_with_reload_failure_reports_deletion_and_refresh_failure()
    {
        var service = new FakeQuarantineService();
        service.Items.Add(CreateItem("com.bawindowstools.cleaner", Path.Combine("temp", "a.dat"), 1024, DateTimeOffset.UtcNow));
        service.Items.Add(CreateItem("com.bawindowstools.files", Path.Combine("photos", "b.jpg"), 2048, DateTimeOffset.UtcNow));
        var viewModel = CreatePage(service);
        await viewModel.LoadAsync();
        viewModel.RequestClearAllCommand.Execute(null);
        service.NextListException = new IOException("refresh failed");

        await viewModel.ConfirmCommand.ExecuteAsync(null);

        Assert.Empty(service.Items);
        Assert.Equal("已永久删除 2 个项目，但刷新列表失败：refresh failed", viewModel.StatusText);
        Assert.False(viewModel.IsBusy);
        Assert.Equal(2, viewModel.Items.Count);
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
    public async Task Retention_change_recomputes_expired_items_and_command()
    {
        var service = new FakeQuarantineService();
        service.Items.Add(CreateItem(
            "com.bawindowstools.cleaner",
            Path.Combine("temp", "ten-days.dat"),
            1024,
            DateTimeOffset.UtcNow.AddDays(-10)));
        var viewModel = CreatePage(service);
        await viewModel.LoadAsync();
        Assert.False(viewModel.HasExpiredItems);
        Assert.False(viewModel.RequestPurgeExpiredCommand.CanExecute(null));

        viewModel.SelectedRetention = viewModel.RetentionOptions.Single(o => o.Days == 7);

        Assert.True(viewModel.HasExpiredItems);
        Assert.True(viewModel.RequestPurgeExpiredCommand.CanExecute(null));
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
        public Exception? NextListException { get; set; }
        public TaskCompletionSource? RestoreGate { get; set; }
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

            return AwaitRestoreAsync(id);
        }

        public ValueTask<string> RestoreAsync(Guid id, QuarantineRestoreMode mode, CancellationToken cancellationToken = default)
        {
            Restores.Add((id, mode));
            if (RestoreWithRenameException is not null)
            {
                throw RestoreWithRenameException;
            }

            return AwaitRenameAsync(id);
        }

        private async ValueTask AwaitRestoreAsync(Guid id)
        {
            if (RestoreGate is { } gate)
            {
                await gate.Task;
            }

            Items.RemoveAll(item => item.Id == id);
        }

        private async ValueTask<string> AwaitRenameAsync(Guid id)
        {
            if (RestoreGate is { } gate)
            {
                await gate.Task;
            }

            Items.RemoveAll(item => item.Id == id);
            return RenamedPath ?? $"/restored/{id:N}";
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
            if (NextListException is { } nextException)
            {
                NextListException = null;
                throw nextException;
            }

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
