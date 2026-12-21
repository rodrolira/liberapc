using System.IO.Enumeration;
using System.Runtime.InteropServices;

namespace LiberaPC.Core.Safety;

/// <summary>Lista de lo que LiberaPC nunca toca. Siempre gana a las rutas permitidas.</summary>
public static class SafetyRules
{
    /// <summary>Se comparan con cada tramo de la ruta por debajo de la raíz permitida.</summary>
    private static readonly string[] ProtectedNames =
    [
        // Código y secretos
        ".git", ".env", ".env.*", "*.env", ".ssh", ".aws", ".gnupg",
        "*.key", "*.pem", "*.pfx", "*.p12", "*.ppk", "*.jks", "*.keystore", "*.kdb", "*.kdbx",
        "id_rsa*", "id_dsa*", "id_ecdsa*", "id_ed25519*",
        "credentials", "credentials.*", ".credentials*", ".git-credentials",
        ".claude.json*", ".npmrc", ".pypirc", ".netrc", "_netrc",
        // Contraseñas y cookies de navegadores
        "cookies", "cookies.*", "cookies-journal", "login data*", "web data*", "local state",
        "key3.db", "key4.db", "logins.json",
        // Ableton, librerías de sonido y plugins
        "ableton*", "*.als", "*.alp", "*.adg", "*.adv", "*.agr", "*.amxd",
        "splice", "native instruments", "steinberg", "vst", "vst2", "vst3", "vstplugins",
        "*.vst3", "*.vstpreset", "*.fxp", "*.fxb", "*.nki", "*.nkx", "*.nkc", "*.ncw", "*.nksf",
        "*.sf2", "*.sfz", "*.exs",
        // Discos virtuales (Docker, WSL)
        "*.vhd", "*.vhdx",
    ];

    public static bool IsProtectedName(string name) =>
        Array.Exists(ProtectedNames, pattern => FileSystemName.MatchesSimpleExpression(pattern, name));

    /// <summary>Carpetas de este PC que quedan bloqueadas con todo su contenido.</summary>
    public static IReadOnlyList<string> DefaultProtectedRoots()
    {
        Environment.SpecialFolder[] special =
        [
            Environment.SpecialFolder.Windows,
            Environment.SpecialFolder.ProgramFiles,
            Environment.SpecialFolder.ProgramFilesX86,
            Environment.SpecialFolder.CommonApplicationData,
            Environment.SpecialFolder.MyDocuments,
            Environment.SpecialFolder.DesktopDirectory,
            Environment.SpecialFolder.MyMusic,
            Environment.SpecialFolder.MyPictures,
            Environment.SpecialFolder.MyVideos,
            Environment.SpecialFolder.CommonDocuments,
            Environment.SpecialFolder.CommonDesktopDirectory,
            Environment.SpecialFolder.CommonMusic,
            Environment.SpecialFolder.CommonPictures,
            Environment.SpecialFolder.CommonVideos,
        ];
        string[] inProfile =
        [
            "Documents", "Desktop", "Downloads", "Music", "Pictures", "Videos",
            ".ssh", ".aws", ".azure", ".gnupg", ".kube", ".docker",
            // Al proteger estas subcarpetas, tampoco se puede permitir .claude ni .claude-mem enteras.
            @".claude\projects", @".claude\plugins", @".claude\skills", @".claude\agents", @".claude\commands",
            @".claude\rules", @".claude\hooks", @".claude\plans", @".claude\tasks", @".claude\jobs",
            @".claude\file-history", @".claude\sessions", @".claude\settings.json",
            @".claude-mem\claude-mem.db", @".claude-mem\chroma", @".claude-mem\settings.json",
        ];
        string[] inLocal =
        [
            // El README de Claude-Data pide no borrar nada de ella a mano.
            "Programs", @"Docker\wsl", "Claude-Data",
            @"Microsoft\Credentials", @"Microsoft\Vault",
            @"Google\Chrome\User Data", @"Microsoft\Edge\User Data", @"BraveSoftware\Brave-Browser\User Data",
        ];
        string[] inRoaming =
        [
            @"Microsoft\Credentials", @"Microsoft\Protect", @"Microsoft\Crypto", @"Microsoft\Vault",
            "Mozilla", "Opera Software", "Ableton",
            @"Claude\claude_desktop_config.json",
        ];

        string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

        return special.Select(Environment.GetFolderPath)
            .Concat(inProfile.Select(p => Path.Join(profile, p)))
            .Concat(inLocal.Select(p => Path.Join(local, p)))
            .Concat(inRoaming.Select(p => Path.Join(roaming, p)))
            .Concat(new[] { "OneDrive", "OneDriveConsumer", "OneDriveCommercial" }
                .Select(name => Environment.GetEnvironmentVariable(name) ?? ""))
            .Append(RelocatedDownloads())
            .Where(Path.IsPathFullyQualified)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>Descargas puede estar movida a otro disco y .NET no ofrece su ruta.</summary>
    private static string RelocatedDownloads()
    {
        var downloads = new Guid("374DE290-123F-4565-9164-39C4925E467B");
        int result = SHGetKnownFolderPath(in downloads, 0, 0, out nint buffer);
        try { return result == 0 ? Marshal.PtrToStringUni(buffer) ?? "" : ""; }
        finally { Marshal.FreeCoTaskMem(buffer); }
    }

    [DllImport("shell32.dll")]
    private static extern int SHGetKnownFolderPath(in Guid folder, uint flags, nint token, out nint path);
}
