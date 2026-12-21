using System.Globalization;

namespace LiberaPC.App;

public static class SizeText
{
    private static readonly CultureInfo Spanish = CultureInfo.GetCultureInfo("es-ES");

    /// <summary>Tamaño de una selección, sin prometer a Windows lo que se queda dentro de Docker.</summary>
    public static string ForSelection(IReadOnlyCollection<ResultRow> rows)
    {
        long windows = rows.Where(r => r.Result.FreesWindowsSpace).Sum(r => r.Result.RecoverableBytes);
        long docker = rows.Where(r => !r.Result.FreesWindowsSpace).Sum(r => r.Result.RecoverableBytes);
        if (docker == 0) return $"hasta {Format(windows)}";
        string inDocker = $"hasta {Format(docker)} dentro de Docker (Windows no lo recupera hasta compactar)";
        return windows == 0 ? inDocker : $"hasta {Format(windows)} y {inDocker}";
    }

    /// <summary>Con base 1024, igual que el Explorador de Windows.</summary>
    public static string Format(long bytes)
    {
        const double kb = 1024, mb = kb * 1024, gb = mb * 1024;
        return bytes switch
        {
            >= (long)gb => string.Create(Spanish, $"{bytes / gb:N1} GB"),
            >= (long)mb => string.Create(Spanish, $"{bytes / mb:N0} MB"),
            > 0 => string.Create(Spanish, $"{Math.Ceiling(bytes / kb):N0} KB"),
            _ => "0",
        };
    }
}
