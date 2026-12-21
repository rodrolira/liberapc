using System.Collections.Concurrent;

namespace LiberaPC.Core.Safety;

/// <param name="MinAge">Antigüedad mínima para poder borrar algo dentro de esta raíz.</param>
public sealed record AllowedRoot(string Path, TimeSpan MinAge = default);

/// <summary>Decide si una ruta se puede borrar. No modifica nada; ante la duda, bloquea.</summary>
public sealed class PathGuard
{
    internal const string AbletonInfo = "Ableton Project Info";

    private readonly List<AllowedRoot> _allowed;
    private readonly List<string> _protected;

    // ponytail: buscar *.als en cada carpeta es caro, así que se recuerda durante una operación.
    // .git solo se recuerda al analizar; al borrar se comprueba siempre de nuevo.
    private readonly ConcurrentDictionary<string, bool> _gitFolders = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, bool> _abletonFolders = new(StringComparer.OrdinalIgnoreCase);

    public PathGuard(IEnumerable<AllowedRoot> allowedRoots, IEnumerable<string>? extraProtectedRoots = null)
    {
        _protected = SafetyRules.DefaultProtectedRoots()
            .Concat(extraProtectedRoots ?? [])
            .Select(Canonical)
            .ToList();
        _allowed = allowedRoots.Select(root => root with { Path = Canonical(root.Path) }).ToList();

        foreach (AllowedRoot root in _allowed)
        {
            if (SyntaxProblem(root.Path) is { } problem)
                throw new ArgumentException($"Raíz permitida no válida ({problem}): {root.Path}");
            if (root.Path.Length <= 3)
                throw new ArgumentException($"No se puede permitir un disco entero: {root.Path}");
            if (_protected.Find(p => IsSameOrInside(root.Path, p) || IsSameOrInside(p, root.Path)) is { } clash)
                throw new ArgumentException($"La raíz permitida {root.Path} choca con la ruta protegida {clash}");
            if (Array.Find(root.Path.Split('\\'), SafetyRules.IsProtectedName) is { } name)
                throw new ArgumentException($"La raíz permitida {root.Path} contiene un nombre protegido: {name}");
            for (string? dir = root.Path; dir is not null; dir = Path.GetDirectoryName(dir))
            {
                if (MayExist(Path.Join(dir, ".git")) || MayExist(Path.Join(dir, AbletonInfo)))
                    throw new ArgumentException($"La raíz permitida {root.Path} está dentro de un proyecto: {dir}");
            }
        }
    }

    /// <summary>Motivo por el que la ruta está bloqueada, o null si se puede borrar.</summary>
    public string? GetBlockReason(string path) => GetBlockReason(path, useGitCache: false);

    /// <param name="skipOwnContent">Mira solo las carpetas superiores: para archivos, y para carpetas que Windows solo borra si están vacías.</param>
    internal string? GetBlockReason(string path, bool useGitCache, bool skipOwnContent = false)
    {
        if (SyntaxProblem(path) is { } problem) return problem;

        // Si hay raíces anidadas, manda la más externa: revisa más carpetas superiores.
        string? root = _allowed.Select(r => r.Path)
            .Where(r => IsSameOrInside(path, r))
            .MinBy(r => r.Length);
        if (root is null) return "Fuera de las rutas permitidas";
        if (IsAllowedRoot(path)) return "Es una carpeta raíz permitida: solo se borra su contenido";
        if (_protected.Exists(p => IsSameOrInside(path, p))) return "Está en una carpeta protegida";

        string relative = path[(root.Length + 1)..];
        if (Array.Find(relative.Split('\\'), SafetyRules.IsProtectedName) is { } name)
            return $"Nombre protegido: {name}";

        return ProjectReason(skipOwnContent ? Path.GetDirectoryName(path)! : path, root, useGitCache);
    }

    public bool IsAllowedRoot(string path) => _allowed.Exists(r => SamePath(r.Path, path));

    /// <summary>La antigüedad más estricta de las raíces que contienen la ruta.</summary>
    public TimeSpan MinAgeFor(string path) =>
        _allowed.Where(r => IsSameOrInside(path, r.Path)).Select(r => r.MinAge).DefaultIfEmpty().Max();

    internal void ForgetCachedFolders()
    {
        _abletonFolders.Clear();
        _gitFolders.Clear();
    }

    private static bool HasGit(string dir) => MayExist(Path.Join(dir, ".git"));

    private string? ProjectReason(string start, string root, bool useGitCache)
    {
        for (string? dir = start; dir is not null; dir = Path.GetDirectoryName(dir))
        {
            bool hasGit = useGitCache ? _gitFolders.GetOrAdd(dir, HasGit) : HasGit(dir);
            if (hasGit) return $"Repositorio Git: {dir}";
            if (_abletonFolders.GetOrAdd(dir, IsAbletonProject)) return $"Proyecto de Ableton: {dir}";
            if (SamePath(dir, root)) return null;
        }
        return null;
    }

    /// <summary>A diferencia de Path.Exists, un error de lectura cuenta como "existe".</summary>
    private static bool MayExist(string path) => FileHandle.MayExist(path);

    private static bool IsAbletonProject(string dir)
    {
        if (!Directory.Exists(dir)) return false;
        if (MayExist(Path.Join(dir, AbletonInfo))) return true;
        try { return Directory.EnumerateFiles(dir, "*.als").Any(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return true; }
    }

    /// <summary>Rechaza formas de ruta que Windows podría interpretar como otro archivo.</summary>
    private static string? SyntaxProblem(string path)
    {
        bool isLocal = path.Length >= 3 && char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] == '\\';
        if (!isLocal) return "No es una ruta local completa";
        if (path.IndexOfAny([':', '/', '*', '?', '"', '<', '>', '|', '\0'], 2) >= 0)
            return "Ruta con caracteres no admitidos";
        if (path.Length == 3) return null;
        // Un tramo acabado en punto o espacio (incluye "." y "..") cambia al normalizarse.
        bool ambiguous = path[3..].Split('\\').Any(s => s.Length == 0 || s[^1] is '.' or ' ');
        return ambiguous ? "Ruta ambigua" : null;
    }

    private static string Canonical(string path) =>
        FileHandle.ToLongPath(Path.TrimEndingDirectorySeparator(Path.GetFullPath(path)));

    private static bool SamePath(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);

    private static bool IsSameOrInside(string path, string root) =>
        path.StartsWith(root, StringComparison.OrdinalIgnoreCase)
        && (path.Length == root.Length || root.EndsWith('\\') || path[root.Length] == '\\');
}
