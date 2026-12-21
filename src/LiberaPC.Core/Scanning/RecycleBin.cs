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

    [StructLayout(LayoutKind.Sequential)]
    private struct QueryInfo
    {
        public int StructSize;
        public long Size, Count;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHQueryRecycleBinW(string? root, ref QueryInfo info);
}
