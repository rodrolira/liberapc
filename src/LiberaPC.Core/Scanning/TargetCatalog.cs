namespace LiberaPC.Core.Scanning;

public sealed record UserFolders(string Temp, string LocalAppData, string Profile)
{
    public static UserFolders Current() => new(
        Path.TrimEndingDirectorySeparator(Path.GetTempPath()),
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
}

/// <summary>Qué se analiza, con su riesgo y su explicación.</summary>
public static class TargetCatalog
{
    public const string Temporary = "Temporales", Development = "Desarrollo";
    private static readonly TimeSpan TempMinAge = TimeSpan.FromDays(3);

    /// <summary>Usa las carpetas por defecto: preguntarle la suya a cada herramienta podría escribir registros.</summary>
    public static IReadOnlyList<ScanTarget> For(UserFolders folders)
    {
        string Local(string path) => Path.Join(folders.LocalAppData, path);
        string Profile(string path) => Path.Join(folders.Profile, path);

        return
        [
            new(Temporary, "Archivos temporales", folders.Temp, RiskLevel.Safe,
                "Se borran restos de programas con más de 3 días; lo reciente y lo que esté en uso se conserva.",
                MinAge: TempMinAge),
            new(Temporary, "Informes de errores", Local("CrashDumps"), RiskLevel.Safe,
                "Pierdes los volcados de programas que fallaron; solo sirven para diagnosticar esos fallos."),
            new(Temporary, "Papelera de reciclaje", "", RiskLevel.Review,
                "Lo que haya en la Papelera desaparece para siempre; revísala antes.", CleanMethod.RecycleBin),

            new(Development, "npm", Local(@"npm-cache\_cacache"), RiskLevel.Safe,
                "npm volverá a descargar los paquetes cuando los necesite.", CleanMethod.OfficialCommand),
            new(Development, "pnpm: paquetes sin uso", Local(@"pnpm\store"), RiskLevel.Safe,
                "Se quitan los paquetes que ningún proyecto usa; pnpm los descargará si hacen falta. El tamaño es un máximo.",
                CleanMethod.OfficialCommand),
            new(Development, "pnpm: metadatos", Local("pnpm-cache"), RiskLevel.Safe,
                "pnpm volverá a consultar la información de los paquetes; la próxima instalación será más lenta."),
            new(Development, "pip", Local(@"pip\Cache"), RiskLevel.Safe,
                "pip volverá a descargar los paquetes cuando los necesite.", CleanMethod.OfficialCommand),
            new(Development, "uv", Local(@"uv\cache"), RiskLevel.Safe,
                "uv volverá a descargar los paquetes; tus entornos ya creados siguen funcionando.",
                CleanMethod.OfficialCommand),
            new(Development, "NuGet: descargas", Local(@"NuGet\v3-cache"), RiskLevel.Safe,
                "NuGet volverá a consultar y descargar lo que necesite.", CleanMethod.OfficialCommand),
            new(Development, "NuGet: paquetes", Profile(@".nuget\packages"), RiskLevel.Review,
                "Tus proyectos .NET no compilarán hasta restaurar los paquetes con conexión a internet.",
                CleanMethod.OfficialCommand),
            new(Development, "Gradle", Profile(@".gradle\caches"), RiskLevel.Review,
                "La próxima compilación necesitará internet y tardará bastante más."),
        ];
    }
}
