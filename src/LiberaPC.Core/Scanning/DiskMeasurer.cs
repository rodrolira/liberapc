using System.Collections.Concurrent;
using System.ComponentModel;
using System.IO.Enumeration;
using LiberaPC.Core.Safety;

namespace LiberaPC.Core.Scanning;

/// <summary>Mide carpetas sin modificarlas y sin seguir enlaces.</summary>
public static class DiskMeasurer
{
    private static readonly EnumerationOptions Everything = new() { AttributesToSkip = 0, IgnoreInaccessible = true };

    /// <summary>Por carpeta medida, y casi siempre esperando al disco: el equipo debe seguir respondiendo durante el análisis.</summary>
    internal static readonly int Threads = Math.Clamp(Environment.ProcessorCount / 2, 1, 8);

    private sealed class SharedFile
    {
        public int Names;
    }

    /// <summary>Suma archivos y carpetas sueltos, sin seguir enlaces.</summary>
    public static long MeasureAll(IEnumerable<string> paths, CancellationToken cancel, Action? onItem = null)
    {
        long bytes = 0;
        foreach (string path in paths)
        {
            try
            {
                using FileHandle entry = FileHandle.OpenToInspect(path);
                if (entry.IsLink) continue;
                bytes += entry.IsDirectory ? MeasureRecoverable(path, cancel, onItem) : entry.DiskSize;
            }
            catch (Exception e) when (DiskScanner.IsReadError(e))
            {
                // Desapareció o no se puede leer.
            }
        }
        return bytes;
    }

    /// <summary>
    /// Bytes que se liberarían al vaciar la carpeta. Un archivo con enlaces duros cuenta solo si todos
    /// sus nombres están dentro.
    /// </summary>
    public static long MeasureRecoverable(string root, CancellationToken cancel, Action? onItem = null)
    {
        var shared = new ConcurrentDictionary<FileId, SharedFile>();
        long bytes = 0;
        var options = new ParallelOptions { CancellationToken = cancel, MaxDegreeOfParallelism = Threads };

        // Nivel a nivel, para que listar las carpetas también se reparta entre hilos.
        IReadOnlyCollection<string> level = [root];
        while (level.Count > 0)
        {
            var next = new ConcurrentBag<string>();
            Parallel.ForEach(level, options, folder =>
            {
                try
                {
                    foreach ((string path, bool isDirectory) in Entries(folder))
                    {
                        cancel.ThrowIfCancellationRequested();
                        if (isDirectory) next.Add(path);
                        else AddFile(path);
                    }
                }
                catch (Exception e) when (folder != root && DiskScanner.IsReadError(e))
                {
                    // Una subcarpeta desapareció o no se puede leer: no se promete su espacio.
                }
            });
            level = next;
        }
        return bytes;

        void AddFile(string path)
        {
            onItem?.Invoke();
            try
            {
                using FileHandle file = FileHandle.OpenToInspect(path);
                bool allNamesInside = file.LinkCount <= 1
                    || Interlocked.Increment(ref shared.GetOrAdd(file.Id, _ => new SharedFile()).Names) == file.LinkCount;
                if (allNamesInside) Interlocked.Add(ref bytes, file.DiskSize);
            }
            catch (Win32Exception)
            {
                // Desapareció o no se puede leer: no se promete su espacio.
            }
        }
    }

    /// <summary>Contenido directo, sin enlaces. El prefijo impide que Windows cambie nombres acabados en punto o espacio.</summary>
    private static FileSystemEnumerable<(string Path, bool IsDirectory)> Entries(string folder) => new(@"\\?\" + folder,
        (ref FileSystemEntry entry) => (Path.Join(folder, entry.FileName), entry.IsDirectory), Everything)
    {
        ShouldIncludePredicate = (ref FileSystemEntry entry) => !IsLink(ref entry),
    };

    private static bool IsLink(ref FileSystemEntry entry) => entry.Attributes.HasFlag(FileAttributes.ReparsePoint);
}
