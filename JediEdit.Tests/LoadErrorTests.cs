using System.IO.Compression;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

/// <summary>Values that crash the game are reported and block every save path.</summary>
public sealed class LoadErrorTests : TempFolderTests
{
    private static readonly TemplateService Templates = TestApp.Templates();

    private static string Find(string extension, string text) => string.Join(",",
        LoadErrorCheck.Find(FaParser.Parse(text), Templates.FindForExtension(extension)!).Select(i => i.Field));

    private const string Weapon =
        "WeaponToReplace WP_BLASTER\nWeaponBasedOff WP_BLASTER\nNewWorldModel \"w\"\nNewViewModel \"v\"\nIcon \"i\"\n";

    [Theory]
    [InlineData(".mbch", "classinfo\n{\nNAME \"a\"\n}\n", "")]
    [InlineData(".mbch", "ClassInfo { name \"a\" maxhealth 100 }", "")]
    [InlineData(".mbch", "ClassInfo\n{\nname \"\"\n}\n", "ClassInfo:name")]
    [InlineData(".mbch", "ClassInfo\n{\nname \"  \"\n}\n", "ClassInfo:name")]
    [InlineData(".mbch", "ClassInfo\n{\nname\n}\n", "ClassInfo:name")]
    [InlineData(".mbch", "description \"x\"\n", "ClassInfo:name")]
    [InlineData(".scl", "ClassInfo\n{\nname \"a\"\nweapons 0\nuishader \"u\"\n}\n", "")]
    [InlineData(".scl", "ClassInfo\n{\nspeed 1\n}\n", "ClassInfo:name,ClassInfo:uishader,ClassInfo:weapons")]
    [InlineData(".team", "name \"a\"\nClasses\n{\nclass1 \"c\"\n}\n", "")]
    [InlineData(".team", "Classes\n{\n}\n", "name,Classes:class1")]
    [InlineData(".team", "name \"a\"\nClasses\n{\nclass1 \"c\"\nclass2 \"\"\nclass4 \"\"\n}\n", "Classes:class2")]
    [InlineData(".mbtc", "name \"a\"\n", "Classes:class1")]
    [InlineData(".mbtc", "name \"a\"\nClasses\n{\nclass1 \"c\"\n}\nSubclassesForClass1\n{\nsubclass1 \"\"\n}\nSubclassesForClass2\n{\nSubclass1 \"\"\n}\n",
        "SubclassesForClass1:Subclass1")]
    [InlineData(".sab", "a\n{\nnumBlades 8\n}\nb\n{\nnumblades 9\n}\nc\n{\nnumBlades 0\n}\nd\n{\nnumBlades \"\"\n}\n",
        "b:numblades,c:numBlades")]
    public void RequiredValues_AreReported(string extension, string text, string expected) =>
        Assert.Equal(expected, Find(extension, text));

    [Theory]
    [InlineData(".mbch", "ClassInfo\n{\nname \"a\"\n", "ClassInfo")]
    [InlineData(".team", "name \"a\"\nClasses\n{\nclass1 \"c\"\n", "Classes")]
    public void MissingClosingBrace_IsReported(string extension, string text, string expected) =>
        Assert.Equal(expected, Find(extension, text));

    [Fact]
    public void Overrides_AreCheckedOnlyWhereTheGameReadsThem()
    {
        const string header = "ClassInfo\n{\nname \"a\"\n}\n";
        Assert.Equal("", Find(".mbch", $"{header}WeaponInfo0\n{{\n{Weapon}}}\n"));
        Assert.Equal("WeaponInfo0:NewViewModel",
            Find(".mbch", $"{header}WeaponInfo0\n{{\n{Weapon.Replace("NewViewModel \"v\"\n", "")}}}\nWeaponInfo2\n{{\n}}\n"));
        Assert.Equal("ForceInfo0:ForceToReplace,ForceInfo0:Icon", Find(".mbch", $"{header}ForceInfo0\n{{\n}}\n"));
    }

    // Checked by calling the value reader inside the R22.7 cgamex86.dll: "" is found, an absent key is not.
    [Theory]
    [InlineData("newworldmodel \"\"\nNewViewModel \"\"\nICON \"\"\n", "")]
    [InlineData("NewWorldModel \"\"\nNewViewModel \"\"\n", "WeaponInfo0:Icon")]
    [InlineData("NewWorldModel \"\"\nIcon\nNewViewModel \"\"\n", "WeaponInfo0:Icon")]
    public void OverrideAssets_MayBeBlankButNotMissing(string lines, string expected)
    {
        const string start = "ClassInfo\n{\nname \"a\"\n}\nWeaponInfo0\n{\nWeaponToReplace WP_PULSE_NADE\nWeaponBasedOff WP_PULSE_NADE\n";
        Assert.Equal(expected, Find(".mbch", $"{start}{lines}}}\nForceInfo0\n{{\nForceToReplace FP_PUSH\nIcon \"\"\n}}\n"));
    }

    [Fact]
    public void CustomSkills_NeedNamesAndRanksOnlyInCustomBuilds()
    {
        const string skill = "c_att_skill_3 MB_ATT_JUMP\nc_att_names_3 \"\"\n";
        // A blank name is allowed, as in the disabled slots of shipped classes.
        Assert.Equal("ClassInfo:c_att_ranks_3",
            Find(".mbch", $"ClassInfo\n{{\nname \"a\"\nisCustomBuild 1\n{skill}}}\n"));
        Assert.Equal("ClassInfo:c_att_names_3,ClassInfo:c_att_ranks_3",
            Find(".mbch", "ClassInfo\n{\nname \"a\"\nisCustomBuild 1\nC_Att_Skill_3 MB_ATT_JUMP\n}\n"));
        Assert.Equal("", Find(".mbch", $"ClassInfo\n{{\nname \"a\"\nisCustomBuild 0\n{skill}}}\n"));
    }

    [Theory]
    [InlineData("model\n", "ClassInfo:model")]
    [InlineData("model\n\n", "ClassInfo:model")]
    [InlineData("model \"\"\n", "")]
    [InlineData("model\nskin \"s\"\n", "")]
    [InlineData("model // none\n", "")]
    [InlineData("notAGameKey\n", "")]
    public void KeyWithoutValueAtBlockEnd_IsReported(string line, string expected) =>
        Assert.Equal(expected, Find(".mbch", $"ClassInfo\n{{\nname \"a\"\n{line}}}\n"));

    [Fact]
    public void LoadErrors_ShowInFormValidationAndDiagnostics()
    {
        var document = FaParser.Parse("ClassInfo\n{\nname \"\"\n}\n");
        var template = Templates.FindForExtension(".mbch")!;
        Assert.Contains(MbchValidator.Validate(document, template, Templates.Enums, document.Serialize()),
            i => i.IsError && i.Field == "ClassInfo:name");
        Assert.Contains(FileDiagnosticsService.Scan(document, template, Templates.Enums),
            i => i.Severity == DiagnosticSeverity.Error && i.Location == "ClassInfo:name");
    }

    private (MainViewModel Vm, GameProfile Profile, List<string> Notices, List<string> Confirms) Load(params string[] paths)
    {
        var notices = new List<string>();
        var confirms = new List<string>();
        var vm = TestApp.CreateViewModel(new AppSettings(), [], _ => true,
            confirm: (title, _) => { confirms.Add(title); return Task.FromResult(true); },
            settingsSaver: _ => true,
            notify: (_, message) => { notices.Add(message); return Task.CompletedTask; });
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        vm.SetActiveProfile(profile);
        var files = new FileService();
        files.LoadLooseFiles(profile, paths.Where(p => !p.EndsWith(".pk3")).ToArray());
        foreach (string pk3 in paths.Where(p => p.EndsWith(".pk3")))
            files.LoadPk3(profile, pk3);
        vm.RebuildRows();
        return (vm, profile, notices, confirms);
    }

    private static Task Run<T>(IObservable<T> command)
    {
        var observer = new Completion<T>();
        command.Subscribe(observer);
        return observer.Task;
    }

    private sealed class Completion<T> : IObserver<T>
    {
        private readonly TaskCompletionSource _done = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task Task => _done.Task.WaitAsync(TimeSpan.FromSeconds(20));
        public void OnNext(T value) { }
        public void OnError(Exception error) => _done.TrySetException(error);
        public void OnCompleted() => _done.TrySetResult();
    }

    private string Write(string name, string text)
    {
        string path = Path.Combine(_dir, name);
        File.WriteAllText(path, text);
        return path;
    }

    [Fact]
    public async Task MajorIssues_FilterMarkAndSortOnlyCrashingEntries()
    {
        const string text = "ClassInfo\n{\n\tname \"\"\n}\n";
        var (vm, _, _, _) = Load(
            Write("clean.mbch", "ClassInfo\n{\n\tname \"clean\"\n}\n"),
            Write("error.mbch", "ClassInfo\n{\n\tname \"error\"\n\tclassflags CFL_NOPE\n\tweapons WP_NOPE\n}\n"),
            Write("crash.mbch", text),
            Write("s.sab", "ok_saber\n{\n\tnumBlades 2\n}\nbad_saber\n{\n\tnumBlades 9\n}\n"));

        Assert.Equal("2!", vm.Rows.Single(r => r.DisplayName == "error").DiagnosticsBadge);
        var sorted = vm.Rows.OrderBy(r => r, EntryRowSort.Create(nameof(EntryRowViewModel.IssueSortKey), true)).ToList();
        Assert.All(sorted.Take(2), r => Assert.True(r.HasMajorIssue));
        Assert.Equal("error", sorted[2].DisplayName);

        vm.SelectedRowFilter = RowFilter.MajorIssues;
        Assert.Equal(["bad_saber", "crash.mbch"], vm.Rows.Select(r => r.DisplayName).Order());
        var row = vm.Rows.Single(r => r.Extension == ".mbch");
        Assert.Contains("ClassInfo:name", row.MajorIssueTooltip);

        // Fixing the file clears the marker but keeps it selected so it can be saved.
        await vm.TrySelectRowAsync(row);
        Assert.Contains(vm.FileDiagnostics.Rows, d => d.SeverityLabel == "MAJOR");
        vm.ApplyEditorText(text.Replace("\"\"", "\"fixed\""));
        Assert.False(row.HasMajorIssue);
        Assert.Empty(row.MajorIssueTooltip);
        Assert.Same(row, vm.SelectedRow);
        Assert.Contains(row, vm.Rows);

        await Run(vm.OverwriteLooseCommand.Execute());
        Assert.Equal("bad_saber", Assert.Single(vm.Rows).DisplayName);
    }

    [Fact]
    public async Task Overwrite_IsRefusedUntilTheFileIsFixed()
    {
        const string original = "ClassInfo\n{\n\tname \"a\"\n}\n";
        string path = Path.Combine(_dir, "a.mbch");
        File.WriteAllText(path, original);
        var (vm, _, notices, confirms) = Load(path);
        await vm.TrySelectRowAsync(vm.Rows.Single());

        vm.ApplyEditorText(original.Replace("\"a\"", "\"\""));
        await Run(vm.OverwriteLooseCommand.Execute());
        await Run(vm.SaveEntryCommand.Execute());

        Assert.Equal(2, notices.Count);
        Assert.All(notices, n => Assert.Contains("a.mbch - ClassInfo:name", n));
        Assert.Empty(confirms);
        Assert.Equal(original, File.ReadAllText(path));

        vm.ApplyEditorText(original.Replace("\"a\"", "\"b\""));
        await Run(vm.OverwriteLooseCommand.Execute());

        Assert.Equal(2, notices.Count);
        Assert.Equal(original.Replace("\"a\"", "\"b\""), File.ReadAllText(path));
    }

    [Fact]
    public async Task BlockDatWeaponClassErrors_RefuseOverwrite()
    {
        string overflow = "{\r\n\tweapontype\tWP_BLASTER\r\n\tweaponclass\t" + new string('a', 32) + "\r\n}\r\n";
        string path = Write("weapons.dat", overflow);
        var (vm, _, notices, confirms) = Load(path);
        await vm.TrySelectRowAsync(vm.Rows.Single());

        await Run(vm.OverwriteLooseCommand.Execute());

        string notice = Assert.Single(notices);
        Assert.Contains("weapons.dat", notice);
        Assert.Contains("block 1:weaponclass", notice);
        Assert.Empty(confirms);
        Assert.Equal(overflow, File.ReadAllText(path));
    }

    [Fact]
    public async Task Pk3Save_IsRefusedForAnotherEditedFileInTheArchive()
    {
        string pk3 = Path.Combine(_dir, "s.pk3");
        using (var zip = ZipFile.Open(pk3, ZipArchiveMode.Create))
        {
            foreach (string name in new[] { "good", "bad", "untouched" })
            {
                using var writer = new StreamWriter(zip.CreateEntry($"ext_data/mb2/character/{name}.mbch").Open());
                writer.Write(name == "untouched" ? "ClassInfo\n{\n}\n" : $"ClassInfo\n{{\n\tname \"{name}\"\n}}\n");
            }
        }

        var (vm, _, notices, _) = Load(pk3);
        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.Entry.File.FileName == "bad.mbch"));
        vm.ApplyEditorText("ClassInfo\n{\n\tname \"\"\n}\n");
        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.Entry.File.FileName == "good.mbch"));
        await Run(vm.SaveEntryCommand.Execute());

        string notice = Assert.Single(notices);
        Assert.Contains("bad.mbch", notice);
        Assert.DoesNotContain("good.mbch", notice);
        Assert.DoesNotContain("untouched.mbch", notice);
    }

    [Theory]
    [InlineData("windows-1252", false, false)]
    [InlineData("utf-8", false, true)]
    [InlineData("windows-1252", true, true)]
    public void SizeLimit_CountsBytesInTheFilesEncoding(string encodingName, bool oneMore, bool tooLarge)
    {
        // Whichever test runs first may not have loaded a file yet.
        System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
        const string start = "name \"t\"\nClasses\n{\nclass1 \"a\"\n}\n//";
        // One byte below the limit in Windows-1252, and far above it in UTF-8.
        string text = start + new string('\u00e9', MbchValidator.TeamCharacterLimit - 1 - start.Length + (oneMore ? 1 : 0));
        var file = new GameFile(System.Text.Encoding.GetEncoding(encodingName).GetBytes(text), "a.team", null, "a.team", 0);
        Assert.Equal(encodingName, file.Encoding.WebName);

        var issues = FileDiagnosticsService.Scan(file.Document, Templates.FindForExtension(".team")!, Templates.Enums);

        Assert.Equal(tooLarge, issues.Any(i => i.Message.Contains("must be under the")));
        var profile = new GameProfile(new ProfileSettings());
        Assert.Equal($"{file.RawBytes.Length}/2048 bytes", TestApp.CreateForm(profile, file).CharacterCount);
    }

    [Fact]
    public void FileSize_IncludesTheByteOrderMark()
    {
        var file = new GameFile([0xEF, 0xBB, 0xBF, .. "name \"t\"\n"u8], "a.team", null, "a.team", 0);
        Assert.Equal($"{file.RawBytes.Length}/2048 bytes",
            TestApp.CreateForm(new GameProfile(new ProfileSettings()), file).CharacterCount);
    }

    [Fact]
    public void UnclosedBlockLabelsKeepAbsolutePositionsWithOrWithoutTheIndex()
    {
        var doc = FaParser.Parse("// header\n{\n}\n{\n}\nnamed\n{\n}\n{\n}\n");
        var blocks = doc.Tokens.OfType<FaBlockToken>().ToList();
        foreach (var block in blocks.Skip(1)) block.IsClosed = false;
        var index = new LoadErrorCheck.BlockIndex(doc, Templates.FindForFile("items.dat")!);
        var all = LoadErrorCheck.FindUnclosedBlocks(doc).ToList();
        Assert.Equal(["block 2", "named", "block 4"], all.Select(i => i.Field));
        Assert.Equal(all, LoadErrorCheck.FindUnclosedBlocks(doc, index: index));
        Assert.Equal(all[^1], Assert.Single(LoadErrorCheck.FindUnclosedBlocks(doc, blocks[^1], index)));
        Assert.Empty(LoadErrorCheck.FindUnclosedBlocks(doc, new FaBlockToken { IsClosed = false }, index));
    }
}
