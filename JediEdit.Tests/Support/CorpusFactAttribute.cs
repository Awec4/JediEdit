using System.Runtime.CompilerServices;
using Xunit.v3;

namespace JediEdit.Tests;

/// <summary>Fact that is reported as skipped when no game files are available. Tagged
/// <c>Category=Corpus</c> so quick runs can filter it out.</summary>
public sealed class CorpusFactAttribute : FactAttribute, ITraitAttribute
{
    public CorpusFactAttribute(
        [CallerFilePath] string? sourceFilePath = null,
        [CallerLineNumber] int sourceLineNumber = -1) : base(sourceFilePath, sourceLineNumber)
    {
        if (!Corpus.Available) Skip = $"No game files in ExampleFiles or {Corpus.SettingsFileName}.";
    }

    public IReadOnlyCollection<KeyValuePair<string, string>> GetTraits() =>
        [new("Category", "Corpus")];
}
