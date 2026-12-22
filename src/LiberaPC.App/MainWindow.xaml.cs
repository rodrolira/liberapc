using System.ComponentModel;
using System.Windows;
using LiberaPC.Core.Cleaning;
using LiberaPC.Core.Programs;

namespace LiberaPC.App;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        DataContext = new MainViewModel(CleanupService.ForThisPc(), ConfirmWindow.Ask, Uninstaller.ForThisPc(), ConfirmUninstall);
        Loaded += async (_, _) => await ((MainViewModel)DataContext).LoadHistoryAsync();
    }

    private bool ConfirmUninstall(InstalledProgram program) => MessageBox.Show(this,
        $"Se abrirá el desinstalador oficial de {program.Name}.\n\n{program.Consequence}\n\n¿Continuar?",
        "Confirmar desinstalación", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;

    /// <summary>Cerrar a mitad de una limpieza perdería el registro y dejaría la herramienta trabajando sola.</summary>
    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (DataContext is not MainViewModel { IsCleaning: true } main) return;
        e.Cancel = true;
        main.CloseAfterCleaning(Close);
    }
}
