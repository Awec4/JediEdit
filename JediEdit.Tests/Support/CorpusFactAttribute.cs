using Xunit.Abstractions;
using Xunit.Sdk;

namespace JediEdit.Tests;

/// <summary>Fact that is reported as skipped when no game files are available. Tagged
/// <c>Category=Corpus</c> so quick runs can filter it out.</summary>
[TraitDiscoverer(CorpusTraitDiscoverer.TypeName, CorpusTraitDiscoverer.AssemblyName)]
public sealed class CorpusFactAttribute : FactAttribute, ITraitAttribute
{
    public CorpusFactAttribute()
    {
        if (!Corpus.Available) Skip = $"No game files in ExampleFiles or {Corpus.SettingsFileName}.";
    }
}

public sealed class CorpusTraitDiscoverer : ITraitDiscoverer
{
    internal const string TypeName = "JediEdit.Tests.CorpusTraitDiscoverer";
    internal const string AssemblyName = "JediEdit.Tests";

    public IEnumerable<KeyValuePair<string, string>> GetTraits(IAttributeInfo traitAttribute) =>
        [new("Category", "Corpus")];
}
