using System.IO.Compression;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

public partial class MbtcEditorTests
{
    private static byte[] TinyTga(byte r, byte g, byte b)
    {
        byte[] data = new byte[21];
        data[2] = 2; // uncompressed true-color
        data[12] = 1; // width
        data[14] = 1; // height
        data[16] = 24; // BGR
        data[17] = 0x20; // top-left origin
        data[18] = b;
        data[19] = g;
        data[20] = r;
        return data;
    }

    [Fact]
    public void MbtcPreview_RejectsRootedUishaderPath()
    {
        string gameRoot = Path.Combine(_dir, "game");
        Directory.CreateDirectory(gameRoot);
        string outsideIcon = Path.Combine(_dir, "outside.tga");
        File.WriteAllBytes(outsideIcon, TinyTga(1, 2, 3));
        string mbch = Path.Combine(gameRoot, "outside_class.mbch");
        File.WriteAllText(mbch,
            $"ClassInfo\r\n{{\r\n\tname \"OutsideClass\"\r\n\tuishader \"{outsideIcon}\"\r\n}}\r\n");
        string mbtc = Path.Combine(gameRoot, "outside_team.mbtc");
        File.WriteAllText(mbtc,
            "name \"team\"\r\nClasses\r\n{\r\n\tclass1 \"OutsideClass\"\r\n}\r\n");

        var profile = new GameProfile(new ProfileSettings { Name = "t", GameDirectory = gameRoot });
        new FileService().LoadLooseFiles(profile, [mbtc, mbch]);
        var form = BuildForm(profile, profile.Files.Single(f => f.Extension == ".mbtc"));
        var item = Assert.Single(form.Preview!.Items);

        Assert.False(item.HasIcon);
        Assert.Equal(string.Empty, item.ResolvedPath);
        Assert.True(item.HasNoIcon);
    }

    [Fact]
    public void MbtcPreview_UnsupportedPcxShowsDistinctPlaceholder()
    {
        string pk3 = Path.Combine(_dir, "pcx.pk3");
        using (var archive = ZipFile.Open(pk3, ZipArchiveMode.Create))
        {
            void Add(string name, byte[] bytes)
            {
                var entry = archive.CreateEntry(name);
                using var stream = entry.Open();
                stream.Write(bytes, 0, bytes.Length);
            }

            Add("character/class_pcx.mbch",
                System.Text.Encoding.UTF8.GetBytes(
                    "ClassInfo\r\n{\r\n\tname \"PcxClass\"\r\n\tuishader \"gfx/icon_pcx\"\r\n}\r\n"));
            Add("gfx/icon_pcx.pcx", [1, 2, 3, 4]);
            Add("team/team.mbtc",
                System.Text.Encoding.UTF8.GetBytes(
                    "name \"team\"\r\nClasses\r\n{\r\n\tclass1 \"PcxClass\"\r\n}\r\n"));
        }

        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        new FileService().LoadPk3(profile, pk3);
        var form = BuildForm(profile, profile.Files.Single(f => f.Extension == ".mbtc"));
        var item = Assert.Single(form.Preview!.Items);

        Assert.False(item.HasIcon);
        Assert.Equal("gfx/icon_pcx", item.IconPath);
        Assert.Equal("gfx/icon_pcx.pcx", item.ResolvedPath);
        Assert.Equal("Unsupported image format", item.PlaceholderText);
    }

    [Fact]
    public void MbtcPreview_ResolvesClassAndSubclassIconsFromPk3()
    {
        string pk3 = Path.Combine(_dir, "classes.pk3");
        using (var archive = ZipFile.Open(pk3, ZipArchiveMode.Create))
        {
            void Add(string name, byte[] bytes)
            {
                var entry = archive.CreateEntry(name);
                using var stream = entry.Open();
                stream.Write(bytes, 0, bytes.Length);
            }

            Add("character/class_a.mbch",
                System.Text.Encoding.UTF8.GetBytes(
                    "ClassInfo\r\n{\r\n\tname \"ClassA\"\r\n\tuishader \"gfx/icon_a\"\r\n}\r\n"));
            Add("character/class_sub.mbch",
                System.Text.Encoding.UTF8.GetBytes(
                    "ClassInfo\r\n{\r\n\tname \"SubA\"\r\n\tuishader \"gfx/icon_sub\"\r\n}\r\n"));
            Add("character/class_variant.mbch",
                System.Text.Encoding.UTF8.GetBytes(
                    "ClassInfo\r\n{\r\n\tname \"ClassC\"\r\n\tuishader_10 \"gfx/icon_c\"\r\n}\r\n"));
            Add("gfx/icon_a.tga", TinyTga(255, 0, 0));
            Add("gfx/icon_sub.tga", TinyTga(0, 255, 0));
            Add("gfx/icon_c.tga", TinyTga(0, 0, 255));
            Add("team/team.mbtc",
                System.Text.Encoding.UTF8.GetBytes(
                    "name \"team\"\r\n" +
                    "Classes\r\n{\r\n\tclass1 \"ClassA\"\r\n\tclass2 \"MissingClass\"\r\n\tclass3 \"ClassC\"\r\n}\r\n" +
                    "SubclassesForClass1\r\n{\r\n\tSubclass1 \"SubA\"\r\n}\r\n"));
        }

        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        new FileService().LoadPk3(profile, pk3);
        var mbtcFile = profile.Files.Single(f => f.Extension == ".mbtc");
        var form = BuildForm(profile, mbtcFile);
        var preview = form.Preview!;
        Assert.Equal(4, preview.Items.Count);

        var classItem = preview.Items.Single(i => i.Title == "ClassA");
        Assert.Equal("Class", classItem.TypeLabel);
        Assert.Equal("gfx/icon_a", classItem.IconPath);
        Assert.Equal("gfx/icon_a.tga", classItem.ResolvedPath);
        Assert.True(classItem.HasIcon);
        Assert.Equal([0x89, 0x50, 0x4E, 0x47], classItem.IconBytes![..4]);

        var subclassItem = preview.Items.Single(i => i.Title == "SubA");
        Assert.Equal("Subclass", subclassItem.TypeLabel);
        Assert.Equal("ClassA", subclassItem.ParentTitle);
        Assert.True(subclassItem.HasIcon);
        Assert.Equal("gfx/icon_sub.tga", subclassItem.ResolvedPath);

        var missing = preview.Items.Single(i => i.Title == "MissingClass");
        Assert.False(missing.HasIcon);
        Assert.True(missing.HasNoIcon);
        Assert.Equal("No icon data", missing.PlaceholderText);

        var variant = preview.Items.Single(i => i.Title == "ClassC");
        Assert.Equal("gfx/icon_c", variant.IconPath);
        Assert.True(variant.HasIcon);
        Assert.Equal("gfx/icon_c.tga", variant.ResolvedPath);
    }

    [Fact]
    public void MbtcPreview_ResolvesLooseIconFromGameDirectory()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "gfx"));
        File.WriteAllBytes(Path.Combine(_dir, "gfx", "loose_icon.tga"), TinyTga(10, 20, 30));
        string mbch = Write("loose_class.mbch",
            "ClassInfo\r\n{\r\n\tname \"LooseClass\"\r\n\tuishader \"gfx/loose_icon\"\r\n}\r\n");
        string mbtc = Write("loose_team.mbtc",
            "name \"team\"\r\nClasses\r\n{\r\n\tclass1 \"LooseClass\"\r\n}\r\n");

        var profile = new GameProfile(new ProfileSettings { Name = "t", GameDirectory = _dir });
        new FileService().LoadLooseFiles(profile, [mbtc, mbch]);
        var form = BuildForm(profile, profile.Files.Single(f => f.Extension == ".mbtc"));
        var item = Assert.Single(form.Preview!.Items);

        Assert.True(item.HasIcon);
        Assert.Equal("gfx/loose_icon", item.IconPath);
        Assert.EndsWith("loose_icon.tga", item.ResolvedPath, StringComparison.OrdinalIgnoreCase);
        Assert.Equal([0x89, 0x50, 0x4E, 0x47], item.IconBytes![..4]);
    }

    [Fact]
    public async Task MbtcPreviewItem_OpensMatchingMbchInFormView()
    {
        string mbtc = Write("team_preview.mbtc",
            "name \"team\"\r\nClasses\r\n{\r\n\tclass1 \"ClassA\"\r\n}\r\n");
        string mbch = Write("alpha.mbch",
            "ClassInfo\r\n{\r\n\tname \"ClassA\"\r\n}\r\n");
        var vm = TestApp.CreateViewModel();
        LoadInto(vm, mbtc, mbch);

        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.Extension == ".mbtc"));
        vm.FilterText = "team";
        Assert.DoesNotContain(vm.Rows, r => r.Extension == ".mbch");

        EntryRowViewModel? scrolled = null;
        vm.ScrollToRowRequested += row => scrolled = row;
        var item = Assert.Single(vm.Form!.Preview!.Items);
        await item.OpenAsync();

        Assert.Equal(".mbch", vm.SelectedRow!.Extension);
        Assert.Equal("alpha.mbch", vm.Form!.FileName);
        Assert.Empty(vm.FilterText);
        Assert.Contains(vm.Rows, r => r.Extension == ".mbch");
        Assert.Equal("all", vm.SelectedFileTypeTab!.Id);
        Assert.Same(vm.SelectedRow, scrolled);
    }

    [Fact]
    public void GameImageDecoder_DecodesTgaAndRleToPng()
    {
        byte[] tga = TinyTga(11, 22, 33);
        byte[] png = Assert.IsType<byte[]>(GameImageDecoder.ToDisplayBytes(tga, ".tga"));
        Assert.Equal([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A], png[..8]);

        // Same 1x1 pixel encoded as an RLE packet: header 0x80 | (count-1) then BGR.
        byte[] rle = new byte[22];
        Array.Copy(tga, rle, 18);
        rle[2] = 10; // RLE true-color
        rle[18] = 0x80;
        rle[19] = 33;
        rle[20] = 22;
        rle[21] = 11;
        byte[] rlePng = Assert.IsType<byte[]>(GameImageDecoder.ToDisplayBytes(rle, ".tga"));
        Assert.Equal(png, rlePng);

        byte[] oversized = new byte[18];
        oversized[2] = 2;
        oversized[12] = 0x00;
        oversized[13] = 0x10; // width 4096
        oversized[14] = 0x00;
        oversized[15] = 0x10; // height 4096
        oversized[16] = 24;
        oversized[17] = 0x20;
        Assert.Null(GameImageDecoder.ToDisplayBytes(oversized, ".tga"));
        Assert.Null(GameImageDecoder.ToDisplayBytes([1, 2, 3], ".pcx"));
    }
}
