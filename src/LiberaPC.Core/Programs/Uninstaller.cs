using System.ComponentModel;
using System.Diagnostics;
using LiberaPC.Core.Cleaning;
using LiberaPC.Core.Scanning;

namespace LiberaPC.Core.Programs;

/// <summary>Abre el desinstalador oficial. LiberaPC no borra archivos de programas ni toca el registro.</summary>
public sealed class Uninstaller(string logFolder, Action<UninstallCommand> open)
{
    private const int CancelledByUser = 1223;

    public static Uninstaller ForThisPc() => new(CleanupService.DefaultLogFolder, Open);

    /// <summary>Devuelve la frase para el usuario. Por defecto solo simula.</summary>
    public string Uninstall(InstalledProgram program, bool simulate = true, bool confirmed = false)
    {
        if (program.Risk == RiskLevel.Protected || program.Command is not { } command)
            throw new InvalidOperationException("LiberaPC no desinstala este programa.");
        if (simulate) return $"Simulación: se abriría {command}. No se ha desinstalado nada.";
        if (!confirmed) throw new InvalidOperationException("Desinstalar necesita la confirmación del usuario.");

        try
        {
            open(command);
        }
        catch (Win32Exception e) when (e.NativeErrorCode == CancelledByUser)
        {
            return Log(program, "No se concedió el permiso de administrador: no se ha desinstalado nada.");
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or FileNotFoundException)
        {
            return Log(program, $"No se pudo abrir el desinstalador: {e.Message}");
        }
        return Log(program, $"Se abrió el desinstalador de {program.Name}. Termina allí y después actualiza la lista.");
    }

    private string Log(InstalledProgram program, string message)
    {
        try
        {
            Directory.CreateDirectory(logFolder);
            File.AppendAllText(Path.Join(logFolder, "desinstalaciones.txt"),
                $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {program.Name}: {message} [{program.Command}]{Environment.NewLine}");
            return message;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return message + " No se pudo anotar en el registro.";
        }
    }

    /// <summary>Con el shell, Windows pide elevación solo si ese desinstalador la necesita.</summary>
    private static void Open(UninstallCommand command) => Process.Start(new ProcessStartInfo(command.Executable, command.Arguments)
    {
        UseShellExecute = true,
        WorkingDirectory = Path.GetDirectoryName(command.Executable),
    })?.Dispose();
}
