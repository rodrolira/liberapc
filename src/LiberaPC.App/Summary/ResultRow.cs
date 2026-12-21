using LiberaPC.Core.Scanning;

namespace LiberaPC.App.Summary;

public sealed record ResultRow(ScanResult Result)
{
    public string Module => Result.Target.Module;
    public string Name => Result.Target.Name;
    public RiskLevel Risk => Result.Target.Risk;
    public string Consequence => Result.Target.Consequence;
    public string Size => Result.Note is null ? SizeText.Format(Result.RecoverableBytes) : "—";
    public string? Note => Result.Note;

    public string RiskText => Risk switch
    {
        RiskLevel.Safe => "SEGURO",
        RiskLevel.Review => "REVISAR",
        _ => "PROTEGIDO",
    };
}
