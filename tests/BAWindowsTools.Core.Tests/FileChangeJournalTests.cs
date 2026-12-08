using BAWindowsTools.Core.ChangeJournal;
using BAWindowsTools.Sdk;

namespace BAWindowsTools.Core.Tests;

public sealed class FileChangeJournalTests
{
    [Fact]
    public async Task Record_persists_and_is_visible_after_reload()
    {
        var directory = CreateTempDirectory();
        try
        {
            var path = Path.Combine(directory, "journal.jsonl");
            var journal = new FileChangeJournal(path);
            var record = CreateRecord();

            await journal.RecordAsync(record);

            var reloaded = new FileChangeJournal(path);
            var records = await reloaded.ListAsync();

            var stored = Assert.Single(records);
            Assert.Equal(record.Id, stored.Id);
            Assert.Equal(record.ModuleId, stored.ModuleId);
            Assert.Equal(record.Action, stored.Action);
            Assert.Equal(record.Target, stored.Target);
            Assert.Equal(record.UndoKind, stored.UndoKind);
            Assert.Equal(ChangeStatus.Applied, stored.Status);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Undo_invokes_handler_and_marks_record_undone()
    {
        var directory = CreateTempDirectory();
        try
        {
            var path = Path.Combine(directory, "journal.jsonl");
            var journal = new FileChangeJournal(path);
            var record = CreateRecord(undoKind: "test.undo");
            await journal.RecordAsync(record);

            var invoked = false;
            journal.RegisterUndoHandler("test.undo", (_, _) =>
            {
                invoked = true;
                return ValueTask.CompletedTask;
            });

            var undone = await journal.UndoAsync(record.Id);

            Assert.True(undone);
            Assert.True(invoked);

            var reloaded = new FileChangeJournal(path);
            var stored = Assert.Single(await reloaded.ListAsync());
            Assert.Equal(ChangeStatus.Undone, stored.Status);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Undo_without_handler_throws()
    {
        var directory = CreateTempDirectory();
        try
        {
            var journal = new FileChangeJournal(Path.Combine(directory, "journal.jsonl"));
            var record = CreateRecord(undoKind: "missing.handler");
            await journal.RecordAsync(record);

            await Assert.ThrowsAsync<InvalidOperationException>(
                async () => await journal.UndoAsync(record.Id));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Undo_unknown_id_returns_false()
    {
        var directory = CreateTempDirectory();
        try
        {
            var journal = new FileChangeJournal(Path.Combine(directory, "journal.jsonl"));

            var undone = await journal.UndoAsync(Guid.NewGuid());

            Assert.False(undone);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static ChangeRecord CreateRecord(string undoKind = "test.undo")
    {
        return new ChangeRecord
        {
            ModuleId = "com.bawindowstools.cleaner",
            Action = "delete",
            Target = @"C:\Temp\example.tmp",
            UndoKind = undoKind,
            UndoPayload = """{"path":"C:\\Temp\\example.tmp"}"""
        };
    }

    private static string CreateTempDirectory()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            "bawt-change-journal-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }
}
