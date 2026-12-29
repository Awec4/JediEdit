using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

public sealed class WpnEditorTests : TempFolderTests
{
    private const string Weapon =
        "{\r\n" +
        "\tweapontype       weapon_test\r\n" +
        "\tweaponclass      weapon_Test\r\n" +
        "\tbaseweapon\t\t weapon_blaster\r\n" +
        "\tweaponCategory   wc_light\r\n" +
        "\tammotype         3\r\n" +
        "\t\r\n" +
        "\tattackDefinition main\r\n" +
        "\t{\r\n" +
        "\t\tattackType \tFL_Blaster \r\n" +
        "\t\tDamage\t\t \t10 // strong\r\n" +
        "\t\tnpcDamage\t6 12 16\r\n" +
        "\t\tfireOptions FT_BURST 3 100\r\n" +
        "\t}\r\n" +
        "\r\n" +
        "\tattackDefinition\tScoped_Main\r\n" +
        "   {\r\n" +
        "\t\tdamage 15\r\n" +
        "\t}\r\n" +
        "}\r\n" +
        "//Model by someone";

    private static GameFile Load(string text) =>
        new(System.Text.Encoding.ASCII.GetBytes(text), "ext_data/weapon_test.wpn", null, null, 0);

    private static FormatTemplate Template => TestApp.Templates().FindForFile("ext_data/weapon_test.wpn")!;

    private static EntryFormViewModel Form(GameFile file)
    {
        var templates = TestApp.Templates();
        var profile = new GameProfile(new ProfileSettings { Name = "t", Kind = GameKind.SWGL });
        profile.AddFile(file);
        return new EntryFormViewModel(file, Template, templates.Enums, profile.Assets, () => { }, profile: profile,
            targetBlock: file.Document.Tokens.OfType<FaBlockToken>().First());
    }

    private static FieldViewModel Field(EntryFormViewModel form, string attack, string key) =>
        form.Blocks.Single(b => b.Title == attack).Fields.Single(f => f.Key.Equals(key, StringComparison.OrdinalIgnoreCase));

    private static List<DiagnosticIssue> Scan(string text) => FileDiagnosticsService.Scan(
        Load(text).Document, Template, TestApp.Enums().ForGame(GameKind.SWGL)).ToList();

    private static string Attack(string body, string header = "main\n\t{") =>
        $"{{\n\tweaponclass weapon_test\n\tattackDefinition {header}\n\t\t{body}\n\t}}\n}}\n";

    [Fact]
    public void Form_ShowsTheWeaponAndAllFourAttacks()
    {
        var file = Load(Weapon);
        var form = Form(file);

        Assert.Equal(["Weapon", "Scope", "Ammo & Sounds", "Ammo Pool"], form.Sections.Select(s => s.Title));
        Assert.Equal(["Main Attack", "Alt Attack", "Scoped Main Attack", "Scoped Alt Attack"], form.Blocks.Select(b => b.Title));
        Assert.Equal("10", Field(form, "Main Attack", "damage").Value);
        Assert.Equal("", Field(form, "Alt Attack", "damage").Value);
        Assert.Equal("15", Field(form, "Scoped Main Attack", "damage").Value);
        var npc = Assert.IsType<Vector3FieldViewModel>(Field(form, "Main Attack", "npcDamage"));
        Assert.Equal(("6", "12", "16"), (npc.X, npc.Y, npc.Z));
        Assert.Equal(("Easy", "NPC Damage Hard"), (npc.XLabel, npc.ZName));

        form.Commit();
        Assert.Equal(Weapon, file.Document.Serialize());
        Assert.False(file.HasPendingEdits);
        Assert.Empty(Scan(Weapon));
    }

    [Fact]
    public void Edits_ChangeOnlyTheChosenAttack()
    {
        var file = Load(Weapon);
        var form = Form(file);
        Field(form, "Main Attack", "damage").Value = "12";
        ((Vector3FieldViewModel)Field(form, "Main Attack", "npcDamage")).Z = "20";
        Field(form, "Scoped Main Attack", "damage").Value = "18";
        form.Commit();

        Assert.Equal(Weapon.Replace("\t10 // strong", "\t12 // strong").Replace("6 12 16", "6 12 20").Replace("damage 15", "damage 18"),
            file.Document.Serialize());
    }

    [Fact]
    public void FirstValue_CreatesAMissingAttack()
    {
        var file = Load(Weapon);
        var form = Form(file);
        Field(form, "Alt Attack", "damage").Value = "7";
        Field(form, "Alt Attack", "fireOptions").Value = "FT_SEMI";
        form.Commit();

        string added = "\tattackDefinition\talt\r\n\t{\r\n\t\tdamage 7\r\n\t\tfireOptions FT_SEMI\r\n\t}\r\n";
        Assert.Equal(Weapon.Replace("\t}\r\n}\r\n//", "\t}\r\n" + added + "}\r\n//"), file.Document.Serialize());

        // The tab keeps editing the block it created.
        Field(form, "Alt Attack", "damage").Value = "8";
        form.Commit();
        Assert.Equal(1, file.Document.Descendants().OfType<FaBlockToken>().Count(b => b.HeaderValue == "alt"));
        Assert.Contains("damage 8", file.Document.Serialize());
    }

    [Fact]
    public void FirstAttack_CanBeAddedToAWeaponWithoutAny()
    {
        var file = Load("{\n\tweaponclass weapon_test\n}");
        var form = Form(file);
        Field(form, "Main Attack", "damage").Value = "7";
        form.Commit();
        Assert.Equal("{\n\tweaponclass weapon_test\n\tattackDefinition main\n\t{\n\t\tdamage 7\n\t}\n}", file.Document.Serialize());
    }

    [Theory]
    [InlineData("{ weaponclass weapon_test\n attackDefinition main { damage 5\n } }")]
    [InlineData("{\n\tweaponclass weapon_test\n\tattackDefinition \"main\"  {\n\t\tdamage 5\n\t}\n}\n")]
    [InlineData("{\n\tweaponclass weapon_test\n\tattackDefinition main // primary\n\t{ // open\n\t\tdamage 5\n\t}\n}\n")]
    public void AttackHeaders_AreReadInEveryLayoutTheGameAccepts(string text)
    {
        var file = Load(text);
        Assert.Equal(text, file.Document.Serialize());
        Assert.Empty(LoadErrorCheck.Find(file.Document, Template));

        var form = Form(file);
        Assert.Equal("5", Field(form, "Main Attack", "damage").Value);
        Field(form, "Main Attack", "damage").Value = "6";
        form.Commit();
        Assert.Equal(text.Replace("damage 5", "damage 6"), file.Document.Serialize());
    }

    [Theory]
    [InlineData("secondary\n\t{", "'secondary' is not an attack")]
    [InlineData("main{", "must be followed by '{'")]
    public void AttacksThatStopTheGame_CannotBeSaved(string header, string message)
    {
        var issue = Assert.Single(LoadErrorCheck.Find(Load(Attack("damage 5", header)).Document, Template));
        Assert.True(issue.IsMajor);
        Assert.Contains(message, issue.Message);
    }

    [Theory]
    [InlineData("attackDefinition")]
    [InlineData("attackDefinition // main")]
    [InlineData("attackDefinition \"\"")]
    [InlineData("attackDefinition \"\"\n\tmain\n\t{\n\t}")]
    [InlineData("attackDefinition\n\t{\n\t}")]
    [InlineData("attackDefinition\n\tsecondary\n\t{\n\t}")]
    [InlineData("attackDefinition\n\tmain{\n\t}")]
    [InlineData("attackDefinition\n\tmain\n\tplayerUsable 1")]
    [InlineData("attackDefinition\n\tattackDefinition main\n\t{\n\t}")]
    public void AttackWithoutANameAndBlock_CannotBeSaved(string attack)
    {
        var document = Load($"{{\n\tweaponclass weapon_test\n\t{attack}\n}}\n").Document;
        Assert.True(Assert.Single(LoadErrorCheck.Find(document, Template)).IsMajor);
        Assert.DoesNotContain(FileDiagnosticsService.Scan(document, Template, TestApp.Enums().ForGame(GameKind.SWGL)),
            i => i.Message.StartsWith("Put the name"));
    }

    [Theory]
    [InlineData("attackDefinition\n\tmain\n\t{\n\t}")]
    [InlineData("attackDefinition\r\n\r\n\t// note\r\n\tScoped_Alt {\r\n\t}")]
    [InlineData("attackDefinition // note\n\t/* more */\n\t\"main\"\n\t{\n\t}")]
    public void AttackNameOnALaterLine_IsOnlyAWarning(string attack)
    {
        string text = $"{{\n\tweaponclass weapon_test\n\t{attack}\n}}\n";
        var document = Load(text).Document;
        Assert.Empty(LoadErrorCheck.Find(document, Template));
        Assert.StartsWith("Put the name on the same line", Assert.Single(Scan(text)).Message);
        Assert.Equal(text, document.Serialize());
    }

    [Theory]
    [InlineData("/* note */ main {")]
    [InlineData("main /* note */\n\t{")]
    public void CommentInAnAttackHeader_IsSkipped(string header)
    {
        var file = Load(Attack("damage 5", header));
        Assert.Empty(LoadErrorCheck.Find(file.Document, Template));
        Assert.Equal("5", Field(Form(file), "Main Attack", "damage").Value);
    }

    [Fact]
    public void MissingBraceAndClassname_CannotBeSaved()
    {
        Assert.Contains(LoadErrorCheck.Find(Load("{\n\tweaponclass weapon_test\n").Document, Template),
            i => i.IsMajor && i.Message.Contains("no closing brace"));
        Assert.Contains(LoadErrorCheck.Find(Load("{\n\tbaseweapon weapon_blaster\n}\n").Document, Template),
            i => i.IsMajor && i.Message.Contains("weaponclass"));
        Assert.Empty(LoadErrorCheck.Find(Load("{\n\tammo AMMO_BLASTER\n\tammomax 400\n}\n").Document, Template));
    }

    [Theory]
    [InlineData("fireOptions FT_BURST 3 100", true)]
    [InlineData("fireOptions ft_semi", true)]
    [InlineData("fireOptions FT_FAST", false)]
    [InlineData("missileDFlags DAMAGE_RADIUS DAMAGE_NO_ARMOR ;", true)]
    [InlineData("missileDFlags DAMAGE_RADIUS", false)]
    [InlineData("missileDFlags DAMAGE_RADIUS;", false)]
    [InlineData("blockability B_DEFLECTABLE B_BLOCKABLE B_PASSTHROUGH", true)]
    [InlineData("blockability B_NEVER", false)]
    [InlineData("npcSpread 1 2 3", true)]
    [InlineData("npcSpread 0.5f 0.5f 0.5f", false)]
    [InlineData("beamColor 1 0.5 0", true)]
    [InlineData("beamColor 255 0 0", false)]
    [InlineData("attackType fl_beam", true)]
    [InlineData("missileFuncName clone_func", true)]
    [InlineData("damage 10 spread 1.5", false)]
    [InlineData("firetme 100", false)]
    public void AttackValues_AreChecked(string line, bool valid)
    {
        var issues = Scan(Attack(line));
        Assert.True(valid == (issues.Count == 0), string.Join("\n", issues.Select(i => i.Message)));
        Assert.All(issues, i => Assert.Contains("attackDefinition main", i.Location));
    }

    [Fact]
    public void NumberSuffix_IsOnlyAnErrorWhereItChangesTheValue()
    {
        Assert.Equal(DiagnosticSeverity.Warning, Assert.Single(Scan(Attack("spread 1.5f"))).Severity);
        Assert.Equal(DiagnosticSeverity.Error, Assert.Single(Scan(Attack("spread 1.5x"))).Severity);
        var cut = Assert.Single(Scan(Attack("npcSpread 0.5f 1 1")));
        Assert.Equal(DiagnosticSeverity.Error, cut.Severity);
        Assert.Contains("whole number", cut.Message);
    }

    [Fact]
    public void Form_ReportsAnInvalidArgumentList()
    {
        var form = Form(Load(Weapon));
        var options = Field(form, "Main Attack", "fireOptions");
        options.Value = "FT_FAST";
        form.Commit();
        Assert.Contains("FT_BURST 3 100", options.Error);
        options.Value = "FT_AUTOMATIC";
        form.Commit();
        Assert.Equal("", options.Error);
    }

    [Fact]
    public void DiagnosticFix_AppliesToTheAttackItWasFoundIn()
    {
        var document = Load(Weapon.Replace("damage 15", "damge 15")).Document;
        var issue = Assert.Single(FileDiagnosticsService.Scan(document, Template, TestApp.Enums().ForGame(GameKind.SWGL)));
        Assert.True(FileDiagnosticsService.ApplyFix(document, issue, null));
        Assert.Equal(Weapon, document.Serialize());
    }

    [Fact]
    public void RepeatedAttack_IsReportedAndTheLastOneEdited()
    {
        string text = "{\n\tweaponclass weapon_test\n\tattackDefinition main\n\t{\n\t\tdamage 5\n\t}\n" +
                      "\tattackDefinition main\n\t{\n\t\tdamage 6\n\t}\n}\n";
        Assert.Contains("appears 2 times", Assert.Single(Scan(text)).Message);
        Assert.Equal("6", Field(Form(Load(text)), "Main Attack", "damage").Value);
    }

    [Fact]
    public async Task Comparison_NamesTheAttackAndRestoresOneValue()
    {
        var file = Load(Weapon);
        file.ReplaceDocument(file.ParseText(Weapon.Replace("damage 15", "damage 20")));
        var profile = new GameProfile(new ProfileSettings { Name = "t", Kind = GameKind.SWGL });
        profile.AddFile(file);
        var vm = TestApp.CreateViewModel();
        vm.SetActiveProfile(profile);

        var diff = vm.CompareChanges(file, TestContext.Current.CancellationToken);
        var change = Assert.Single(diff.Fields!);
        Assert.Equal(("15", "20"), (change.Before, change.After));
        Assert.Equal("Block [1] / attackDefinition scoped_main", change.Scope);
        await vm.ApplyComparisonRevertAsync(diff, diff.RevertField(change));
        Assert.Equal(Weapon, file.CurrentText);
    }

    [Fact]
    public async Task References_IncludeEffectsOfAttacks()
    {
        var found = await new ReferenceIndex(TestApp.Templates()).FindAsync([Load(Attack("muzzleEffect test/flash"))], [new AssetReference("effect", "test/flash")], "swgl", TestContext.Current.CancellationToken);
        Assert.Equal("Main Attack / Muzzle Effect", Assert.Single(found).Found.Location);
    }

    [Fact]
    public async Task MainWindow_ListsEachWeaponByClassname()
    {
        string path = Path.Combine(_dir, "weapon_test.wpn");
        File.WriteAllText(path, Weapon);
        var vm = TestApp.CreateViewModel();
        var profile = new GameProfile(new ProfileSettings { Name = "t", Kind = GameKind.SWGL });
        vm.SetActiveProfile(profile);
        new FileService().LoadLooseFiles(profile, [path]);
        await vm.RebuildRowsAsync();

        var row = Assert.Single(vm.Rows);
        Assert.Equal("weapon_Test", row.DisplayName);
        Assert.Equal("Light", row.GridValues["weaponCategory"]);
        Assert.Equal("Blaster", row.GridValues["baseweapon"]);
        await vm.TrySelectRowAsync(row);
        Assert.Equal(4, vm.Form!.Blocks.Count);
    }
}
