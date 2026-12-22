using System.Windows;
using LiberaPC.Core.Cleaning;

namespace LiberaPC.App;

public partial class App : Application
{
    public App() => AppDomain.CurrentDomain.UnhandledException += (_, e) => Explain((Exception)e.ExceptionObject);

    /// <summary>La app se cierra igualmente: tras un error desconocido no es seguro seguir borrando.</summary>
    private static void Explain(Exception error)
    {
        string? log = ErrorLog.Write(CleanupService.DefaultLogFolder, error);
        MessageBox.Show(
            $"LiberaPC tiene que cerrarse por un error inesperado:\n\n{error.Message}\n\n" +
            (log is null ? "No se pudo guardar el detalle." : $"El detalle está en:\n{log}"),
            "LiberaPC", MessageBoxButton.OK, MessageBoxImage.Error);
    }
}
