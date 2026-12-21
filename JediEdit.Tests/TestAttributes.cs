using Xunit;

namespace JediEdit.Tests;

/// <summary>Fact that is reported as skipped (with a clear reason) when the
/// gitignored ExampleFiles corpus is not available on the machine.</summary>
public sealed class CorpusFactAttribute : FactAttribute
{
    public CorpusFactAttribute()
    {
        if (!TestPaths.ExampleFilesAvailable)
        {
            Skip = "ExampleFiles corpus is not present (gitignored).";
        }
    }
}

/// <summary>Theory counterpart of <see cref="CorpusFactAttribute"/>.</summary>
public sealed class CorpusTheoryAttribute : TheoryAttribute
{
    public CorpusTheoryAttribute()
    {
        if (!TestPaths.ExampleFilesAvailable)
        {
            Skip = "ExampleFiles corpus is not present (gitignored).";
        }
    }
}

