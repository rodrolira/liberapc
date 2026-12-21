using LiberaPC.Core.Safety;

namespace LiberaPC.Core.Cleaning;

/// <summary>Registro en texto de una limpieza. Se escribe sobre la marcha por si la app se cierra.</summary>
internal sealed class CleanupLog : IDisposable
{
    private readonly StreamWriter _writer;

    public string FilePath { get; }

    public CleanupLog(string folder, bool simulated)
    {
        Directory.CreateDirectory(folder);
        string kind = simulated ? "simulacion" : "limpieza";
        FilePath = Path.Join(folder, $"{kind}-{DateTime.Now:yyyyMMdd-HHmmss-fff}.txt");
        _writer = new StreamWriter(FilePath) { AutoFlush = true };
        Write(simulated ? "SIMULACIÓN: no se borró nada." : "LIMPIEZA REAL.");
    }

    public void Start(string name) => Write($"\n== {name} ==");

    public void Add(CleanupOutcome outcome, IEnumerable<CleanItem> processed)
    {
        string verb = outcome.Simulated ? "Se borraría" : "Borrado";
        Write($"{outcome.FreedBytes:N0} bytes. {outcome.Detail}");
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
