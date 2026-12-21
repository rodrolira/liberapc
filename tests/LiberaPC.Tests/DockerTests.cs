using System.Collections.Concurrent;
using LiberaPC.Core.Cleaning;
using LiberaPC.Core.Scanning;

namespace LiberaPC.Tests;

/// <summary>Docker nunca se ejecuta de verdad en las pruebas.</summary>
[TestClass]
public sealed class DockerTests
{
    private const string Running = """
        {"Active":"1","Reclaimable":"1.5GB (75%)","Size":"2GB","TotalCount":"3","Type":"Images"}
        {"Active":"0","Reclaimable":"0B","Size":"12.5kB","TotalCount":"1","Type":"Containers"}
        {"Active":"1","Reclaimable":"0B (0%)","Size":"300MB","TotalCount":"2","Type":"Local Volumes"}
        {"Active":"0","Reclaimable":"400MB","Size":"500MB","TotalCount":"9","Type":"Build Cache"}
        """;

    private sealed class FakeDocker(ToolResult result, bool installed = true) : IToolRunner
    {
        public ConcurrentQueue<string> Commands { get; } = new();
        public string? Find(string tool) => installed ? tool : null;

        public Task<ToolResult> RunAsync(string executable, ToolCommand command, CancellationToken cancel)
        {
            Commands.Enqueue(command.ToString());
            return Task.FromResult(result);
        }
    }

    private readonly TestFolder _folder = new();

    [TestCleanup]
    public void Cleanup() => _folder.Dispose();

    private Task<IReadOnlyList<ScanResult>> Scan(FakeDocker docker) => DockerScanner.ScanAsync(
        DockerScanner.Targets(new UserFolders("", _folder.Root, "", "")), docker, CancellationToken.None);

    [TestMethod]
    public void InterpretaLasUnidadesDeDocker()
    {
        Assert.AreEqual(new DockerScanner.Usage(2_000_000_000, 12_500, 300_000_000, 500_000_000, 400_000_000), DockerScanner.Parse(Running));
        Assert.IsNull(DockerScanner.Parse(""));
        Assert.IsNull(DockerScanner.Parse("""{"Type":"Images","Size":"raro","Reclaimable":"0B"}"""));
    }

    [TestMethod]
    public async Task SoloDejaLimpiarLaCacheYNoLaSumaALoRecuperableEnWindows()
    {
        _folder.File(@"Docker\wsl\disk\docker_data.vhdx", 5000);
        IReadOnlyList<ScanResult> results = await Scan(new FakeDocker(new ToolResult(0, Running)));

        ScanResult cleanable = results.Single(r => r.CanClean);
        Assert.AreEqual(CleanMethod.DockerBuildCache, cleanable.Target.Method);
        Assert.AreEqual(400_000_000, cleanable.RecoverableBytes);
        Assert.IsFalse(cleanable.FreesWindowsSpace);
        Assert.AreEqual(5000, results[^1].RecoverableBytes);
        Assert.AreEqual(0, results[1].RecoverableBytes, "el espacio vacío no puede ser negativo");
    }

    [TestMethod]
    public async Task SinDockerEnMarchaMuestraSoloElDisco()
    {
        _folder.File(@"Docker\wsl\disk\docker_data.vhdx", 5000);
        IReadOnlyList<ScanResult> results = await Scan(new FakeDocker(new ToolResult(1, "error")));
        Assert.IsTrue(results.Take(5).All(r => r.Note is not null));
        Assert.AreEqual(5000, results[^1].RecoverableBytes);
        Assert.IsNull(results[^1].Note);
    }

    [TestMethod]
    public async Task LimpiarEjecutaSoloLaCacheDelDockerLocal()
    {
        ScanResult cache = (await Scan(new FakeDocker(new ToolResult(0, Running))))[0];
        var docker = new FakeDocker(new ToolResult(0, ""));
        var service = new CleanupService(_folder.At("registros"), docker, () => 0, () => Assert.Fail());

        await service.CleanAsync([cache]);
        Assert.IsEmpty(docker.Commands);

        CleanupReport report = await service.CleanAsync([cache], simulate: false, confirmed: true);
        Assert.AreEqual("docker --context desktop-linux builder prune --builder desktop-linux --all --force", docker.Commands.Single());
        Assert.AreEqual(0, report.FreedBytes);
    }

    [TestMethod]
    public async Task NoLimpiaElementosInformativos()
    {
        ScanResult empty = (await Scan(new FakeDocker(new ToolResult(0, Running))))[1];
        var service = new CleanupService(_folder.At("registros"), new FakeDocker(new ToolResult(0, "")), () => 0, () => Assert.Fail());
        Assert.IsFalse((await service.CleanAsync([empty], false, true)).Outcomes.Single().Succeeded);
    }
}
