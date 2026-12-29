using System.IO.Compression;
using System.Text;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

/// <summary>Synthetic .efx files: primitives as tabs, their value editors, and saving.</summary>
public sealed class EffectEditorTests : TempFolderTests
{
    private const string Smoke =
        "Particle\r\n{\r\n\tname\t\tSmoke puff // label\r\n\tcount\t\t3\r\n\tlife\t\t500  900\r\n\tvel\t\t1 2 3\r\n" +
        "\tspawnFlags\t\torgOnSphere  AXISfromSphere\r\n\tcustomKey 01\r\n" +
        "\tsize\r\n\t{\r\n\t\tstart\t\t4\r\n\t\tparms\t\t50\r\n\t\tflags\t\tlinear\r\n\t}\r\n" +
        "\trgb\r\n\t{\r\n\t\tstart\t\t1 0.5 0\r\n\t}\r\n" +
        "\tshaders\r\n\t[\r\n\t\tgfx/a // first\r\n\t\t\"gfx/b\"\r\n\t]\r\n}\r\n";
    private const string Unknown = "\r\n// keep me\r\nForceFeedback\r\n{\r\n\tforces\r\n\t[\r\n\t\tx\r\n\t]\r\n}\r\n";
    private const string Noise = "Sound\r\n{\r\n\tsound sound/a.wav // one\r\n}";
    private const string Text = "repeatDelay 300\r\n\r\n" + Smoke + Unknown + Noise;

    private GameProfile _profile = new(new ProfileSettings());
    private readonly MainViewModel _vm = TestApp.CreateViewModel();
    private GameFile File => _profile.Files.Single(f => f.EntryPath.EndsWith("input.efx"));
    private EntryFormViewModel Form => Assert.IsType<EntryFormViewModel>(_vm.Form);
    private FormBlockViewModel Tab => Assert.IsType<FormBlockViewModel>(Form.SelectedTab);

    private async Task Open(string text = Text, bool archive = false)
    {
        string path = Path.Combine(_dir, archive ? "input.pk3" : "input.efx");
        if (archive)
        {
            using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
            using var entry = zip.CreateEntry("effects/input.efx").Open();
            entry.Write(Encoding.UTF8.GetBytes(text));
        }
        else
        {
            System.IO.File.WriteAllText(path, text);
        }

        await Load(path);
    }

    private async Task Load(string path)
    {
        _profile = new(new ProfileSettings());
        _vm.SetActiveProfile(_profile);
        if (path.EndsWith(".pk3")) new FileService().LoadPk3(_profile, path);
        else new FileService().LoadLooseFiles(_profile, [path]);
        await _vm.RebuildRowsAsync();
        await _vm.TrySelectRowAsync(_vm.Rows.First(r => r.Entry.File == File));
        if (Form.Blocks.Count > 0) Form.SelectedTab = Form.Blocks[0];
    }

    private static T Field<T>(FormBlockViewModel tab, string key, string? group = null) where T : FieldViewModel =>
        Assert.IsType<T>((group == null ? tab : tab.Groups.Single(g => g.Block.Key == group)).Fields
            .Single(f => f.FieldTemplate.Field == key));

    private T Field<T>(string key, string? group = null) where T : FieldViewModel => Field<T>(Tab, key, group);

    private string Commit()
    {
        Form.Commit();
        return File.CurrentText;
    }

    private static DiagnosticIssue[] Scan(string text)
    {
        var templates = TestApp.Templates();
        var document = FaParser.Parse(text, false, commentsEndWords: true, bracketLists: true);
        return FileDiagnosticsService.Scan(document, templates.FindForExtension(".efx")!, templates.Enums).ToArray();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task BrowsingEveryTabAndCommittingKeepsTheBytes(bool archive)
    {
        await Open(archive: archive);
        Assert.Equal(["Particle 1", "Sound 2"], Form.Blocks.Select(b => b.Title));
        foreach (object tab in Form.AllTabs)
        {
            Form.SelectedTab = tab;
            Form.Commit();
        }

        Assert.False(File.HasPendingEdits);
        Assert.Equal(File.RawBytes, File.ToBytes());
        Assert.Equal("2", _vm.Rows.First(r => r.Entry.File == File).GridValues["Primitives"]);
    }

    [Fact]
    public async Task AddingDuplicatingMovingAndRemovingLeavesNeighboursAlone()
    {
        await Open();
        Form.DuplicateStage();
        Assert.Equal(Text.Replace(Smoke, Smoke + Smoke), File.CurrentText);
        Assert.Equal("Particle 2", Tab.Title);

        Form.RemoveStage();
        Assert.Equal(Text, File.CurrentText);

        Form.SelectedTab = Form.Blocks[0];
        Assert.False(Form.CanMoveStageUp);
        Form.MoveStageDown();
        Assert.Equal("repeatDelay 300\r\n\r\n" + Noise + "\r\n" + Unknown + Smoke, File.CurrentText);
        Assert.Equal("Particle 2", Tab.Title);

        Form.NewPrimitiveType = "Light";
        Form.AddPrimitive();
        Assert.Equal("Light 3", Tab.Title);
        Assert.EndsWith(Smoke + "Light\r\n{\r\n}\r\n", File.CurrentText);
        Form.RemoveStage();
        Assert.EndsWith(Smoke, File.CurrentText);
    }

    [Fact]
    public async Task DuplicatingTheLastPrimitiveWithoutALineBreakKeepsBothReadable()
    {
        await Open(Noise);
        Form.DuplicateStage();
        Assert.Equal(Noise + "\r\n" + Noise + "\r\n", File.CurrentText);
        Assert.Equal(2, Form.Blocks.Count);
    }

    [Fact]
    public async Task PrimitivesCannotBeChangedWhileABraceIsOpen()
    {
        await Open("Particle\r\n{\r\n\tcount 1\r\n");
        Form.AddPrimitive();
        Assert.Contains("Close the braces", Form.Error);
        Assert.False(File.HasPendingEdits);
    }

    [Fact]
    public async Task AMissingGroupIsCreatedByItsFirstValueAndOthersStayAbsent()
    {
        await Open("Particle\n{\n\tcount 1\n}\n");
        Assert.Equal("Particle\n{\n\tcount 1\n}\n", Commit());
        Field<RangeFieldViewModel>("start", "alpha").First[0].Text = "0.5";
        Assert.Equal("Particle\n{\n\tcount 1\n\talpha\n\t{\n\t\tstart 0.5\n\t}\n}\n", Commit());
        Assert.Equal("", Form.Error);
    }

    [Fact]
    public async Task RepeatDelayIsWrittenBeforeThePrimitives()
    {
        await Open("// effect\nParticle\n{\n\tcount 1\n}\n");
        Form.Field("repeatDelay").Value = "50";
        Assert.Equal("// effect\nrepeatDelay 50\nParticle\n{\n\tcount 1\n}\n", Commit());
    }

    [Fact]
    public async Task RangesKeepAnOmittedMaximumAndTheOtherNumbers()
    {
        await Open();
        Field<RangeFieldViewModel>("count").First[0].Text = "4";
        Field<RangeFieldViewModel>("life").Second[0].Text = "1000";
        Field<RangeFieldViewModel>("velocity").First[2].Text = "9";
        Field<RangeFieldViewModel>("parm", "size").First[0].Text = "60";
        Assert.Equal(Text.Replace("count\t\t3", "count\t\t4").Replace("500  900", "500  1000").Replace("1 2 3", "1 2 9")
            .Replace("parms\t\t50", "parms\t\t60"), Commit());

        Field<RangeFieldViewModel>("count").Second[0].Text = "8";
        Assert.Contains("count\t\t4 8\r\n", Commit());
        Field<RangeFieldViewModel>("count").Second[0].Text = "";
        Assert.Contains("count\t\t4\r\n", Commit());
    }

    [Fact]
    public async Task IncompleteVectorsAndColoursAreNotWritten()
    {
        await Open();
        var origin = Field<RangeFieldViewModel>("origin");
        origin.First[0].Text = "1";
        Assert.Equal(Text, Commit());
        Assert.Contains("Fill in all three", Form.Error);
        origin.First[1].Text = "2";
        origin.First[2].Text = "3";
        Assert.Contains("\torigin\t\t1 2 3\r\n", Commit());
        Assert.Equal("", Form.Error);

        var colour = Field<RangeFieldViewModel>("start", "rgb");
        Assert.Equal("#ffff8000", colour.FirstBrush!.ToString());
        Assert.Null(colour.SecondBrush);
        colour.Second[0].Text = "1";
        Commit();
        Assert.Contains("Particle 1 / Colour / Start", Form.Error);
    }

    [Fact]
    public async Task FlagsKeepTheirSpellingAndUseSpaces()
    {
        await Open();
        var flags = Field<FlagsFieldViewModel>("spawnFlags");
        Assert.Equal(["orgOnSphere", "AXISfromSphere"], flags.FlagItems.Where(f => f.IsChecked).Select(f => f.Value));
        flags.FlagItems.Single(f => f.Value == "cheapOrgCalc").IsChecked = true;
        Assert.Contains("spawnFlags\t\torgOnSphere AXISfromSphere cheapOrgCalc\r\n", Commit());
        foreach (var flag in flags.FlagItems) flag.IsChecked = false;
        Assert.DoesNotContain("spawnFlags", Commit());
    }

    [Fact]
    public async Task ListsEditOneLineAndKeepComments()
    {
        await Open();
        var shaders = Field<ListFieldViewModel>("shaders");
        Assert.Equal(["gfx/a", "gfx/b"], shaders.Rows.Select(r => r.Text));
        shaders.Rows[0].Text = "gfx/new";
        Assert.Equal(Text.Replace("gfx/a // first", "gfx/new // first"), Commit());

        shaders.Add();
        shaders.Rows[^1].Text = "gfx/c";
        Assert.Contains("\t\t\"gfx/b\"\r\n\t\t\"gfx/c\"\r\n\t]", Commit());
        shaders.Remove(shaders.Rows[1]);
        Assert.Contains("gfx/new // first\r\n\t\t\"gfx/c\"\r\n\t]", Commit());
        shaders.Remove(shaders.Rows[0]);
        shaders.Remove(shaders.Rows[0]);
        string text = Commit();
        Assert.DoesNotContain("shaders", text);
        Assert.Contains("// first", text);
    }

    [Fact]
    public async Task ASingleValueBecomesAListWithItsSecondEntry()
    {
        await Open();
        Form.SelectedTab = Form.Blocks[1];
        var sounds = Field<ListFieldViewModel>("sounds");
        sounds.Add();
        Assert.Equal(Text, Commit());
        sounds.Rows[1].Text = "sound/b.wav";
        Assert.EndsWith("Sound\r\n{\r\n\tsound\r\n\t[\r\n\t\t\"sound/a.wav\" // one\r\n\t\t\"sound/b.wav\"\r\n\t]\r\n}", Commit());
        sounds.Rows[0].Text = "sound/c.wav";
        Assert.Contains("\"sound/c.wav\" // one", Commit());
        sounds.Rows[0].Text = "a // b";
        Assert.Contains("\"sound/c.wav\" // one", Commit());
        Assert.Contains("comment", Form.Error);
    }

    [Theory]
    [InlineData("gfx/a b")]
    [InlineData("gfx/a {")]
    [InlineData("{gfx/a")]
    [InlineData("{ gfx/a")]
    [InlineData("gfx/{a}")]
    [InlineData("[ gfx/a ]")]
    [InlineData("gfx/a|b")]
    public async Task AnyAcceptedNameReadsBackAsOneName(string name)
    {
        await Open("Particle\n{\n\tshader gfx/a\n\tcount 1\n}\n");
        Field<ListFieldViewModel>("shaders").Rows[0].Text = name;
        string text = Commit();
        Assert.Equal("", Form.Error);
        var block = Assert.IsType<FaBlockToken>(Assert.Single(File.ParseText(text).Tokens));
        Assert.Equal([("shader", name), ("count", "1")], block.Children.Cast<FaKeyValueToken>().Select(k => (k.Key, k.Value)));
    }

    [Fact]
    public async Task ANameStartingWithABraceStaysAValue()
    {
        await Open("Particle\n{\n\tname a\n\tcount 1\n}\n");
        Tab.Fields.Single(f => f.Key == "name").Value = "{a";
        var block = Assert.IsType<FaBlockToken>(Assert.Single(File.ParseText(Commit()).Tokens));
        Assert.Equal(["{a", "1"], block.Children.Cast<FaKeyValueToken>().Select(k => k.Value));
    }

    [Fact]
    public async Task ARawEditRebuildsTheForm()
    {
        await Open();
        _vm.Editor.Text = Text.Replace("count\t\t3", "count\t\t7").Replace("\"gfx/b\"", "\"gfx/z\"");
        _vm.ApplyEditorText(_vm.Editor.Text);
        Assert.Equal("7", Field<RangeFieldViewModel>(Form.Blocks[0], "count").First[0].Text);
        Assert.Equal("gfx/z", Field<ListFieldViewModel>(Form.Blocks[0], "shaders").Rows[1].Text);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SavingAndReopeningKeepsTheEditAndTheRest(bool archive)
    {
        await Open(archive: archive);
        Field<RangeFieldViewModel>("count").First[0].Text = "5";
        string expected = Commit();
        string target = Path.Combine(_dir, archive ? "out.pk3" : "out/input.efx");
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        if (archive) new SaveService().SaveToNewPk3(File.SourcePk3Path!, target, [File]);
        else new SaveService().SaveLooseAsCopy(File, target);
        await Load(target);
        Assert.Equal(Text.Replace("count\t\t3", "count\t\t5"), expected);
        Assert.Equal(expected, File.CurrentText);
    }

    [Theory]
    [InlineData("life x", "'x' is not a valid finite number")]
    [InlineData("life 1 2 3", "only the first 2 numbers")]
    [InlineData("origin 1 2", "must have 3 or 6 numbers")]
    [InlineData("origin 1 2 3 4", "must have 3 or 6 numbers")]
    [InlineData("flags usePhysics nope", "nope")]
    [InlineData("shaders [ a ]", "lines of their own")]
    [InlineData("size\n{\nstart 1 z\n}", "'z' is not a valid")]
    [InlineData("size\n{\n}\nwidth\n{\n}", "appears 2 times")]
    [InlineData("shaders\n[\n]", "is empty")]
    [InlineData("shaders\n[\na\n", "without ']'")]
    [InlineData("vel 1 1 1\nvelocity 2 2 2", "last occurrence")]
    [InlineData("flags useAlpha\nflag usePhysics", "combines the flags")]
    [InlineData("rgb\n{\nstart 1 1\n}", "must have 3 or 6 numbers")]
    public void WrongValuesAreReported(string line, string message) =>
        Assert.Contains(Scan($"Particle\n{{\n{line}\n}}\n"), i => i.Message.Contains(message) && i.Location.StartsWith("Particle 1"));

    [Theory]
    [InlineData("life 9 1")]
    [InlineData("life 5")]
    [InlineData("origin 1 2 3 4 5 6")]
    [InlineData("flags usePhysics  useAlpha")]
    [InlineData("intensity 1")]
    [InlineData("shader gfx/a\nshaders\n[\ngfx/b\n]")]
    [InlineData("width\n{\nstart 1\nparms 2\nflag linear\n}")]
    public void AcceptedSpellingsAreClean(string line) => Assert.Empty(Scan($"Particle\n{{\n{line}\n}}\n"));

    [Theory]
    [InlineData(65534, false)]
    [InlineData(65535, true)]
    public void FilesTheGameRefusesAreReported(int size, bool tooLarge)
    {
        const string start = "Sound\n{\n}\n//";
        Assert.Equal(tooLarge, Scan(start + new string('x', size - start.Length)).Any(i => i.Message.Contains("does not load effects")));
    }

    [Fact]
    public async Task ComparisonRevertsOneListAndOneNestedValue()
    {
        var file = new GameFile(Encoding.UTF8.GetBytes(Text), "effects/input.efx", "a.pk3", null, 0);
        string edited = Text.Replace("\"gfx/b\"", "\"gfx/z\"").Replace("start\t\t4", "start\t\t8");
        file.ReplaceDocument(file.ParseText(edited));
        _profile.AddFile(file);
        _vm.SetActiveProfile(_profile);
        var diff = _vm.CompareChanges(file, TestContext.Current.CancellationToken);
        Assert.Equal(["Particle", "Particle / size"], diff.Fields!.Select(f => f.Scope).Order());
        await _vm.ApplyComparisonRevertAsync(diff, diff.RevertField(diff.Fields!.Single(f => f.Scope == "Particle")));
        Assert.Equal(Text.Replace("start\t\t4", "start\t\t8"), file.CurrentText);
        diff = _vm.CompareChanges(file, TestContext.Current.CancellationToken);
        await _vm.ApplyComparisonRevertAsync(diff, diff.RevertField(diff.Fields!.Single()));
        Assert.Equal(Text, file.CurrentText);
    }

    [Fact]
    public void UnknownBlocksAndTooManyPrimitivesAreReported()
    {
        var unknown = Assert.Single(Scan("ForceFeedback\n{\nforces x\n}\n"));
        Assert.Equal(DiagnosticSeverity.Information, unknown.Severity);
        string many = string.Concat(Enumerable.Repeat("Sound\n{\n}\n", 25));
        Assert.Contains(Scan(many), i => i.Message.Contains("first 24 of 25"));
    }
}
