using Xunit;
using Xunit.Abstractions;
using Xunit.Sdk;

namespace JediEdit.Tests;

/// <summary>Fact that is reported as skipped (with a clear reason) when the
/// gitignored ExampleFiles corpus is not available on the machine. Tagged
/// <c>Category=Corpus</c> so quick runs can filter it out.</summary>
[TraitDiscoverer(CorpusTraitDiscoverer.TypeName, CorpusTraitDiscoverer.AssemblyName)]
public sealed class CorpusFactAttribute : FactAttribute, ITraitAttribute
{
    private string? _archive;

    public CorpusFactAttribute() => Skip = CorpusSkip.Reason(null);

    /// <summary>A pk3 the test needs; the test is also skipped when it is missing.</summary>
    public string? Archive
    {
        get => _archive;
        set => Skip = CorpusSkip.Reason(_archive = value);
    }
}

/// <summary>Theory counterpart of <see cref="CorpusFactAttribute"/>.</summary>
[TraitDiscoverer(CorpusTraitDiscoverer.TypeName, CorpusTraitDiscoverer.AssemblyName)]
public sealed class CorpusTheoryAttribute : TheoryAttribute, ITraitAttribute
{
    private string? _archive;

    public CorpusTheoryAttribute() => Skip = CorpusSkip.Reason(null);

    /// <inheritdoc cref="CorpusFactAttribute.Archive"/>
    public string? Archive
    {
        get => _archive;
        set => Skip = CorpusSkip.Reason(_archive = value);
    }
}

internal static class CorpusSkip
{
    public static string? Reason(string? archive)
    {
        if (!TestPaths.ExampleFilesAvailable) return "ExampleFiles corpus is not present (gitignored).";
        return archive != null && CorpusArchives.Find(archive) == null
            ? $"Corpus archive {archive} was not found in ExampleFiles or {CorpusArchives.SettingsFileName}."
            : null;
    }
}

public sealed class CorpusTraitDiscoverer : ITraitDiscoverer
{
    internal const string TypeName = "JediEdit.Tests.CorpusTraitDiscoverer";
    internal const string AssemblyName = "JediEdit.Tests";

    public IEnumerable<KeyValuePair<string, string>> GetTraits(IAttributeInfo traitAttribute) =>
        [new("Category", "Corpus")];
}
