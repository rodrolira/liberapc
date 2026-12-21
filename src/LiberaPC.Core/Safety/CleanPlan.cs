namespace LiberaPC.Core.Safety;

public sealed class CleanItem
{
    public string Path { get; }
    public bool IsDirectory { get; }
    public long Size { get; }
    internal long DiskSize { get; }
    internal uint LinkCount { get; }
    internal FileId Id { get; }
    internal DateTime LastWriteUtc { get; }

    internal CleanItem(string path, FileHandle file)
    {
        Path = path;
        IsDirectory = file.IsDirectory;
        Size = file.IsDirectory ? 0 : file.Size;
        DiskSize = file.IsDirectory ? 0 : file.DiskSize;
        LinkCount = file.LinkCount;
        Id = file.Id;
        LastWriteUtc = file.LastWriteUtc;
    }

    /// <summary>
    /// Un archivo con enlaces duros solo libera espacio si se borran todos sus nombres.
    /// </summary>
    internal static long BytesFreedBy(IEnumerable<CleanItem> items) =>
        items.Where(i => !i.IsDirectory)
            .GroupBy(i => i.Id)
            .Where(names => names.Count() >= names.First().LinkCount)
            .Sum(names => names.First().DiskSize);
}

public sealed record SkippedItem(string Path, string Reason);

/// <summary>Resumen previo al borrado. Solo <see cref="SafeCleaner.Analyze"/> puede crearlo.</summary>
public sealed class CleanPlan
{
    public IReadOnlyList<CleanItem> Items { get; }
    public IReadOnlyList<SkippedItem> Skipped { get; }
    public long EstimatedBytes { get; }

    internal CleanPlan(IReadOnlyList<CleanItem> items, IReadOnlyList<SkippedItem> skipped)
    {
        Items = items;
        Skipped = skipped;
        EstimatedBytes = CleanItem.BytesFreedBy(items);
    }
}

/// <param name="Processed">Lo borrado o, en simulación, lo que se habría borrado.</param>
public sealed record CleanReport(
    bool Simulated,
    bool Cancelled,
    IReadOnlyList<CleanItem> Processed,
    IReadOnlyList<SkippedItem> Skipped,
    long FreedBytes);
