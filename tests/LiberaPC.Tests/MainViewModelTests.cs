using System.Windows.Threading;
using LiberaPC.App;
using LiberaPC.Core.Cleaning;
using LiberaPC.Core.Programs;
using LiberaPC.Core.Scanning;

namespace LiberaPC.Tests;

[TestClass]
public sealed class MainViewModelTests
{
    private readonly TestFolder _folder = new();
    private int _binEmptied;
    private IReadOnlyList<ResultRow>? _asked;

    [TestCleanup]
    public void Cleanup() => _folder.Dispose();

    /// <summary>La única vía de borrado es una Papelera de imitación.</summary>
    private MainViewModel Main(bool confirm = false)
    {
        var service = new CleanupService(_folder.At("registros"), new ToolRunner(_folder.Root), () => 50, () => _binEmptied++);
        var main = new MainViewModel(service, rows => { _asked = rows; return confirm; },
            new Uninstaller(_folder.At("registros"), _ => Assert.Fail("No debe desinstalar")), _ => false);
        Add(main, TargetCatalog.Temporary, "pequeño", RiskLevel.Safe, 10);
        Add(main, TargetCatalog.Development, "grande", RiskLevel.Safe, 1000);
        Add(main, TargetCatalog.Temporary, "papelera", RiskLevel.Review, 50, CleanMethod.RecycleBin);
        Add(main, TargetCatalog.Claude, "protegido", RiskLevel.Protected, 5000, CleanMethod.None);
        Add(main, TargetCatalog.Development, "ausente", RiskLevel.Safe, 0, note: "No existe en este equipo");
        return main;
    }

    private static void Add(MainViewModel main, string module, string name, RiskLevel risk, long bytes,
        CleanMethod method = CleanMethod.SafeCleaner, string? note = null) =>
        main.Rows.Add(new ResultRow(new ScanResult(new ScanTarget(module, name, "", risk, "Nada.", method), bytes, note), () => { }));

    private static string[] Selected(MainViewModel main) => [.. main.Rows.Where(r => r.IsSelected).Select(r => r.Name).Order()];

    [TestMethod]
    public void SeleccionarLoSeguroNuncaMarcaLoDemas()
    {
        MainViewModel main = Main();
        main.Rows.Single(r => r.Name == "papelera").IsSelected = true;

        main.Temporary.SelectSafeCommand.Execute(null);
        CollectionAssert.AreEqual(new[] { "papelera", "pequeño" }, Selected(main), "solo su pestaña y sin quitar lo marcado a mano");

        main.Summary.SelectSafeCommand.Execute(null);
        CollectionAssert.AreEqual(new[] { "grande", "papelera", "pequeño" }, Selected(main));

        main.Summary.ClearCommand.Execute(null);
        Assert.IsEmpty(Selected(main));
    }

    [TestMethod]
    public void PrimeroLoQueSePuedeLimpiarYPorTamano()
    {
        MainViewModel main = Main();
        static string[] Names(System.ComponentModel.ICollectionView rows) => [.. rows.Cast<ResultRow>().Select(r => r.Name)];

        CollectionAssert.AreEqual(new[] { "grande", "papelera", "pequeño", "protegido", "ausente" }, Names(main.Summary.Rows));
        CollectionAssert.AreEqual(new[] { "papelera", "pequeño" }, Names(main.Temporary.Rows));
    }

    /// <summary>Como en la app, el código sigue en el mismo hilo después de cada await.</summary>
    private static void OnUiThread(Func<Task> action)
    {
        SynchronizationContext? previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        try
        {
            var frame = new DispatcherFrame();
            Task task = action();
            task.ContinueWith(_ => frame.Continue = false, TaskScheduler.FromCurrentSynchronizationContext());
            Dispatcher.PushFrame(frame);
            task.GetAwaiter().GetResult();
        }
        finally { SynchronizationContext.SetSynchronizationContext(previous); }
    }

    [TestMethod]
    public void SoloBorraSinSimulacionYConConfirmacion() => OnUiThread(async () =>
    {
        MainViewModel main = Main(confirm: false);
        List<ResultRow> bin = main.Rows.Where(r => r.Name == "papelera").ToList();

        await main.CleanAsync(bin);
        Assert.IsNull(_asked, "simular no pregunta");
        main.IsSimulation = false;
        await main.CleanAsync(bin);
        Assert.HasCount(1, _asked!);
        Assert.AreEqual(0, _binEmptied, "se respondió que no");

        MainViewModel accepts = Main(confirm: true);
        accepts.IsSimulation = false;
        await accepts.CleanAsync(accepts.Rows.Where(r => r.Name == "papelera").ToList());
        Assert.AreEqual(1, _binEmptied);
        Assert.IsTrue(accepts.IsSimulation, "la simulación vuelve a activarse");
        StringAssert.Contains(accepts.History, "1 limpieza");
    });
}
