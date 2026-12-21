using System.Collections.ObjectModel;
using System.Windows.Input;
using LiberaPC.App.Mvvm;

namespace LiberaPC.App.Entries;

/// <summary>Pestaña con una lista que se carga con su propio botón.</summary>
public abstract class EntriesViewModel : ObservableObject
{
    protected EntriesViewModel(MainViewModel main)
    {
        Main = main;
        LoadCommand = new RelayCommand(async () => await main.RunAsync(LoadAsync), () => !main.IsBusy);
    }

    public abstract string Name { get; }
    public abstract string Hint { get; }
    public abstract string LoadText { get; }
    /// <summary>Con la primera letra como tecla de acceso.</summary>
    public string AccessLoadText => "_" + LoadText;
    /// <summary>Solo tiene sentido si la pestaña puede cambiar algo.</summary>
    public virtual bool ShowsSimulation => false;
    public MainViewModel Main { get; }
    public ICommand LoadCommand { get; }
    public ObservableCollection<EntryRow> Rows { get; } = [];

    /// <summary>Rellena la lista y devuelve la frase final para el usuario.</summary>
    protected abstract Task<string> LoadAsync(CancellationToken cancel);

    protected void Show(IEnumerable<EntryRow> rows)
    {
        Rows.Clear();
        foreach (EntryRow row in rows) Rows.Add(row);
    }
}
