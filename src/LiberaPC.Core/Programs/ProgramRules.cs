using System.Globalization;
using System.Text.RegularExpressions;
using LiberaPC.Core.Scanning;

namespace LiberaPC.Core.Programs;

/// <summary>Interpretación de los datos del registro, sin acceder a él.</summary>
internal static partial class ProgramRules
{
    [GeneratedRegex(@"\b(drivers?|controlador(es)?|chipset|asio\w*|flexasio|vb-cable|vb-audio|wireless bluetooth|management engine)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Drivers();

    /// <summary>Ableton, plugins, librerías de sonido y las licencias o equipos de los que dependen.</summary>
    [GeneratedRegex(@"\b(ableton|vst[23i]?|native instruments|kontakt|splice|steinberg|arturia|izotope|waves (audio|central)|fabfilter|xfer|refx|valhalla|voxengo|pulsar audio|air music|wa ?productions|spectrasonics|spitfire audio|toontrack|soundtoys|u-he|plugin alliance|universal audio|antares|celemony|image-line|output|lennardigital|pace (license|anti-piracy)|ilok|audient|focusrite|ik multimedia|xln audio|eastwest|east west|softube|slate digital|neural dsp|meldaproduction|kilohearts|eventide|vb-audio|rekordbox|alphatheta|serato)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Audio();

    [GeneratedRegex(@"\b(redistributable|runtime|sdk|framework|openal|clr types|physx)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Components();

    [GeneratedRegex(@"\b(mongodb|postgresql|mysql|mariadb|oracle database|sql server|virtualbox|docker desktop)\b", RegexOptions.IgnoreCase)]
    private static partial Regex DataStores();

    [GeneratedRegex(@"^""?(?:[a-z]:\\[^""]*\\)?msiexec(?:\.exe)?""?\s+/[ix]\s*(\{[0-9a-f-]{36}\})\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex WindowsInstaller();

    [GeneratedRegex(@"\.exe(?=\s|$)", RegexOptions.IgnoreCase)]
    private static partial Regex ExeEnd();

    public static (RiskLevel, string Consequence) Classify(string name, string publisher, string folder = "")
    {
        string text = $"{name} | {publisher} | {folder}";
        if (Drivers().IsMatch(name))
            return (RiskLevel.Protected, "Es un controlador: sin él, parte de tu equipo puede dejar de funcionar.");
        if (Audio().IsMatch(text))
            return (RiskLevel.Protected, "Es de tu entorno musical: tus proyectos podrían abrirse sin sonidos o plugins.");
        if (Components().IsMatch(name))
            return (RiskLevel.Review, "Otros programas pueden necesitarlo y dejar de funcionar sin él.");
        if (DataStores().IsMatch(name))
            return (RiskLevel.Review, "Podrías perder los datos que guarda; haz antes una copia.");
        return (RiskLevel.Review, "Dejarás de poder usarlo; su desinstalador decide si conserva tus datos y ajustes.");
    }

    public static DateOnly? ParseDate(string text) =>
        DateOnly.TryParseExact(text, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly date)
        && date.Year >= 1995 && date <= DateOnly.FromDateTime(DateTime.Now.AddDays(1)) ? date : null;

    /// <summary>
    /// Solo acepta un .exe local que existe y que no es de Windows ni un intérprete: cmd, powershell o rundll32
    /// ejecutarían cualquier cosa. Lo demás se deja a Configuración.
    /// </summary>
    public static UninstallCommand? ParseCommand(string text, Func<string, bool> fileExists)
    {
        text = text.Trim();
        // Muchos programas declaran /I (reparar); /X abre la desinstalación.
        if (WindowsInstaller().Match(text) is { Success: true } msi)
            return new UninstallCommand(Path.Join(Environment.SystemDirectory, "msiexec.exe"), "/X" + msi.Groups[1].Value);

        if (text.StartsWith('"'))
        {
            int end = text.IndexOf('"', 1);
            return end > 0 ? Accept(text[1..end], text[(end + 1)..]) : null;
        }
        // Sin comillas, «C:\Program Files\X\u.exe /a» solo se puede cortar comprobando qué archivo existe.
        return ExeEnd().Matches(text)
            .Select(m => Accept(text[..(m.Index + m.Length)], text[(m.Index + m.Length)..]))
            .FirstOrDefault(c => c is not null);

        UninstallCommand? Accept(string file, string arguments) =>
            file.Length > 3 && char.IsAsciiLetter(file[0]) && file[1] == ':' && file[2] == '\\'
            && file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && !IsInterpreter(file) && fileExists(file)
                ? new UninstallCommand(file, arguments.Trim())
                : null;
    }

    private static bool IsInterpreter(string file) =>
        IsInside(Path.GetFullPath(file), Environment.GetFolderPath(Environment.SpecialFolder.Windows))
        || Path.GetFileNameWithoutExtension(file).ToLowerInvariant()
            is "cmd" or "powershell" or "pwsh" or "wscript" or "cscript" or "mshta" or "rundll32" or "msiexec";

    /// <summary>Carpeta propia del programa, o null si es compartida o no se conoce.</summary>
    public static string? OwnFolder(RawProgram program)
    {
        string icon = program.Icon.Split(',')[0].Trim(' ', '"');
        string iconFolder = icon.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? Path.GetDirectoryName(icon) ?? "" : "";
        return new[] { program.Folder, iconFolder }
            .Select(f => Path.TrimEndingDirectorySeparator(f.Trim(' ', '"')))
            .FirstOrDefault(f => Path.IsPathFullyQualified(f) && !IsShared(f));
    }

    private static bool IsShared(string folder)
    {
        if (Path.GetPathRoot(folder) == folder || Path.GetDirectoryName(folder) == Path.GetPathRoot(folder) && IsGenericName(folder)) return true;
        if (folder.Contains(@"\Package Cache\", StringComparison.OrdinalIgnoreCase)
            || folder.Contains(@"\InstallShield Installation Information\", StringComparison.OrdinalIgnoreCase)) return true;
        string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        return IsInside(folder, windows) || new[]
        {
            Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.ApplicationData,
            Environment.SpecialFolder.UserProfile, Environment.SpecialFolder.CommonApplicationData,
            Environment.SpecialFolder.CommonProgramFiles, Environment.SpecialFolder.CommonProgramFilesX86,
            Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.MyDocuments,
        }.Select(Environment.GetFolderPath)
            .Append(Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs"))
            .Append(KnownFolders.Get(KnownFolders.Downloads))
            .Contains(folder, StringComparer.OrdinalIgnoreCase);
    }

    private static bool IsGenericName(string folder) =>
        Path.GetFileName(folder).ToLowerInvariant() is "program files" or "program files (x86)" or "programdata" or "users" or "windows";

    /// <summary>Asigna cada inicio al programa con la carpeta más concreta: un juego no cuenta como inicio de Steam.</summary>
    public static Dictionary<string, DateTime> LastStartByFolder(IReadOnlyCollection<string> folders,
        IEnumerable<(string Exe, DateTime Time)> starts)
    {
        var result = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        foreach ((string exe, DateTime time) in starts)
        {
            if (Uninstallers().IsMatch(Path.GetFileName(exe))) continue;
            string? folder = folders.Where(f => IsInside(exe, f)).MaxBy(f => f.Length);
            if (folder is null) continue;
            if (!result.TryGetValue(folder, out DateTime known) || known < time) result[folder] = time;
        }
        return result;
    }

    [GeneratedRegex(@"^(unins|uninst|setup|install|update)", RegexOptions.IgnoreCase)]
    private static partial Regex Uninstallers();

    public static bool IsInside(string path, string folder) =>
        path.Equals(folder, StringComparison.OrdinalIgnoreCase)
        || path.StartsWith(folder + '\\', StringComparison.OrdinalIgnoreCase);

    /// <summary>Windows guarda estos nombres con ROT13.</summary>
    public static string Rot13(string text) => string.Concat(text.Select(c =>
        char.IsAsciiLetterUpper(c) ? (char)((c - 'A' + 13) % 26 + 'A') :
        char.IsAsciiLetterLower(c) ? (char)((c - 'a' + 13) % 26 + 'a') : c));
}
