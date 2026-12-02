using Microsoft.Extensions.Options;
using NickSpaghetti.Web.Configuration;
using NickSpaghetti.Web.Models;
using NickSpaghetti.Web.Models.Enums;
using NickSpaghetti.Web.Services;
using NSubstitute;
using Xunit;

namespace NickSpaghetti.Web.UnitTests;

public sealed class BackupImportStoreTests
{
    [Fact]
    public void TryTake_ReturnsPreviewOnceForMatchingOwnerAndRejectsOtherOwners()
    {
        DateTimeOffset now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);
        TimeProvider clock = CreateClock(() => now);
        BackupImportStore store = new(clock, Options.Create(new BackupImportStoreOptions()));
        BackupImportPreview preview = CreatePreview("imp-1", bodyLength: 10);

        store.Save("nick@example.com", preview);

        Assert.False(store.TryTake("other@example.com", "imp-1", out _));
        Assert.True(store.TryTake("nick@example.com", "imp-1", out BackupImportPreview? taken));
        Assert.Same(preview, taken);
        Assert.False(store.TryTake("nick@example.com", "imp-1", out _));
    }

    [Fact]
    public void TryTake_AfterTtlExpires_ReturnsFalse()
    {
        DateTimeOffset now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);
        TimeProvider clock = CreateClock(() => now);
        BackupImportStoreOptions options = new() { EntryTtl = TimeSpan.FromMinutes(5) };
        BackupImportStore store = new(clock, Options.Create(options));

        store.Save("nick@example.com", CreatePreview("imp-ttl", bodyLength: 10));

        now = now.AddMinutes(5);
        Assert.False(store.TryTake("nick@example.com", "imp-ttl", out _));
    }

    [Fact]
    public void Save_WhenMaxEntriesExceeded_EvictsOldestEntry()
    {
        DateTimeOffset now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);
        TimeProvider clock = CreateClock(() => now);
        BackupImportStoreOptions options = new() { MaxEntries = 2, MaxTotalEstimatedBytes = ByteSize.FromMegabytes(10) };
        BackupImportStore store = new(clock, Options.Create(options));

        store.Save("nick@example.com", CreatePreview("imp-1", bodyLength: 10));
        now = now.AddSeconds(10);
        store.Save("nick@example.com", CreatePreview("imp-2", bodyLength: 10));
        now = now.AddSeconds(10);
        store.Save("nick@example.com", CreatePreview("imp-3", bodyLength: 10));

        Assert.False(store.TryTake("nick@example.com", "imp-1", out _));
        Assert.True(store.TryTake("nick@example.com", "imp-2", out _));
        Assert.True(store.TryTake("nick@example.com", "imp-3", out _));
    }

    [Fact]
    public void Save_WhenByteBudgetExceeded_EvictsOldestUntilNewEntryFits()
    {
        DateTimeOffset now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);
        TimeProvider clock = CreateClock(() => now);
        BackupImportStoreOptions options = new()
        {
            MaxEntries = 5,
            PerEntryOverheadBytes = 100,
            MaxTotalEstimatedBytes = 500,
        };
        BackupImportStore store = new(clock, Options.Create(options));

        // Each preview with 100-char body + 100 overhead = 300 bytes; two exceed 500-byte budget
        store.Save("nick@example.com", CreatePreview("imp-old", bodyLength: 100));
        now = now.AddSeconds(5);
        store.Save("nick@example.com", CreatePreview("imp-new", bodyLength: 100));

        Assert.False(store.TryTake("nick@example.com", "imp-old", out _));
        Assert.True(store.TryTake("nick@example.com", "imp-new", out _));
    }

    private static TimeProvider CreateClock(Func<DateTimeOffset> getNow)
    {
        TimeProvider clock = Substitute.For<TimeProvider>();
        clock.GetUtcNow().Returns(_ => getNow());
        return clock;
    }

    private static BackupImportPreview CreatePreview(string importId, int bodyLength) =>
        new(
            importId,
            "backup.zip",
            null,
            [],
            [],
            [],
            [
                new ImportPostPreview(
                    "post-0",
                    "posts/drafts/a.md",
                    "a",
                    string.Empty,
                    string.Empty,
                    "blog",
                    new string('x', bodyLength),
                    null,
                    [],
                    ImportItemStatus.New,
                    null,
                    null,
                    false,
                    null,
                    [],
                    [],
                    []),
            ]);
}
