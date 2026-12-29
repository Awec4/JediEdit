using JediEdit.Services;
using Xunit;

namespace JediEdit.Tests;

/// <summary>AUD-23 template strictness. These checks run over the shipped templates
/// in the test suite only; production loading still tolerates unknown properties.</summary>
public class TemplateChecksTests : TempFolderTests
{
    private static string TemplatesRoot => Path.Combine(TestPaths.RepoRoot, "Templates");

    private static void AssertNoProblems(IReadOnlyList<string> problems) =>
        Assert.True(problems.Count == 0,
            $"{problems.Count} problem(s):\n" + string.Join("\n", problems.Take(50)));

    [Fact]
    public void ShippedTemplates_HaveNoUnknownProperties() =>
        AssertNoProblems(TemplateChecks.UnknownProperties(TemplatesRoot));

    [Fact]
    public void ShippedTemplates_HaveNoDanglingConditionsOrBrokenLimits()
    {
        var enums = TestApp.Enums();
        var templates = TestApp.Templates(enums).Templates;
        AssertNoProblems(TemplateChecks.Validate(templates, enums));
    }

    [Fact]
    public void ShippedRangeWithoutLimit_MatchesReviewedExceptions()
    {
        var exceptionsPath = Path.Combine(TestPaths.RepoRoot, "JediEdit.Tests", "TemplateRangeExceptions.txt");
        var expected = new SortedSet<string>(StringComparer.Ordinal);
        foreach (string raw in File.ReadAllLines(exceptionsPath))
        {
            string line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#'))
                continue;
            int comment = line.IndexOf("//", StringComparison.Ordinal);
            int idEnd = comment >= 0 ? comment : line.Length;
            string id = line[..idEnd].Trim();
            Assert.True(comment >= 0 && line[(comment + 2)..].Trim().Length > 0,
                $"Exception '{id}' needs a reason after //");
            Assert.True(expected.Add(id), $"Duplicate exception '{id}'");
        }

        var actual = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var template in TestApp.Templates().Templates)
            actual.UnionWith(TemplateChecks.RangeWithoutLimit(template));

        var missing = expected.Except(actual).ToArray();
        var extra = actual.Except(expected).ToArray();
        Assert.True(missing.Length == 0 && extra.Length == 0,
            $"Stale exceptions: [{string.Join(", ", missing)}]\n" +
            $"Range descriptions without a limit and without an exception: [{string.Join(", ", extra)}]\n" +
            $"All actual: [{string.Join(", ", actual)}]");
    }

    [Fact]
    public void UnknownProperty_IsReportedByChecksButStillLoadsInProduction()
    {
        string root = Path.Combine(_dir, "Templates");
        Directory.CreateDirectory(Path.Combine(root, "formats"));
        Directory.CreateDirectory(Path.Combine(root, "enums"));
        File.WriteAllText(Path.Combine(root, "formats", "example.json"), """
            {"Format":"example","Extensions":[".example"],
             "Fields":[{"Field":"count","Type":"int","Maxx":3}]}
            """);

        var problems = TemplateChecks.UnknownProperties(root);
        Assert.Contains(problems, p => p.Contains("Maxx"));

        var service = new TemplateService(Path.Combine(root, "formats"),
            new EnumDataService(Path.Combine(root, "enums")));
        Assert.Single(service.Templates);
        Assert.Empty(service.LoadProblems);
    }

    private EnumDataService EmptyEnums()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "enums"));
        return new EnumDataService(Path.Combine(_dir, "enums"));
    }

    private static FormatTemplate TemplateWith(params FieldTemplate[] fields) => new()
    {
        Format = "synthetic",
        Games = ["ja", "mb2"],
        Fields = fields.ToList()
    };

    [Fact]
    public void MissingEnum_IsReported()
    {
        var template = TemplateWith(new FieldTemplate { Field = "mode", Type = "enum", EnumRef = "nope" });
        var problems = TemplateChecks.Validate([template], EmptyEnums());
        Assert.Contains(problems, p => p.Contains("missing enum 'nope'"));
    }

    [Fact]
    public void ConditionOnMissingFieldForTheSameGame_IsReported()
    {
        var template = TemplateWith(
            new FieldTemplate { Field = "mbOnly", Games = ["mb2"] },
            new FieldTemplate
            {
                Field = "dependent",
                VisibleWhen = new FieldVisibilityCondition { Field = "mbOnly", NotEmpty = true }
            });
        var problems = TemplateChecks.Validate([template], EmptyEnums());
        Assert.Contains(problems, p => p.Contains("does not exist for game 'ja'"));
        Assert.DoesNotContain(problems, p => p.Contains("does not exist for game 'mb2'"));
    }

    [Fact]
    public void ConditionNoAllowedValueCanMeet_IsReported()
    {
        var template = TemplateWith(
            new FieldTemplate
            {
                Field = "mode", Type = "enum",
                StandaloneValues = [new EnumValue("on", "On"), new EnumValue("off", "Off")]
            },
            new FieldTemplate
            {
                Field = "dependent",
                VisibleWhen = new FieldVisibilityCondition { Field = "mode", Equal = "maybe" }
            });
        var problems = TemplateChecks.Validate([template], EmptyEnums());
        Assert.Contains(problems, p => p.Contains("cannot be met"));
    }

    [Fact]
    public void ConditionContradictingBlankClause_IsReported()
    {
        var template = TemplateWith(
            new FieldTemplate { Field = "mode", Type = "string" },
            new FieldTemplate
            {
                Field = "emptyButSet",
                VisibleWhen = new FieldVisibilityCondition { Field = "mode", Empty = true, Equal = "x" }
            },
            new FieldTemplate
            {
                Field = "nonEmptyButBlank",
                VisibleWhen = new FieldVisibilityCondition { Field = "mode", NotEmpty = true, Equal = "" }
            },
            new FieldTemplate
            {
                Field = "emptyChoice",
                VisibleWhen = new FieldVisibilityCondition { Field = "mode", Empty = true, Equal = "" }
            });
        var problems = TemplateChecks.Validate([template], EmptyEnums());
        Assert.Contains(problems, p => p.Contains("emptyButSet") && p.Contains("cannot be met"));
        Assert.Contains(problems, p => p.Contains("nonEmptyButBlank") && p.Contains("cannot be met"));
        Assert.DoesNotContain(problems, p => p.Contains("emptyChoice"));
    }

    [Fact]
    public void ConditionThroughAlias_IsCheckedForSatisfiability()
    {
        FieldTemplate Referenced() => new()
        {
            Field = "canonical", Aliases = ["alias"], Type = "enum",
            StandaloneValues = [new EnumValue("on", "On"), new EnumValue("off", "Off")]
        };
        FieldTemplate Dependent(string equal) => new()
        {
            Field = "dependent",
            VisibleWhen = new FieldVisibilityCondition { Field = "alias", Equal = equal }
        };

        var bad = TemplateChecks.Validate([TemplateWith(Referenced(), Dependent("maybe"))], EmptyEnums());
        Assert.Contains(bad, p => p.Contains("dependent") && p.Contains("cannot be met"));

        var good = TemplateChecks.Validate([TemplateWith(Referenced(), Dependent("on"))], EmptyEnums());
        Assert.DoesNotContain(good, p => p.Contains("dependent"));
    }

    [Fact]
    public void CompositeAndIndexedEnumConditions_AreNotFlaggedByNameSet()
    {
        WriteText("enums/modes.json", """
            {"Id":"modes","Values":[{"Value":"on","Label":"On"},{"Value":"off","Label":"Off"}]}
            """);
        var enums = new EnumDataService(Path.Combine(_dir, "enums"));
        var template = TemplateWith(
            new FieldTemplate { Field = "flags", Type = "enumFlags", EnumRef = "modes" },
            new FieldTemplate { Field = "flagsDependent",
                VisibleWhen = new FieldVisibilityCondition { Field = "flags", Equal = "on|off" } },
            new FieldTemplate { Field = "indexed", Type = "enum", EnumRef = "modes", StoreEnumIndex = true },
            new FieldTemplate { Field = "indexOk",
                VisibleWhen = new FieldVisibilityCondition { Field = "indexed", Equal = "1" } },
            new FieldTemplate { Field = "indexTooFar",
                VisibleWhen = new FieldVisibilityCondition { Field = "indexed", Equal = "9" } });
        var problems = TemplateChecks.Validate([template], enums);
        Assert.DoesNotContain(problems, p => p.Contains("flagsDependent"));
        Assert.DoesNotContain(problems, p => p.Contains("indexOk") && p.Contains("cannot be met"));
        Assert.Contains(problems, p => p.Contains("indexTooFar") && p.Contains("cannot be met"));
    }

    [Fact]
    public void InvertedLimitsAndOutOfLimitDefault_AreReported()
    {
        var template = TemplateWith(
            new FieldTemplate { Field = "a", Type = "int", Min = 10, Max = 1 },
            new FieldTemplate { Field = "b", Type = "int", Min = 0, Max = 5, Default = "9" });
        var problems = TemplateChecks.Validate([template], EmptyEnums());
        Assert.Contains(problems, p => p.Contains("synthetic/a") && p.Contains("above Max"));
        Assert.Contains(problems, p => p.Contains("synthetic/b") && p.Contains("outside its limits"));
    }

    [Fact]
    public void InvalidPatterns_AreReported()
    {
        var template = TemplateWith(new FieldTemplate { Field = "a", Regex = "[" });
        template.DynamicFields.Add(new DynamicFieldTemplate { Pattern = "(", Field = new FieldTemplate { Field = "dyn" } });
        var problems = TemplateChecks.Validate([template], EmptyEnums());
        Assert.Contains(problems, p => p.Contains("invalid Regex"));
        Assert.Contains(problems, p => p.Contains("invalid dynamic field pattern"));
    }

    [Fact]
    public void RangeWithoutLimit_ListsOnlyUnlimitedDescribedRanges()
    {
        var template = TemplateWith(
            new FieldTemplate { Field = "colour", Description = "Each channel is 0 to 255." },
            new FieldTemplate { Field = "bounded", Description = "Range 0 to 255.", Max = 255 },
            new FieldTemplate { Field = "warnBounded", Description = "Range 0 to 255.", WarningMax = 255 },
            new FieldTemplate { Field = "blade", Description = "Hue from 0 to 1.", BladeColor = true },
            new FieldTemplate { Field = "plain", Description = "No range here." });
        template.DynamicFields.Add(new DynamicFieldTemplate
        {
            Pattern = "^dyn",
            Field = new FieldTemplate { Field = "dynProto", Description = "Level from 0 to 9." }
        });
        Assert.Equal(["synthetic/colour", "synthetic/dynProto"], TemplateChecks.RangeWithoutLimit(template));
    }
}
