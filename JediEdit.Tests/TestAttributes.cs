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

/// <summary>Fact that is skipped when the sibling mbii-foundry checkout used
/// for regeneration/idempotency checks is not present.</summary>
public sealed class FoundryFactAttribute : FactAttribute
{
    public FoundryFactAttribute()
    {
        if (TestPaths.FoundryDirectory == null)
        {
            Skip = "Sibling mbii-foundry checkout is not present.";
        }
    }
}

/// <summary>Fact requiring both the mbii-foundry checkout and the ExampleFiles
/// corpus (enum vendoring merges corpus-attested tokens).</summary>
public sealed class VendorFactAttribute : FactAttribute
{
    public VendorFactAttribute()
    {
        if (TestPaths.FoundryDirectory == null)
        {
            Skip = "Sibling mbii-foundry checkout is not present.";
        }
        else if (!TestPaths.ExampleFilesAvailable)
        {
            Skip = "ExampleFiles corpus is not present (needed to reproduce corpus-attested enum tokens).";
        }
    }
}
