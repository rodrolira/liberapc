using LiberaPC.App.Mvvm;
using LiberaPC.Core.Scanning;

namespace LiberaPC.App;

public sealed class ResultRow(ScanResult result, Action onSelectionChanged) : ObservableObject
{
    private bool _isSelected;

    public ScanResult Result { get; } = result;
    public string Module => Result.Target.Module;
    public string Name => Result.Target.Name;
    public RiskLevel Risk => Result.Target.Risk;
    public string Consequence => Result.Target.Consequence;
    public long Bytes => Result.RecoverableBytes;
    public string Size => Result.Note is null ? SizeText.Format(Result.RecoverableBytes) : "—";
    public string? Note => Result.Note;
    public bool CanSelect => Result.CanClean;

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            Set(ref _isSelected, value && CanSelect);
            onSelectionChanged();
        }
    }

    public string RiskText => TextFor(Risk);

    public static string TextFor(RiskLevel risk) => risk switch
    {
        RiskLevel.Safe => "SEGURO",
        RiskLevel.Review => "REVISAR",
        _ => "PROTEGIDO",
    };
}
