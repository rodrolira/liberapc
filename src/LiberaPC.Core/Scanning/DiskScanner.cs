using System.Collections.Concurrent;
using System.ComponentModel;
using System.Runtime.InteropServices;
using LiberaPC.Core.Safety;

namespace LiberaPC.Core.Scanning;

/// <summary>Analiza en segundo plano. Solo lee.</summary>
public static class DiskScanner
{
    private const int ReportEvery = 1000, TargetsAtOnce = 3;

    /// <summary>Los resultados llegan por <paramref name="progress"/> según terminan, sin orden fijo.</summary>
    public static Task ScanAsync(IReadOnlyList<ScanTarget> targets, IProgress<ScanProgress> progress,
        CancellationToken cancel) => Task.Run(() =>
        {
            long seen = 0;
            void CountFile()
            {
                long now = Interlocked.Increment(ref seen);
                if (now % ReportEvery == 0) progress.Report(new ScanProgress(now));
            }

            var options = new ParallelOptions { CancellationToken = cancel, MaxDegreeOfParallelism = TargetsAtOnce };
            Parallel.ForEach(Partitioner.Create(targets, EnumerablePartitionerOptions.NoBuffering), options, target =>
            {
                ScanResult result = Scan(target, CountFile, cancel);
                progress.Report(new ScanProgress(Interlocked.Read(ref seen), result));
            });
        }, cancel);

    private static ScanResult Scan(ScanTarget target, Action onItem, CancellationToken cancel)
    {
        try
        {
            if (target.Method == CleanMethod.RecycleBin) return new ScanResult(target, RecycleBin.GetSize());
            if (!Path.Exists(target.Path)) return new ScanResult(target, 0, "No existe en este equipo");
            if (PassesThroughLink(target.Path))
                return new ScanResult(target, 0, "Es un enlace a otra carpeta: no se analiza");

            // Se crea también para los comandos oficiales: rechaza carpetas dentro de zonas protegidas.
            var guard = new PathGuard([new AllowedRoot(target.Path, target.MinAge)]);
            long bytes = target.Method == CleanMethod.SafeCleaner
                ? new SafeCleaner(guard).Analyze([target.Path], cancel, onItem).EstimatedBytes
                : DiskMeasurer.MeasureRecoverable(target.Path, cancel, onItem);
            return new ScanResult(target, bytes);
        }
        catch (ArgumentException e) { return new ScanResult(target, 0, e.Message); }
        catch (Exception e) when (IsReadError(e))
        {
            return new ScanResult(target, 0, $"No se pudo analizar: {e.GetBaseException().Message}");
        }
    }

    /// <summary>También detecta enlaces en las carpetas superiores.</summary>
    private static bool PassesThroughLink(string path)
    {
        using FileHandle folder = FileHandle.OpenToInspect(path);
        return folder.IsLink || !folder.RealPath.Equals(FileHandle.ToLongPath(path), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Parallel agrupa los errores de sus hilos en AggregateException.</summary>
    internal static bool IsReadError(Exception e) => e is AggregateException many
        ? many.Flatten().InnerExceptions.All(IsReadError)
        : e is IOException or UnauthorizedAccessException or Win32Exception or COMException;
}
