namespace JediEdit.Tests;

public static class TestPaths
{
    public static string RepoRoot { get; } = FindRepoRoot();

    public static string Fixture(string name) => Path.Combine(RepoRoot, "JediEdit.Tests", "Fixtures", name);

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "JediEdit.sln"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException(
            "Could not locate the JediEdit repository root (JediEdit.sln missing).");
    }
}
