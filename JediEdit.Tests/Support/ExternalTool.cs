namespace JediEdit.Tests;

/// <summary>Optional converters for tests that run the real program. Each test is skipped, not
/// replaced by a simulated run, when its variable is not set.</summary>
internal static class ExternalTool
{
    internal static string Find(string variable)
    {
        string? path = Environment.GetEnvironmentVariable(variable);
        if (string.IsNullOrEmpty(path)) Assert.Skip($"Set {variable} to the absolute path of a trusted executable");
        Assert.True(Path.IsPathFullyQualified(path) && File.Exists(path), $"{variable} does not name an existing file.");
        return path;
    }
}
