using System.Runtime.InteropServices;

namespace LiberaPC.Core.Scanning;

public static class RecycleBin
{
    /// <summary>Tamaño de la Papelera del usuario en todos los discos. Solo consulta.</summary>
    public static long GetSize()
    {
        var info = new QueryInfo { StructSize = Marshal.SizeOf<QueryInfo>() };
        Marshal.ThrowExceptionForHR(SHQueryRecycleBinW(null, ref info));
        return info.Size;
    }

    /// <summary>Vacía la Papelera para siempre. Llamar solo tras la confirmación del usuario.</summary>
    internal static void Empty()
    {
        const uint noConfirmation = 1, noProgress = 2, noSound = 4;
        if (GetSize() == 0) return;
        Marshal.ThrowExceptionForHR(SHEmptyRecycleBinW(0, null, noConfirmation | noProgress | noSound));
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHEmptyRecycleBinW(nint window, string? root, uint flags);

    [StructLayout(LayoutKind.Sequential)]
    private struct QueryInfo
    {
        public int StructSize;
        public long Size, Count;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHQueryRecycleBinW(string? root, ref QueryInfo info);
}
