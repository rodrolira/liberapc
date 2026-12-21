using LiberaPC.Core.Cleaning;
using LiberaPC.Core.Safety;

namespace LiberaPC.Core.Scanning;

public enum RiskLevel { Safe, Review, Protected }

public enum CleanMethod
{
    /// <summary>LiberaPC borra archivo por archivo con SafeCleaner.</summary>
    SafeCleaner,
    /// <summary>Borra el comando oficial de la herramienta.</summary>
    OfficialCommand,
    RecycleBin,
    /// <summary>SafeCleaner, pero solo con las versiones de Playwright que nadie usa.</summary>
    UnusedPlaywright,
    DockerBuildCache,
    /// <summary>Solo informa: LiberaPC no lo borra.</summary>
    None,
}

/// <param name="Consequence">Una frase que explica qué pasa si se borra.</param>
/// <param name="Parts">Archivos y carpetas que se miden cuando el método es None.</param>
/// <param name="MinAge">Solo cuenta como recuperable lo que supere esta antigüedad.</param>
public sealed record ScanTarget(
    string Module,
    string Name,
    string Path,
    RiskLevel Risk,
    string Consequence,
    CleanMethod Method = CleanMethod.SafeCleaner,
    TimeSpan MinAge = default,
    ToolCommand? Command = null,
    IReadOnlyList<string>? Parts = null);

/// <param name="RecoverableBytes">Lo que se liberaría de verdad, sin contar archivos compartidos.</param>
/// <param name="Note">Aviso para el usuario, o null.</param>
/// <param name="Plan">Los archivos exactos que se borrarían; solo cuando los borra LiberaPC.</param>
public sealed record ScanResult(ScanTarget Target, long RecoverableBytes, string? Note = null,
    CleanPlan? Plan = null)
{
    public bool CanClean => Note is null && RecoverableBytes > 0
        && Target.Risk != RiskLevel.Protected && Target.Method != CleanMethod.None;

    /// <summary>Lo que se libera dentro de Docker no vuelve a Windows hasta compactar su disco.</summary>
    public bool FreesWindowsSpace => CanClean && Target.Method != CleanMethod.DockerBuildCache;
}

/// <param name="Finished">Elemento que acaba de terminar, o null si solo avanza el contador.</param>
public sealed record ScanProgress(long FilesSeen, ScanResult? Finished = null);
