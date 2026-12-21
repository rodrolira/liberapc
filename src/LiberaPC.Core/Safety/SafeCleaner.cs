using System.ComponentModel;

namespace LiberaPC.Core.Safety;

/// <summary>Única clase de LiberaPC que borra archivos.</summary>
public sealed class SafeCleaner(PathGuard guard)
{
    private const int ErrorFileNotFound = 2, ErrorPathNotFound = 3, ErrorAccessDenied = 5;
    private const int ErrorSharingViolation = 32, ErrorLockViolation = 33, ErrorDirNotEmpty = 145;

    private const string ReadOnlyReason = "Es de solo lectura";

    private static readonly EnumerationOptions ListEverything = new()
    {
        AttributesToSkip = 0,
        IgnoreInaccessible = false,
    };

    /// <summary>Prepara el resumen de lo que se borraría. Solo lee.</summary>
    public CleanPlan Analyze(IEnumerable<string> targets, CancellationToken cancel = default, Action? onItem = null)
    {
        guard.ForgetCachedFolders();
        var files = new List<CleanItem>();
        var folders = new List<CleanItem>();
        var skipped = new List<SkippedItem>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var pending = new Stack<string>(targets.Select(FileHandle.ToLongPath));

        while (pending.TryPop(out string? path))
        {
            cancel.ThrowIfCancellationRequested();
            if (!seen.Add(path)) continue;
            onItem?.Invoke();
            try
            {
                using FileHandle file = FileHandle.OpenToInspect(path);
                bool isRoot = guard.IsAllowedRoot(path);
                string? reason = LinkReason(path, file) ?? (isRoot ? null : guard.GetBlockReason(path, useGitCache: true, skipOwnContent: !file.IsDirectory));
                if (reason is not null)
                {
                    skipped.Add(new SkippedItem(path, reason));
                    continue;
                }

                if (file.IsDirectory)
                {
                    foreach (FileSystemInfo child in new DirectoryInfo(path).EnumerateFileSystemInfos("*", ListEverything))
                        pending.Push(child.FullName);
                }
                if (isRoot) continue;
                if (IsTooRecent(path, file)) skipped.Add(new SkippedItem(path, "Demasiado reciente"));
                else if (IsReadOnlyFile(file)) skipped.Add(new SkippedItem(path, ReadOnlyReason));
                else (file.IsDirectory ? folders : files).Add(new CleanItem(path, file));
            }
            catch (Exception e) when (e is Win32Exception or IOException or UnauthorizedAccessException)
            {
                skipped.Add(new SkippedItem(path, Explain(e)));
            }
        }

        // Una carpeta que conserva algo no quedará vacía, así que no se promete borrarla.
        var kept = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (SkippedItem item in skipped)
        {
            string? parent = Path.GetDirectoryName(item.Path);
            while (parent is not null && kept.Add(parent)) parent = Path.GetDirectoryName(parent);
        }
        folders.RemoveAll(f => kept.Contains(f.Path));

        // Cada carpeta se anota antes que su contenido: al invertir, las hijas van primero.
        folders.Reverse();
        return new CleanPlan([.. files, .. folders], skipped);
    }

    /// <summary>
    /// Ejecuta el resumen. Por defecto solo simula; el borrado real exige además la confirmación del usuario.
    /// </summary>
    public CleanReport Execute(CleanPlan plan, bool simulate = true, bool confirmed = false,
        CancellationToken cancel = default)
    {
        if (!simulate && !confirmed)
            throw new InvalidOperationException("El borrado real necesita la confirmación del usuario.");

        guard.ForgetCachedFolders();
        var processed = new List<CleanItem>();
        var skipped = new List<SkippedItem>();
        foreach (CleanItem item in plan.Items)
        {
            if (cancel.IsCancellationRequested) break;
            try
            {
                if (Process(item, simulate) is { } reason) skipped.Add(new SkippedItem(item.Path, reason));
                else processed.Add(item);
            }
            catch (Exception e) when (e is Win32Exception or IOException or UnauthorizedAccessException)
            {
                skipped.Add(new SkippedItem(item.Path, Explain(e)));
            }
        }
        bool cancelled = processed.Count + skipped.Count < plan.Items.Count;
        return new CleanReport(simulate, cancelled, processed, skipped, CleanItem.BytesFreedBy(processed));
    }

    /// <summary>Vuelve a validar el elemento ya abierto y lo borra. Devuelve el motivo si lo salta.</summary>
    private string? Process(CleanItem item, bool simulate)
    {
        using FileHandle file = FileHandle.OpenToDelete(item.Path);
        if (LinkReason(item.Path, file) is { } link) return link;
        if (guard.GetBlockReason(file.RealPath, useGitCache: false, skipOwnContent: true) is { } blocked) return blocked;
        if (file.Id != item.Id || file.IsDirectory != item.IsDirectory) return "Cambió después del resumen";

        // La fecha y el contenido de una carpeta cambian al vaciarla; Windows ya impide borrarla si no está vacía.
        if (!file.IsDirectory)
        {
            if (file.LastWriteUtc != item.LastWriteUtc || file.Size != item.Size) return "Cambió después del resumen";
            if (IsTooRecent(item.Path, file)) return "Demasiado reciente";
        }
        if (IsReadOnlyFile(file)) return ReadOnlyReason;

        if (!simulate) file.MarkForDeletion();
        return null;
    }

    private static bool IsReadOnlyFile(FileHandle file) =>
        !file.IsDirectory && file.Attributes.HasFlag(FileAttributes.ReadOnly);

    private static string? LinkReason(string path, FileHandle file)
    {
        if (file.IsLink) return "Es un enlace: no se sigue ni se borra";
        return file.RealPath.Equals(path, StringComparison.OrdinalIgnoreCase)
            ? null
            : "La ruta real es otra: pasa por un enlace";
    }

    private bool IsTooRecent(string path, FileHandle file) =>
        guard.MinAgeFor(path) is var minAge && minAge > TimeSpan.Zero && DateTime.UtcNow - file.NewestUtc < minAge;

    private static string Explain(Exception e) => (e as Win32Exception)?.NativeErrorCode switch
    {
        ErrorSharingViolation or ErrorLockViolation => "Está en uso por otro programa",
        ErrorAccessDenied => "Sin permiso",
        ErrorFileNotFound or ErrorPathNotFound => "Ya no existe",
        ErrorDirNotEmpty => "La carpeta no quedó vacía",
        _ => e is UnauthorizedAccessException ? "Sin permiso" : $"No se pudo procesar: {e.Message}",
    };
}
