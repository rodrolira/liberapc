using System.ComponentModel;
using System.Windows;
using LiberaPC.Core.Cleaning;

namespace LiberaPC.App;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        DataContext = new MainViewModel(CleanupService.ForThisPc(), ConfirmWindow.Ask);
    }

    /// <summary>Cerrar a mitad de una limpieza perdería el registro y dejaría la herramienta trabajando sola.</summary>
    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (DataContext is not MainViewModel { IsCleaning: true } main) return;
        e.Cancel = true;
        main.CloseAfterCleaning(Close);
    }
}
