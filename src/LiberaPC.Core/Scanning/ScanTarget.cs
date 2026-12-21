namespace LiberaPC.Core.Scanning;

public enum RiskLevel { Safe, Review, Protected }

public enum CleanMethod
{
    /// <summary>LiberaPC borra archivo por archivo con SafeCleaner.</summary>
    SafeCleaner,
    /// <summary>Borra el comando oficial de la herramienta.</summary>
    OfficialCommand,
    RecycleBin,
}

/// <param name="Consequence">Una frase que explica qué pasa si se borra.</param>
/// <param name="MinAge">Solo cuenta como recuperable lo que supere esta antigüedad.</param>
public sealed record ScanTarget(
    string Module,
    string Name,
    string Path,
    RiskLevel Risk,
    string Consequence,
    CleanMethod Method = CleanMethod.SafeCleaner,
    TimeSpan MinAge = default);

/// <param name="RecoverableBytes">Lo que se liberaría de verdad, sin contar archivos compartidos.</param>
/// <param name="Note">Aviso para el usuario, o null.</param>
public sealed record ScanResult(ScanTarget Target, long RecoverableBytes, string? Note = null);

/// <param name="Finished">Elemento que acaba de terminar, o null si solo avanza el contador.</param>
public sealed record ScanProgress(long FilesSeen, ScanResult? Finished = null);
