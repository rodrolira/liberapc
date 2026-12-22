using System.ComponentModel;
using System.Windows.Data;
using System.Windows.Input;
using LiberaPC.App.Mvvm;
using LiberaPC.Core.Scanning;

namespace LiberaPC.App.Modules;

/// <summary>Una pestaña de limpieza: los elementos de un módulo, o todos en el Resumen, y su selección.</summary>
public sealed class ModuleViewModel : ObservableObject
{
    private readonly bool _showsAll;
    private string _selectionText = "";

    public ModuleViewModel(string name, MainViewModel main, bool showsAll = false)
    {
        _showsAll = showsAll;
        Name = name;
        Main = main;
        Rows = new ListCollectionView(main.Rows) { Filter = row => Includes((ResultRow)row) };
        Rows.SortDescriptions.Add(new SortDescription(nameof(ResultRow.CanSelect), ListSortDirection.Descending));
        Rows.SortDescriptions.Add(new SortDescription(nameof(ResultRow.Bytes), ListSortDirection.Descending));
        Rows.SortDescriptions.Add(new SortDescription(nameof(ResultRow.Name), ListSortDirection.Ascending));
        CleanCommand = new RelayCommand(async () => await main.CleanAsync(Selected()),
            () => !main.IsBusy && Selected().Count > 0);
        SelectSafeCommand = new RelayCommand(SelectSafe, () => !main.IsBusy && Mine().Any(IsSafe));
        ClearCommand = new RelayCommand(Clear, () => !main.IsBusy && Selected().Count > 0);
        Refresh();
    }

    public string Name { get; }
    public MainViewModel Main { get; }
    public ICollectionView Rows { get; }
    public ICommand CleanCommand { get; }
    public ICommand SelectSafeCommand { get; }
    public ICommand ClearCommand { get; }
    public string SelectionText { get => _selectionText; private set => Set(ref _selectionText, value); }

    public void Refresh()
    {
        List<ResultRow> selected = Selected();
        SelectionText = selected.Count == 0
            ? "Nada seleccionado"
            : $"{selected.Count} seleccionados · {SizeText.ForSelection(selected)}";
    }

    /// <summary>Lo que ya estuviera marcado a mano se conserva.</summary>
    private void SelectSafe()
    {
        foreach (ResultRow row in Mine().Where(IsSafe)) row.IsSelected = true;
    }

    private void Clear()
    {
        foreach (ResultRow row in Selected()) row.IsSelected = false;
    }

    private static bool IsSafe(ResultRow row) => row.Risk == RiskLevel.Safe && row.CanSelect;

    private bool Includes(ResultRow row) => _showsAll || row.Module == Name;

    private IEnumerable<ResultRow> Mine() => Main.Rows.Where(Includes);

    private List<ResultRow> Selected() => Mine().Where(r => r.IsSelected).OrderByDescending(r => r.Bytes).ToList();
}
