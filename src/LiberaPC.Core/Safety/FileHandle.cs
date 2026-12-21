using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace LiberaPC.Core.Safety;

internal readonly record struct FileId(uint Volume, ulong Index);

/// <summary>
/// Archivo o carpeta abierto sin seguir enlaces. Validar y borrar sobre el mismo identificador
/// evita que alguien cambie la ruta entre la comprobación y el borrado.
/// </summary>
internal sealed class FileHandle : IDisposable
{
    private const uint AccessDelete = 0x00010000, AccessReadAttributes = 0x80;
    private const uint ShareNone = 0, ShareAll = 7;
    private const uint OpenExisting = 3;
    private const uint BackupSemantics = 0x02000000, OpenReparsePoint = 0x00200000;
    private const int FileStandardInfo = 1, FileDispositionInfo = 4;
    private const string LongPrefix = @"\\?\";

    private readonly SafeFileHandle _handle;

    private string? _realPath;

    /// <summary>Válida solo mientras el archivo sigue abierto.</summary>
    public string RealPath => _realPath ??= ReadRealPath(_handle);
    public FileAttributes Attributes { get; }
    public long Size { get; }
    /// <summary>Lo que ocupa en disco; menor que Size en archivos comprimidos o dispersos.</summary>
    public long DiskSize { get; }
    public uint LinkCount { get; }
    public FileId Id { get; }
    public DateTime LastWriteUtc { get; }
    /// <summary>La más reciente entre creación y modificación: descomprimir conserva fechas viejas.</summary>
    public DateTime NewestUtc { get; }

    public bool IsLink => Attributes.HasFlag(FileAttributes.ReparsePoint);
    public bool IsDirectory => Attributes.HasFlag(FileAttributes.Directory);

    private FileHandle(SafeFileHandle handle)
    {
        _handle = handle;
        if (!GetFileInformationByHandle(handle, out Info info)) throw new Win32Exception();
        Attributes = (FileAttributes)info.Attributes;
        Size = (long)(((ulong)info.SizeHigh << 32) | info.SizeLow);
        if (!GetFileInformationByHandleEx(handle, FileStandardInfo, out Standard standard, (uint)Marshal.SizeOf<Standard>()))
            throw new Win32Exception();
        DiskSize = Math.Min(Size, standard.AllocationSize);
        LinkCount = info.Links;
        Id = new FileId(info.Volume, ((ulong)info.IndexHigh << 32) | info.IndexLow);
        LastWriteUtc = info.Written.ToUtc();
        DateTime created = info.Created.ToUtc();
        NewestUtc = created > LastWriteUtc ? created : LastWriteUtc;
    }

    /// <summary>Abre para mirar, sin molestar a otros programas.</summary>
    public static FileHandle OpenToInspect(string path) => Open(path, AccessReadAttributes, ShareAll);

    /// <summary>Abre en exclusiva para borrar. Falla si otro programa lo está usando.</summary>
    public static FileHandle OpenToDelete(string path) =>
        Open(path, AccessReadAttributes | AccessDelete, ShareNone);

    /// <summary>Se borra al cerrar. Windows rechaza archivos de solo lectura y carpetas no vacías.</summary>
    public void MarkForDeletion()
    {
        byte delete = 1;
        if (!SetFileInformationByHandle(_handle, FileDispositionInfo, ref delete, sizeof(byte)))
            throw new Win32Exception();
    }

    public void Dispose() => _handle.Dispose();

    /// <summary>Expande nombres cortos (USUARI~1) sin resolver enlaces.</summary>
    public static string ToLongPath(string path)
    {
        char[] buffer = new char[32768];
        uint length = GetLongPathNameW(LongPrefix + path, buffer, (uint)buffer.Length);
        return length == 0 || length >= buffer.Length ? path : StripPrefix(new string(buffer, 0, (int)length));
    }

    /// <summary>Solo devuelve false si Windows confirma que no existe. Evita excepciones, que aquí serían lentas.</summary>
    public static bool MayExist(string path)
    {
        const uint invalid = uint.MaxValue;
        const int fileNotFound = 2, pathNotFound = 3, notADirectory = 267;
        return GetFileAttributesW(LongPrefix + path) != invalid
            || Marshal.GetLastPInvokeError() is not (fileNotFound or pathNotFound or notADirectory);
    }

    private static FileHandle Open(string path, uint access, uint share)
    {
        // El prefijo impide que Windows normalice la ruta a otra distinta.
        SafeFileHandle handle = CreateFileW(LongPrefix + path, access, share, 0, OpenExisting,
            BackupSemantics | OpenReparsePoint, 0);
        if (handle.IsInvalid)
        {
            var error = new Win32Exception();
            handle.Dispose();
            throw error;
        }
        try { return new FileHandle(handle); }
        catch { handle.Dispose(); throw; }
    }

    private static string ReadRealPath(SafeFileHandle handle)
    {
        char[] buffer = new char[512];
        uint length = GetFinalPathNameByHandleW(handle, buffer, (uint)buffer.Length, 0);
        if (length >= buffer.Length)
        {
            buffer = new char[length + 1];
            length = GetFinalPathNameByHandleW(handle, buffer, (uint)buffer.Length, 0);
        }
        if (length == 0 || length >= buffer.Length) throw new Win32Exception();
        return StripPrefix(new string(buffer, 0, (int)length));
    }

    private static string StripPrefix(string path) =>
        path.StartsWith(LongPrefix, StringComparison.Ordinal) ? path[LongPrefix.Length..] : path;

    [StructLayout(LayoutKind.Sequential)]
    private struct FileTime
    {
        public uint Low, High;
        /// <summary>Una fecha corrupta se convierte en la máxima, y así cuenta como reciente.</summary>
        public readonly DateTime ToUtc() => DateTime.FromFileTimeUtc(
            (long)Math.Min(((ulong)High << 32) | Low, (ulong)DateTime.MaxValue.ToFileTimeUtc()));
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Info
    {
        public uint Attributes;
        public FileTime Created, Accessed, Written;
        public uint Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Standard
    {
        public long AllocationSize, EndOfFile;
        public uint Links;
        public byte DeletePending, Directory;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetFileInformationByHandleEx(SafeFileHandle handle, int infoClass, out Standard info, uint size);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string name, uint access, uint share, nint security,
        uint disposition, uint flags, nint template);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle handle, out Info info);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetFinalPathNameByHandleW(SafeFileHandle handle, [Out] char[] path, uint size, uint flags);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetFileAttributesW(string path);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetLongPathNameW(string path, [Out] char[] longPath, uint size);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetFileInformationByHandle(SafeFileHandle handle, int infoClass, ref byte info, uint size);
}
