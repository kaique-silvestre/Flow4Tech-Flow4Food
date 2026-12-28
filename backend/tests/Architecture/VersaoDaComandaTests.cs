using Xunit;

namespace Flow4Tech.Architecture.Tests;

/// <summary>
/// F4-0382: a versioned write of a comanda goes through <c>VersaoDaComanda.AvancarAsync</c>, which also requires the version sent to be the version the handler READ. A handler that calls the store's
/// <c>AvancarVersaoAsync</c> directly decides on data read before the lock and lets a request sent with the next version through (a comanda closed with consumption and no payment).
/// </summary>
public sealed class VersaoDaComandaTests
{
    [Fact]
    public void Only_the_version_door_calls_the_versioned_bump_of_the_store()
    {
        var application = Path.Combine(ModuleGraph.BackendRoot(), "src");
        var files = Directory.EnumerateFiles(application, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal) && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .ToList();
        var callers = files
            .Where(f => File.ReadAllText(f).Contains(".AvancarVersaoAsync(", StringComparison.Ordinal))
            .Select(f => Path.GetFileName(f))
            .ToList();

        Assert.True(files.Count > 100, "the scan found the backend sources");
        Assert.Equal(["VersaoDaComanda.cs"], callers);
    }
}
