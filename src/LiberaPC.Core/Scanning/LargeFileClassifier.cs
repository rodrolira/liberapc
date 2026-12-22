using LiberaPC.Core.Safety;

namespace LiberaPC.Core.Scanning;

/// <summary>Explica qué es un archivo grande y qué pasaría al borrarlo.</summary>
internal sealed class LargeFileClassifier(IReadOnlyList<ScanTarget> targets)
{
    private static readonly string[] SystemRoots = new[]
    {
        Environment.SpecialFolder.Windows, Environment.SpecialFolder.ProgramFiles,
        Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.CommonApplicationData,
    }.Select(Environment.GetFolderPath).Where(p => p.Length > 0).ToArray();

    private static readonly string[] SystemFiles = ["pagefile.sys", "swapfile.sys"];
    private static readonly string[] SystemFolders = ["windows", "program files", "program files (x86)", "windowsapps", "system volume information", "$recycle.bin", "recovery"];
    private readonly IReadOnlyList<string> _protectedRoots = SafetyRules.DefaultProtectedRoots();

    public (RiskLevel, string) Classify(string path)
    {
        string[] parts = path.Split('\\', StringSplitOptions.RemoveEmptyEntries);
        if (parts is [_, "$Recycle.Bin", ..]) return (RiskLevel.Review, "Está en la Papelera: vacíala desde la pestaña Temporales.");
        if (parts.Length == 2 && parts[1].Equals("hiberfil.sys", StringComparison.OrdinalIgnoreCase))
            return (RiskLevel.Protected, "Guarda la hibernación y el inicio rápido de Windows: no lo borres a mano. Si no los usas, ejecuta tú «powercfg /h off» "
                + "como administrador para recuperar el espacio; «powercfg /h on» lo deshace.");
        if (parts.Length == 2 && SystemFiles.Contains(parts[1], StringComparer.OrdinalIgnoreCase))
            return (RiskLevel.Protected, "Windows lo usa para la memoria: no se debe borrar.");
        if (parts.Skip(1).FirstOrDefault(SafetyRules.IsProtectedName) is { } name)
            return (RiskLevel.Protected, $"Es material protegido ({name}): perderías datos, proyectos o claves.");
        if (HasParentWith(path, ".git")) return (RiskLevel.Protected, "Está en un repositorio Git: podrías dañar el proyecto.");
        if (HasParentWith(path, PathGuard.AbletonInfo)) return (RiskLevel.Protected, "Es de un proyecto de Ableton: podría abrirse incompleto.");

        ScanTarget? target = targets.Where(t => t.Path.Length > 0 && IsInside(path, t.Path)).MaxBy(t => t.Path.Length);
        if (target is { Method: CleanMethod.UnusedPlaywright } || target?.MinAge > TimeSpan.Zero)
            return (RiskLevel.Review, $"Es de «{target.Name}»: la pestaña {target.Module} solo limpia lo antiguo o sin uso.");
        if (target is { Method: not CleanMethod.None }) return (target.Risk, $"Es de «{target.Name}»: límpialo desde la pestaña {target.Module}.");
        if (target is not null) return (RiskLevel.Protected, target.Consequence);

        if (SystemRoots.Any(r => IsInside(path, r)) || SystemFolders.Contains(parts[1], StringComparer.OrdinalIgnoreCase))
            return (RiskLevel.Protected, "Es de Windows o de un programa: si sobra, desinstala el programa.");
        if (_protectedRoots.Any(r => IsInside(path, r)))
            return (RiskLevel.Protected, "Está en una carpeta personal o protegida: LiberaPC no la toca; decide tú si lo necesitas.");
        return (RiskLevel.Review, "LiberaPC no lo reconoce: ábrelo o averigua qué es antes de borrarlo.");
    }

    private static bool HasParentWith(string path, string name)
    {
        for (string? dir = Path.GetDirectoryName(path); dir is not null; dir = Path.GetDirectoryName(dir))
            if (Path.Exists(Path.Join(dir, name))) return true;
        return false;
    }

    private static bool IsInside(string path, string folder) =>
        path.StartsWith(folder + '\\', StringComparison.OrdinalIgnoreCase) || path.Equals(folder, StringComparison.OrdinalIgnoreCase);
}
