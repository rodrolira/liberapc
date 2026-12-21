using System.Globalization;

namespace LiberaPC.App;

public static class SizeText
{
    private static readonly CultureInfo Spanish = CultureInfo.GetCultureInfo("es-ES");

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
