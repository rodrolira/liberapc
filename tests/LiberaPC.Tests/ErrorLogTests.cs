using LiberaPC.Core.Cleaning;

namespace LiberaPC.Tests;

[TestClass]
public sealed class ErrorLogTests
{
    private readonly TestFolder _folder = new();

    [TestCleanup]
    public void Cleanup() => _folder.Dispose();

    [TestMethod]
    public void AnotaCadaErrorSinPerderLosAnteriores()
    {
        string logs = _folder.At("registros");
        string? path = ErrorLog.Write(logs, new InvalidOperationException("primero", new IOException("causa")));
        ErrorLog.Write(logs, new InvalidOperationException("segundo"));

        string text = File.ReadAllText(path!);
        foreach (string expected in new[] { "primero", "causa", "segundo" }) StringAssert.Contains(text, expected);
    }

    [TestMethod]
    public void SiNoPuedeEscribirNoProvocaOtroError() =>
        Assert.IsNull(ErrorLog.Write(_folder.File("es-un-archivo"), new InvalidOperationException()));
}
