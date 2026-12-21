using System.ComponentModel;
using System.Windows.Data;
using System.Windows.Input;
using LiberaPC.App.Mvvm;

namespace LiberaPC.App.Modules;

/// <summary>Una pestaña de limpieza: los elementos de un módulo y su selección.</summary>
public sealed class ModuleViewModel : ObservableObject
{
    private string _selectionText = "";

    public ModuleViewModel(string name, MainViewModel main)
    {
        Name = name;
        Main = main;
        Rows = new ListCollectionView(main.Rows) { Filter = row => ((ResultRow)row).Module == name };
        CleanCommand = new RelayCommand(async () => await main.CleanAsync(Selected()),
            () => !main.IsBusy && Selected().Count > 0);
        Refresh();
    }

    public string Name { get; }
    public MainViewModel Main { get; }
    public ICollectionView Rows { get; }
    public ICommand CleanCommand { get; }
    public string SelectionText { get => _selectionText; private set => Set(ref _selectionText, value); }

    public void Refresh()
    {
        List<ResultRow> selected = Selected();
        SelectionText = selected.Count == 0
            ? "Nada seleccionado"
            : $"{selected.Count} seleccionados · hasta {SizeText.Format(selected.Sum(r => r.Result.RecoverableBytes))}";
    }

    private List<ResultRow> Selected() => Main.Rows.Where(r => r.Module == Name && r.IsSelected).ToList();
}
