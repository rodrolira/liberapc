using LiberaPC.Core.Cleaning;

namespace LiberaPC.Core.Scanning;

public sealed record UserFolders(string Temp, string LocalAppData, string RoamingAppData, string Profile)
{
    public static UserFolders Current() => new(
        Path.TrimEndingDirectorySeparator(Path.GetTempPath()),
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
}

/// <summary>Qué se analiza, con su riesgo y su explicación.</summary>
public static class TargetCatalog
{
    public const string Temporary = "Temporales", Development = "Desarrollo", Docker = "Docker", Claude = "Claude";
    /// <summary>Si otro programa usa uv, no esperar los 5 minutos que trae por defecto.</summary>
    private const string UvLockSeconds = "20";
    private const string Shaders =
        "Los juegos y programas 3D los volverán a crear; la primera vez pueden tardar más o ir a tirones.";
    private static readonly TimeSpan TempMinAge = TimeSpan.FromDays(3);

    /// <summary>Usa las carpetas por defecto: preguntarle la suya a cada herramienta podría escribir registros.</summary>
    public static IReadOnlyList<ScanTarget> For(UserFolders folders)
    {
        string Local(string path) => Path.Join(folders.LocalAppData, path);
        string Profile(string path) => Path.Join(folders.Profile, path);
        string Roaming(string path) => Path.Join(folders.RoamingAppData, path);

        static ScanTarget Cache(string module, string name, string path, string consequence, RiskLevel risk = RiskLevel.Safe) =>
            new(module, name, path, risk, consequence);
        ScanTarget Official(string name, string path, RiskLevel risk, string consequence, ToolCommand command) =>
            new(Development, name, path, risk, consequence, CleanMethod.OfficialCommand, Command: command);
        ToolCommand Npm(params string[] action) =>
            new("npm", [.. action, "--force", "--no-update-notifier", "--cache", Local("npm-cache")]);
        static Dictionary<string, string> Env(string name, string value) => new() { [name] = value };

        return
        [
            // El primero porque suele tener más archivos que nadie: al final, alargaría el análisis él solo.
            Official("uv", Local(@"uv\cache"), RiskLevel.Safe,
                "uv volverá a descargar los paquetes; tus entornos ya creados siguen funcionando.",
                new("uv", ["cache", "clean", "--cache-dir", Local(@"uv\cache")], Env("UV_LOCK_TIMEOUT", UvLockSeconds))),

            new(Temporary, "Archivos temporales", folders.Temp, RiskLevel.Safe,
                "Se borran restos de programas con más de 3 días; lo reciente y lo que esté en uso se conserva.",
                MinAge: TempMinAge),
            new(Temporary, "Informes de errores", Local("CrashDumps"), RiskLevel.Safe,
                "Pierdes los volcados de programas que fallaron; solo sirven para diagnosticar esos fallos."),
            new(Temporary, "Papelera de reciclaje", "", RiskLevel.Review,
                "Lo que haya en la Papelera desaparece para siempre; revísala antes.", CleanMethod.RecycleBin),
            Cache(Temporary, "Sombreadores de NVIDIA (DirectX)", Local(@"NVIDIA\DXCache"), Shaders),
            Cache(Temporary, "Sombreadores de NVIDIA (LocalLow)", Profile(@"AppData\LocalLow\NVIDIA\DXCache"), Shaders),
            Cache(Temporary, "Sombreadores de NVIDIA (OpenGL)", Local(@"NVIDIA\GLCache"), Shaders),
            Cache(Temporary, "Sombreadores de DirectX", Local("D3DSCache"), Shaders),
            Cache(Temporary, "Discord: caché", Roaming(@"discord\Cache"),
                "Discord volverá a descargar imágenes y vídeos; ciérralo antes. Tu sesión y tus ajustes se conservan."),

            Official("npm", Local(@"npm-cache\_cacache"), RiskLevel.Safe,
                "npm volverá a descargar los paquetes cuando los necesite.",
                Npm("cache", "clean")),
            Official("npm: programas de npx", Local(@"npm-cache\_npx"), RiskLevel.Review,
                "npx volverá a descargar esos programas; cierra antes los que estén abiertos, como servidores MCP.",
                Npm("cache", "npx", "rm")),
            Official("pnpm: paquetes sin uso", Local(@"pnpm\store"), RiskLevel.Safe,
                "Se quitan los paquetes que ningún proyecto usa; pnpm los descargará si hacen falta. El tamaño es un máximo.",
                new("pnpm", ["store", "prune", "--store-dir", Local(@"pnpm\store")])),
            new(Development, "pnpm: metadatos", Local("pnpm-cache"), RiskLevel.Safe,
                "pnpm volverá a consultar la información de los paquetes; la próxima instalación será más lenta."),
            Official("pip", Local(@"pip\Cache"), RiskLevel.Safe,
                "pip volverá a descargar los paquetes cuando los necesite.",
                new("py", ["-m", "pip", "cache", "purge", "--cache-dir", Local(@"pip\Cache")])),
            Official("NuGet: descargas", Local(@"NuGet\v3-cache"), RiskLevel.Safe,
                "NuGet volverá a consultar y descargar lo que necesite.",
                new("dotnet", ["nuget", "locals", "http-cache", "--clear"], Env("NUGET_HTTP_CACHE_PATH", Local(@"NuGet\v3-cache")))),
            Official("NuGet: paquetes", Profile(@".nuget\packages"), RiskLevel.Review,
                "Tus proyectos .NET no compilarán hasta restaurar los paquetes con conexión a internet.",
                new("dotnet", ["nuget", "locals", "global-packages", "--clear"], Env("NUGET_PACKAGES", Profile(@".nuget\packages")))),
            new(Development, "Gradle", Profile(@".gradle\caches"), RiskLevel.Review,
                "La próxima compilación necesitará internet y tardará bastante más."),
            new(Development, "Playwright: versiones antiguas", Local("ms-playwright"), RiskLevel.Safe,
                "Se quitan los navegadores que ya no usa ningún proyecto; Playwright los descargará si hacen falta.",
                CleanMethod.UnusedPlaywright),
            Cache(Development, "VS Code: instaladores de extensiones", Roaming(@"Code\CachedExtensionVSIXs"),
                "VS Code volverá a descargarlos si hacen falta; tus extensiones instaladas siguen funcionando."),
            Cache(Development, "VS Code: código compilado", Roaming(@"Code\CachedData"),
                "VS Code lo volverá a crear; ciérralo antes. El primer inicio será más lento."),
            Cache(Development, "VS Code: caché", Roaming(@"Code\Cache"),
                "VS Code la volverá a crear; ciérralo antes. Tus ajustes y archivos sin guardar se conservan."),
            Cache(Development, "Electron", Local(@"electron\Cache"),
                "Electron se volverá a descargar al instalarlo o empaquetar un proyecto."),
            Cache(Development, "electron-builder", Local(@"electron-builder\Cache"),
                "electron-builder volverá a descargar sus herramientas al empaquetar un proyecto."),
            Cache(Development, "node-gyp", Local(@"node-gyp\Cache"),
                "node-gyp volverá a descargar los archivos de Node.js al compilar módulos nativos."),
            Cache(Development, "Puppeteer: navegadores", Profile(@".cache\puppeteer"),
                "Los proyectos que usan Puppeteer fallarán hasta que vuelvas a descargar su navegador.", RiskLevel.Review),
            Cache(Development, "Hugging Face: modelos", Profile(@".cache\huggingface\hub"),
                "Los modelos y datos descargados desaparecen; tendrás que volver a descargarlos, si siguen disponibles, y pueden ocupar varios GB.", RiskLevel.Review),
            .. LinuxDisks(folders),
            .. DockerScanner.Targets(folders),
            .. ClaudeCatalog.For(folders),
        ];
    }

    /// <summary>Discos virtuales de WSL: los instalados con «wsl» y los de la Microsoft Store. Solo se muestran.</summary>
    private static IEnumerable<ScanTarget> LinuxDisks(UserFolders folders) =>
        ClaudeCatalog.Subfolders(Path.Join(folders.LocalAppData, "wsl"), "*")
            .Concat(ClaudeCatalog.Subfolders(Path.Join(folders.LocalAppData, "Packages"), "*").Select(p => Path.Join(p, "LocalState")))
            .Select(folder => Path.Join(folder, "ext4.vhdx"))
            .Where(File.Exists)
            .Select(disk => new ScanTarget(Development, "Disco de Linux (WSL)", disk, RiskLevel.Protected,
                "Contiene tu Linux entero, con sus programas y archivos: borrarlo lo destruiría. LiberaPC nunca lo borra.",
                CleanMethod.None, Parts: [disk]));
}
