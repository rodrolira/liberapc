using LiberaPC.Core.Safety;

namespace LiberaPC.Core.Cleaning;

/// <param name="Count">Limpiezas reales que liberaron algo; las simulaciones no cuentan.</param>
public sealed record CleanupHistory(int Count, long FreedBytes);

/// <summary>Registro en texto de una limpieza. Se escribe sobre la marcha por si la app se cierra.</summary>
internal sealed class CleanupLog : IDisposable
{
    private const string RealHeader = "LIMPIEZA REAL.", RealPrefix = "limpieza";
    private readonly StreamWriter _writer;

    public string FilePath { get; }

    public CleanupLog(string folder, bool simulated)
    {
        Directory.CreateDirectory(folder);
        string kind = simulated ? "simulacion" : RealPrefix;
        FilePath = Path.Join(folder, $"{kind}-{DateTime.Now:yyyyMMdd-HHmmss-fff}.txt");
        _writer = new StreamWriter(FilePath) { AutoFlush = true };
        Write(simulated ? "SIMULACIÓN: no se borró nada." : RealHeader);
    }

    /// <summary>Suma lo liberado según los registros que haya. Solo lee.</summary>
    // ponytail: relee todos los registros; si llegan a pesar mucho, guardar el total aparte.
    public static CleanupHistory ReadHistory(string folder)
    {
        int count = 0;
        long bytes = 0;
        if (!Directory.Exists(folder)) return new CleanupHistory(0, 0);
        foreach (string file in Directory.EnumerateFiles(folder, RealPrefix + "-*.txt"))
        {
            try
            {
                long freed = SumFreed(File.ReadLines(file));
                if (freed == 0) continue;
                bytes += freed;
                count++;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Un registro ilegible no impide sumar los demás.
            }
        }
        return new CleanupHistory(count, bytes);
    }

    /// <summary>La cifra va justo después de cada título «== nombre ==», con separadores de miles.</summary>
    private static long SumFreed(IEnumerable<string> lines)
    {
        long total = 0;
        bool afterTitle = false;
        foreach (string line in lines)
        {
            int end = line.IndexOf(" bytes.", StringComparison.Ordinal);
            if (afterTitle && end > 0 && long.TryParse(string.Concat(line[..end].Where(char.IsAsciiDigit)), out long freed)) total += freed;
            afterTitle = line.StartsWith("== ", StringComparison.Ordinal);
        }
        return total;
    }

    public void Start(string name) => Write($"\n== {name} ==");

    public void Add(CleanupOutcome outcome, IEnumerable<CleanItem> processed)
    {
        string verb = outcome.Simulated ? "Se borraría" : "Borrado";
        Write($"{outcome.FreedBytes:N0} bytes. {outcome.Detail}");
        if (outcome.ToolOutput is { } output) Write(output);
        // De una vez: con decenas de miles de líneas, vaciar en cada una sería lento.
        Write(string.Join(Environment.NewLine, processed.Select(i => $"{verb}: {i.Path}")
            .Concat(outcome.Skipped.Select(s => $"Saltado ({s.Reason}): {s.Path}"))));
    }

    /// <summary>Si el disco se llena a mitad, la limpieza sigue: es justo lo que lo soluciona.</summary>
    public void Write(string text)
    {
        try { _writer.WriteLine(text); }
        catch (IOException) { HasGaps = true; }
    }

    public bool HasGaps { get; private set; }

    public void Dispose()
    {
        try { _writer.Dispose(); }
        catch (IOException) { HasGaps = true; }
    }
}
