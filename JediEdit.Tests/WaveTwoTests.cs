using System.Text;
using JediEdit.Models.Game;
using JediEdit.Services;
using Xunit;

namespace JediEdit.Tests;

public sealed class WaveTwoTests : TempFolderTests
{
    private static readonly TemplateService Templates = TestApp.Templates();

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void SearchReducesWithoutReorderingOrRepeating(bool pair, bool group)
    {
        var packages = Enumerable.Range(0, 8).Select(i => new PackageChoice(i.ToString(), i == 0,
            group && i == 2 ? " Linked " : group && i == 6 ? "linked" : "")).ToArray();
        var search = new ConflictSearch(new(new()), packages);
        var asked = new HashSet<string>();
        while (!search.Finished)
        {
            var paths = search.Current;
            Assert.True(asked.Add(string.Join("", paths)));
            Assert.Equal(paths.Order(), paths);
            Assert.Equal("0", paths[0]);
            if (group) Assert.Equal(paths.Contains("2"), paths.Contains("6"));
            search.Answer(paths.Contains("6") && (!pair || paths.Contains("1")) ? Verdict.Bad : Verdict.Good);
        }
        Assert.True(search.Found);
        Assert.Equal(pair ? ["0", "1", "6"] : group ? ["0", "2", "6"] : new[] { "0", "6" }, search.Current);
    }

    [Fact]
    public void BackReplacesContradictoryAnswerAndUnknownIsInconclusive()
    {
        var search = new ConflictSearch(new(new()), [new("a"), new("b")]);
        search.Answer(Verdict.Good);
        Assert.False(search.Found);
        search.Back();
        search.Answer(Verdict.Bad);
        search.Answer(Verdict.Good);
        search.Answer(Verdict.Unknown);
        search.Answer(Verdict.Good);
        Assert.True(search.Uncertain && search.Found && search.Finished);
        Assert.Equal(["a", "b"], search.Current);
        search.Back();
        search.Answer(Verdict.Bad);
        Assert.Equal(["b"], search.Current);
    }

    private string Package(string name, Dictionary<string, byte[]> members)
    {
        string path = Path.Combine(_dir, name + ".pk3");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        SaveService.SaveNewPackage(path, members);
        return path;
    }

    private static GameProfile Load(params string[] paths)
    {
        var profile = new GameProfile(new() { Pk3Paths = paths.ToList() });
        Assert.Empty(new ProfileLoader().LoadSavedPaths(profile));
        return profile;
    }

    [Fact]
    public void TrialsAreIndependentAndRefusePendingEdits()
    {
        string path = Package("a", new() { ["effects/x.efx"] = "particle\n{\n}\n"u8.ToArray() });
        var original = File.ReadAllBytes(path);
        var profile = Load(path);
        var search = new ConflictSearch(profile, [new(path)]);
        var trial = search.Load(profile.Settings, out var errors);
        Assert.Empty(errors);
        Assert.NotEqual(profile.Settings.Id, trial.Settings.Id);
        Assert.NotSame(profile.Files.Single(), trial.Files.Single());
        profile.Files.Single().MarkEdited();
        Assert.Throws<InvalidOperationException>(() => new ConflictSearch(profile, [new(path)]));
        Assert.Equal(original, File.ReadAllBytes(path));
    }

    [Fact]
    public void PinnedMaterialTracksWinnerBytesAndMissingTextureAcrossProfileRename()
    {
        const string path = "shaders/demo.shader";
        byte[] shader = "gfx/demo\n{\n {\n map textures/sample\n }\n}\n"u8.ToArray();
        string a = Package("a", new() { [path] = shader, ["textures/sample.tga"] = [1] });
        string z = Package("z", new() { [path] = shader });
        var profile = Load(a);
        var key = new WinnerTarget(path, "gfx/demo");
        var state = key.Inspect(profile, Templates)!;
        Assert.Empty(state.Missing);
        var pins = new WinnerPins(profile.Settings.Id, _dir);
        pins.Accept([new(new(key, state), state)]);
        profile.Settings.Name = "renamed";
        pins = new WinnerPins(profile.Settings.Id, _dir);
        var textureChanged = Load(Package("other/a", new() { [path] = shader, ["textures/sample.tga"] = [2] }));
        Assert.Empty(Assert.Single(pins.Check(textureChanged, Templates)).Changes());
        var winner = Assert.Single(pins.Check(Load(a, z), Templates));
        Assert.StartsWith("Changed winner", Assert.Single(winner.Changes()));
        pins.Accept([winner]);
        var missing = Assert.Single(pins.Check(Load(z), Templates));
        Assert.StartsWith("New missing reference", Assert.Single(missing.Changes()));
        pins.Accept([missing]);
        var changed = Load(Package("other/z", new() { [path] = [.. shader, 10] }));
        Assert.Equal("Changed content", Assert.Single(pins.Check(changed, Templates).Single().Changes()));
        Assert.All(changed.Files, file => Assert.False(file.HasPendingEdits));
        var removed = pins.Check(Load(), Templates).Single();
        Assert.Equal("Removed asset", Assert.Single(removed.Changes()));
        pins.Accept([removed]);
        Assert.Empty(pins.Check(profile, Templates));
    }

    [Fact]
    public void ModelPinsFollowSkeletonReferences()
    {
        const string path = "models/test.glm";
        var profile = Load(Package("models", new() { [path] = ModelFixtures.Glm("models/test", ModelFixtures.Mesh("part", default)) }));
        var state = new WinnerTarget(path, Model: true).Inspect(profile, Templates)!;
        Assert.Contains(state.Missing, m => m.Contains("skeleton"));
    }

    [Theory]
    [InlineData(DiagnosticCodes.MouseYawAmplifiesDamageRoll)]
    [InlineData(DiagnosticCodes.PilotWeaponMismatch)]
    [InlineData(DiagnosticCodes.UnsupportedPilotWeaponSlot)]
    [InlineData(DiagnosticCodes.TooManyPilotWeapons)]
    [InlineData(DiagnosticCodes.UnknownText)]
    [InlineData(DiagnosticCodes.EmptyList)]
    [InlineData(DiagnosticCodes.ListNotExpected)]
    [InlineData(DiagnosticCodes.SizeLimitApproaching)]
    [InlineData(DiagnosticCodes.SizeLimitExceeded)]
    public void ExamplesRefuseUnsupportedChecksBeforeReduction(string code)
    {
        var issue = new DiagnosticIssue(DiagnosticSeverity.Warning, "(file)", "", code, null,
            DiagnosticFixKind.None, null, null, null);
        Assert.False(IssueExample.Local(issue));
        if (code is DiagnosticCodes.SizeLimitApproaching or DiagnosticCodes.SizeLimitExceeded)
            Assert.True(IssueExample.Local(issue with { Location = "ClassInfo" }));
    }

    [Fact]
    public void ExampleRetainsRequiredConditionButRemovesPrivateComments()
    {
        var template = new FormatTemplate
        {
            Format = "npc", EntryType = "block",
            Fields = [new() { Field = "mode" }, new() { Field = "target",
                RequiredWhen = new() { Field = "mode", Equal = "active" } }]
        };
        var file = new GameFile("private\n{ /* private */\n mode active // private\n} /* private */\n"u8.ToArray(),
            "test.npc", null, null, 0);
        var issue = Assert.Single(FileDiagnosticsService.Scan(file.Document, template, Templates.Enums),
            i => i.Code == DiagnosticCodes.RequiredFieldBlankOrMissing);
        var example = new IssueExample(file, issue, template, Templates.Enums);
        Assert.Contains("mode active", example.Text);
        Assert.DoesNotContain("private", example.Text);
        example.Export(Path.Combine(_dir, "example.npc"));
    }

    [Fact]
    public void UnknownBlockExampleKeepsItsNameAndDropsItsContents()
    {
        var file = new GameFile("ForceFeedback\n{\n forces private\n}\n"u8.ToArray(), "test.efx", null, null, 0);
        var template = Templates.FindForFile(file.EntryPath)!;
        var issue = Assert.Single(FileDiagnosticsService.Scan(file.Document, template, Templates.Enums),
            i => i.Code == DiagnosticCodes.UnknownBlock);
        var example = new IssueExample(file, issue, template, Templates.Enums);
        Assert.Equal("ForceFeedback\n{\n}\n", example.Text);
    }

    [Fact]
    public void DuplicateBlockExampleKeepsBothNames()
    {
        var file = new GameFile("guard\n{\n name private\n}\nguard\n{\n}\n"u8.ToArray(), "test.npc", null, null, 0);
        var template = Templates.FindForFile(file.EntryPath)!;
        var issue = Assert.Single(FileDiagnosticsService.Scan(file.Document, template, Templates.Enums),
            i => i.Code == DiagnosticCodes.DuplicateBlock);
        var example = new IssueExample(file, issue, template, Templates.Enums);
        Assert.Equal("guard\n{\n}\nguard\n{\n}\n", example.Text);
        example.Export(Path.Combine(_dir, "example.npc"));
    }

    [Theory]
    [InlineData("classflagsx", "bad", DiagnosticCodes.UnknownKey)]
    [InlineData("MBClass", "MB_CLASS_SODIER", DiagnosticCodes.EnumValueNotAllowed)]
    [InlineData("spawnerNPC", "é", DiagnosticCodes.LengthWarning)]
    [InlineData("", "", DiagnosticCodes.UnclosedBlock)]
    public void ReducedExampleRescansWithoutNamesOrComments(string key, string value, string code)
    {
        if (value == "é") value = new string('é', 32);
        string text = "// private\r\nClassInfo\r\n{\r\n name private\r\n model private\r\n" +
            (key == "" ? "" : $" {key} \"{value}\" // private\r\n}}\r\n");
        byte[] bytes = [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(text)];
        var file = new GameFile(bytes, "test.mbch", null, null, 0);
        var template = Templates.FindForFile(file.EntryPath)!;
        var issues = FileDiagnosticsService.Scan(file.Document, template, Templates.Enums);
        var issue = Assert.Single(issues, i => i.Code == code);
        var example = new IssueExample(file, issue, template, Templates.Enums);
        Assert.DoesNotContain("private", example.Text);
        if (code == DiagnosticCodes.UnknownKey) Assert.Contains("classflagsx \"example\"", example.Text);
        else if (key != "") Assert.Contains($"{key} \"{value}\"", example.Text);
        Assert.Contains("\r\n", example.Text);
        string output = Path.Combine(_dir, "example.mbch");
        example.Export(output);
        Assert.Equal(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(example.Text)), File.ReadAllBytes(output));
        Assert.Throws<IOException>(() => example.Export(output));
        Assert.Equal(text, file.CurrentText);
        Assert.False(file.HasPendingEdits);
        Assert.Throws<InvalidOperationException>(() => new IssueExample(file, issue with { Code = DiagnosticCodes.MissingAsset }, template, Templates.Enums));
    }
}
