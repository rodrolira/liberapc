namespace LiberaPC.Core.Cleaning;

/// <summary>Anota los errores inesperados en este PC. No se envían a ninguna parte.</summary>
public static class ErrorLog
{
    /// <summary>Devuelve la ruta del registro, o null si no se pudo escribir.</summary>
    public static string? Write(string folder, Exception error)
    {
        try
        {
            Directory.CreateDirectory(folder);
            string path = Path.Join(folder, "errores.txt");
            string version = typeof(ErrorLog).Assembly.GetName().Version?.ToString(3) ?? "";
            File.AppendAllText(path, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} LiberaPC {version}{Environment.NewLine}{error}{Environment.NewLine}{Environment.NewLine}");
            return path;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
