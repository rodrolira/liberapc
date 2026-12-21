using System.Windows;

namespace LiberaPC.App;

public partial class ConfirmWindow : Window
{
    private ConfirmWindow(IReadOnlyList<ResultRow> rows)
    {
        InitializeComponent();
        Heading.Text = $"Vas a liberar hasta {SizeText.Format(rows.Sum(r => r.Result.RecoverableBytes))}";
        Items.ItemsSource = rows;
    }

    /// <summary>Devuelve true solo si el usuario pulsa el botón de borrar.</summary>
    public static bool Ask(IReadOnlyList<ResultRow> rows) =>
        new ConfirmWindow(rows) { Owner = Application.Current.MainWindow }.ShowDialog() == true;

    private void OnDelete(object sender, RoutedEventArgs e) => DialogResult = true;
}
