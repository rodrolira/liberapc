using System.Collections.Concurrent;
using System.ComponentModel;
using System.IO.Enumeration;
using LiberaPC.Core.Safety;

namespace LiberaPC.Core.Scanning;

public sealed record LargeFile(string Path, long Size, DateTime ModifiedUtc, RiskLevel Risk, string Explanation);

/// <summary>Busca los archivos más grandes. Solo lee; LiberaPC no los borra.</summary>
public static class LargeFileScanner
{
    private const int ReportEvery = 5000;
    /// <summary>Margen para sustituir archivos dispersos o repetidos por enlaces duros.</summary>
    private const int CandidatesPerResult = 4;
    private const FileAttributes RecallOnDataAccess = (FileAttributes)0x400000;

    public static IReadOnlyList<string> FixedDrives() => DriveInfo.GetDrives()
        .Where(d => d.DriveType == DriveType.Fixed && d.IsReady).Select(d => d.RootDirectory.FullName).ToList();

    public static Task<IReadOnlyList<LargeFile>> FindAsync(IReadOnlyList<string> roots, int count,
        IReadOnlyList<ScanTarget> targets, IProgress<long>? progress, CancellationToken cancel) => Task.Run(() =>
        {
            List<string> found = Largest(roots, count * CandidatesPerResult, progress, cancel);
            var classifier = new LargeFileClassifier(targets);
            var seenIds = new HashSet<FileId>();
            var files = new List<LargeFile>();
            foreach (string path in found)
            {
                if (Measure(path, seenIds) is not { } measured) continue;
                (RiskLevel risk, string explanation) = classifier.Classify(path);
                files.Add(new LargeFile(path, measured.Size, measured.ModifiedUtc, risk, explanation));
            }
            return (IReadOnlyList<LargeFile>)files.OrderByDescending(f => f.Size).Take(count).ToList();
        }, cancel);

    /// <summary>Recorre nivel a nivel, sin seguir enlaces y saltando las carpetas que no puede leer.</summary>
    private static List<string> Largest(IReadOnlyList<string> roots, int count, IProgress<long>? progress, CancellationToken cancel)
    {
        var best = new PriorityQueue<string, long>();
        long seen = 0, smallest = -1;
        var options = new ParallelOptions { CancellationToken = cancel, MaxDegreeOfParallelism = DiskMeasurer.Threads };
        IReadOnlyCollection<string> level = roots;
        while (level.Count > 0)
        {
            var next = new ConcurrentBag<string>();
            Parallel.ForEach(level, options, folder =>
            {
                try
                {
                    foreach ((string path, long size) in Entries(folder))
                    {
                        if (size < 0) next.Add(path);
                        else Offer(path, size);
                    }
                }
                catch (Exception e) when (DiskScanner.IsReadError(e))
                {
                    // Desapareció o no se puede leer.
                }
            });
            level = next;
        }
        return best.UnorderedItems.Select(i => i.Element).ToList();

        void Offer(string path, long size)
        {
            long total = Interlocked.Increment(ref seen);
            if (total % ReportEvery == 0) progress?.Report(total);
            if ((total & 1023) == 0) cancel.ThrowIfCancellationRequested();
            if (size <= Interlocked.Read(ref smallest)) return;
            lock (best)
            {
                best.Enqueue(path, size);
                if (best.Count <= count) return;
                best.Dequeue();
                best.TryPeek(out _, out long limit);
                Interlocked.Exchange(ref smallest, limit);
            }
        }
    }

    /// <summary>Contenido directo de una carpeta. Las subcarpetas llevan tamaño -1 y lo que no ocupa disco, 0.</summary>
    private static FileSystemEnumerable<(string Path, long Size)> Entries(string folder) => new(folder,
        (ref FileSystemEntry entry) => (entry.ToFullPath(), entry.IsDirectory ? -1 : IsCloudOnly(ref entry) ? 0 : entry.Length),
        new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = true })
    {
        ShouldIncludePredicate = (ref FileSystemEntry entry) => !entry.Attributes.HasFlag(FileAttributes.ReparsePoint),
    };

    private static bool IsCloudOnly(ref FileSystemEntry entry) => (entry.Attributes & (FileAttributes.Offline | RecallOnDataAccess)) != 0;

    private static (long Size, DateTime ModifiedUtc)? Measure(string path, HashSet<FileId> seenIds)
    {
        try
        {
            using FileHandle file = FileHandle.OpenToInspect(path);
            return !file.IsLink && seenIds.Add(file.Id) ? (file.DiskSize, file.LastWriteUtc) : null;
        }
        catch (Win32Exception)
        {
            // Archivos del sistema como pagefile.sys no se dejan abrir, pero su tamaño es público.
            var info = new FileInfo(path);
            return info.Exists ? (info.Length, info.LastWriteTimeUtc) : null;
        }
    }
}
