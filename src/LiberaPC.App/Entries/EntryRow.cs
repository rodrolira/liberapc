using System.Windows.Input;
using LiberaPC.Core.Scanning;

namespace LiberaPC.App.Entries;

/// <summary>Una fila de Programas o de Archivos grandes.</summary>
/// <param name="Action">null si no hay acción disponible.</param>
public sealed record EntryRow(string Title, string Details, string Consequence, RiskLevel Risk, string Size,
    string ActionText, ICommand? Action)
{
    public string RiskText => ResultRow.TextFor(Risk);
    public string ActionName => $"{ActionText}: {Title}";
}
