namespace LiberaPC.Core.Scanning;

/// <summary>
/// Clasifica cada subcarpeta de Claude. Solo ofrece cachés y registros; lo que no reconoce queda protegido.
/// Significado según https://code.claude.com/docs/en/claude-directory y la inspección de este equipo.
/// </summary>
internal static class ClaudeCatalog
{
    private const string Module = TargetCatalog.Claude;
    private const string StorageHint = "Para liberar espacio, en Claude abre Settings > This computer > System > Storage.";

    /// <summary>Los registros de hoy se conservan: ayudan a diagnosticar un problema reciente.</summary>
    private static readonly TimeSpan LogMinAge = TimeSpan.FromDays(1);

    private sealed record Known(string Folder, string Label, string Consequence,
        RiskLevel Risk = RiskLevel.Protected, bool IsLog = false);

    private static readonly Known[] ClaudeCode =
    [
        new("debug", "registros de depuración", "Pierdes registros antiguos que solo sirven para diagnosticar fallos.", RiskLevel.Safe, IsLog: true),
        new("logs", "registros antiguos", "Pierdes registros de versiones anteriores que ya no se usan.", RiskLevel.Safe, IsLog: true),
        new("cache", "caché", "Claude Code volverá a descargar las novedades y el catálogo de modelos.", RiskLevel.Review),
        new("telemetry", "estadísticas sin enviar", "Se pierden datos de uso que no llegaron a enviarse a Anthropic; no afecta a tus sesiones.", RiskLevel.Review, IsLog: true),
        new("projects", "conversaciones y memoria", "Perderías tus conversaciones y la memoria de cada proyecto. Claude Code ya borra solo las de más de 30 días."),
        new("jobs", "trabajos en segundo plano", "Perderías el estado y los archivos de tus trabajos; bórralos desde Claude Code."),
        new("plugins", "plugins", "Tus plugins dejarían de funcionar; desinstálalos desde Claude Code."),
        new("skills", "skills", "Perderías tus skills."),
        new("file-history", "historial de archivos", "No podrías deshacer los cambios que Claude hizo en tus archivos."),
        new("uploads", "adjuntos", "Las conversaciones perderían los archivos que adjuntaste."),
        new("backups", "copias de la configuración", "Perderías las copias para recuperar tu configuración."),
    ];

    private static readonly Known[] ClaudeMem =
    [
        new("logs", "registros", "Pierdes registros antiguos que solo sirven para diagnosticar fallos.", RiskLevel.Safe, IsLog: true),
        new("media-v1", "capturas", "Perderías las imágenes guardadas en tu memoria."),
    ];

    /// <summary>Datos actuales de Claude Desktop. Su README pide no borrar nada a mano, así que todo es informativo.</summary>
    private static readonly Known[] ClaudeData =
    [
        new("vm_bundles", "máquina virtual de Cowork", "Cowork dejaría de funcionar. " + StorageHint),
        new("scratch-workspaces", "archivos de tareas de Cowork", "Perderías archivos creados en tus tareas. " + StorageHint),
        new("claude-code", "Claude Code integrado", "La app perdería un componente. " + StorageHint),
        new("claude-code-vm", "Claude Code para la máquina virtual", "La app perdería un componente. " + StorageHint),
        new("Claude Extensions", "extensiones", "Perderías tus extensiones; quítalas desde Claude."),
        new("Cache", "caché", "No la borres a mano: en Claude usa Help > Troubleshooting > Clear Cache and Restart."),
    ];

    private static readonly Known[] ClaudeCli =
    [
        new("Cache", "registros de servidores MCP", "Pierdes registros antiguos que solo sirven para diagnosticar fallos.", RiskLevel.Safe, IsLog: true),
    ];

    /// <summary>Nombres estándar de las aplicaciones Electron, como Claude Desktop.</summary>
    private static readonly Known[] ClaudeDesktop =
    [
        new("Logs", "registros", "Pierdes registros antiguos que solo sirven para diagnosticar fallos.", RiskLevel.Safe, IsLog: true),
        .. new[] { "Cache", "Code Cache", "GPUCache", "DawnGraphiteCache", "DawnWebGPUCache" }.Select(name =>
            new Known(name, $"caché ({name})", "Claude Desktop la volverá a crear; ciérralo antes. El primer inicio será más lento.", RiskLevel.Safe)),
    ];

    public static IEnumerable<ScanTarget> For(UserFolders folders)
    {
        IEnumerable<ScanTarget> targets =
        [
            .. Classify(Path.Join(folders.Profile, ".claude"), "Claude Code", ClaudeCode,
                "Configuración, credenciales, agentes, tareas y datos que LiberaPC no reconoce."),
            .. Classify(Path.Join(folders.Profile, ".claude-mem"), "claude-mem", ClaudeMem,
                "Tu memoria guardada y la configuración de claude-mem."),
            .. Classify(Path.Join(folders.LocalAppData, "Claude"), "Claude Desktop", ClaudeDesktop, DesktopRest),
            .. Classify(Path.Join(folders.RoamingAppData, "Claude"), "Claude Desktop (datos)", ClaudeDesktop, DesktopRest),
            .. Classify(Path.Join(folders.LocalAppData, "claude-cli-nodejs"), "Claude Code", ClaudeCli, "Datos que LiberaPC no reconoce."),
            .. Subfolders(Path.Join(folders.LocalAppData, "Claude-Data"), "*")
                .SelectMany(data => Classify(data, "Claude Desktop", ClaudeData, "Configuración, sesión y tareas: no se pueden recuperar.")),
            .. StorePackages(folders),
        ];
        return targets.OrderBy(t => t.Risk).ToList();
    }

    private const string DesktopRest = "Configuración, sesión, extensiones y datos que LiberaPC no reconoce.";

    /// <summary>La versión de la Microsoft Store guarda sus datos en una carpeta propia.</summary>
    private static IEnumerable<ScanTarget> StorePackages(UserFolders folders)
    {
        foreach (string package in Subfolders(Path.Join(folders.LocalAppData, "Packages"), "Claude_*"))
        {
            foreach (string data in new[] { @"LocalCache\Roaming\Claude", @"LocalCache\Local\Claude" })
                foreach (ScanTarget target in Classify(Path.Join(package, data), "Claude Desktop (Store)", ClaudeDesktop, rest: null))
                    yield return target;
            yield return Protected("Claude Desktop (Store): todos sus datos", package, [package],
                "Configuración de la app y datos de otros programas que se abrieron desde Claude.");
        }
    }

    internal static IEnumerable<string> Subfolders(string root, string pattern) =>
        (List(root, pattern) ?? []).Where(Directory.Exists);

    /// <summary>Contenido de la carpeta, o null si no se puede leer: el catálogo nunca debe detener la app.</summary>
    private static string[]? List(string root, string pattern = "*")
    {
        try { return Directory.GetFileSystemEntries(root, pattern); }
        catch (DirectoryNotFoundException) { return []; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    private static IEnumerable<ScanTarget> Classify(string root, string product, Known[] known, string? rest)
    {
        if (List(root) is not { } entries)
        {
            yield return Protected($"{product}: carpeta ilegible", root, [], "No se pudo leer, así que no se toca.");
            yield break;
        }
        var others = new List<string>();
        foreach (string entry in entries)
        {
            Known? match = Directory.Exists(entry)
                ? Array.Find(known, k => k.Folder.Equals(Path.GetFileName(entry), StringComparison.OrdinalIgnoreCase))
                : null;
            if (match is null) others.Add(entry);
            else if (match.Risk == RiskLevel.Protected)
                yield return Protected($"{product}: {match.Label}", entry, [entry], match.Consequence);
            else
                yield return new ScanTarget(Module, $"{product}: {match.Label}", entry, match.Risk, match.Consequence,
                    MinAge: match.IsLog ? LogMinAge : default);
        }
        if (rest is not null && others.Count > 0)
            yield return Protected($"{product}: configuración y otros", root, others, rest);
    }

    private static ScanTarget Protected(string name, string path, IReadOnlyList<string> parts, string consequence) =>
        new(Module, name, path, RiskLevel.Protected, consequence, CleanMethod.None, Parts: parts);
}
