using System.Runtime.InteropServices;

namespace LiberaPC.Core;

/// <summary>Carpetas conocidas de Windows que .NET no ofrece. Solo consulta.</summary>
internal static class KnownFolders
{
    public static readonly Guid Downloads = new("374DE290-123F-4565-9164-39C4925E467B");

    /// <summary>Ruta actual, o cadena vacía si no existe.</summary>
    public static string Get(Guid folder)
    {
        int result = SHGetKnownFolderPath(in folder, 0, 0, out nint buffer);
        try { return result == 0 ? Marshal.PtrToStringUni(buffer) ?? "" : ""; }
        finally { Marshal.FreeCoTaskMem(buffer); }
    }

    [DllImport("shell32.dll")]
    private static extern int SHGetKnownFolderPath(in Guid folder, uint flags, nint token, out nint path);
}
