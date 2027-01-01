using System.Text;
using JediEdit.Models.Game;
using JediEdit.Services.Preview;

namespace JediEdit.Tests;

public sealed class EventEditingTests
{
    [Theory]
    [InlineData(GameKind.JA, "animevents.cfg", true)]
    [InlineData(GameKind.MB2, "animevents_red.cfg", true)]
    [InlineData(GameKind.SWGL, "animevents_red.cfg", false)]
    public async Task SimultaneousEventsUseTheCorrectReverseClipAndToken(GameKind game, string fileName, bool supported)
    {
        var vm = TestApp.CreateViewModel();
        var profile = new GameProfile(new ProfileSettings { Kind = game });
        vm.SetActiveProfile(profile);
        const string text = "include other\r\nLOWEREVENTS\n{\n" +
            "RUN AEV_EFFECT 1 first none 100\nRUN AEV_EFFECT 1 second none 100 // retain\r\n" +
            "RUN AEV_SOUND 2 a.wav 0 0 80\nRUN AEV_FOOTSTEP 1 left 80\n" +
            "RUN AEV_FOOTSTEP 1 left 80 extra\nRUN AEV_UNKNOWN 0 unchanged\n}";
        profile.AddFile(new GameFile("RUN 0 9 0 10"u8.ToArray(), "other/animation.cfg", "a.pk3", null, 0));
        profile.AddFile(new GameFile("RUN 4 2 0 -10"u8.ToArray(), "hero/animation.cfg", "a.pk3", null, 0));
        var file = new GameFile(Encoding.UTF8.GetBytes(text), "hero/" + fileName, "a.pk3", null, 0);
        profile.AddFile(file);
        vm.RebuildRows();
        await vm.OpenFileInFormAsync(file);
        Assert.Equal(supported, vm.HasAnimationRanges);
        if (!supported) return;
        Assert.Equal(16, vm.AnimationRanges.Count);
        Assert.NotEqual(vm.AnimationRanges[0].Name, vm.AnimationRanges[4].Name);
        vm.ApplyRange();
        Assert.False(file.HasPendingEdits);
        vm.SelectedRange = vm.AnimationRanges[8];
        Assert.Contains("outside", vm.OperandHint);
        vm.RangeOperands = "3";
        vm.ApplyRange();
        Assert.NotEmpty(vm.RangeError);
        Assert.Equal(text, file.CurrentText);
        vm.RangeOperands = "0";
        vm.ApplyRange();
        vm.SelectedRange = vm.AnimationRanges[5];
        string before = file.CurrentText;
        vm.RangeOperands = "effects//hidden";
        vm.ApplyRange();
        Assert.NotEmpty(vm.RangeError);
        Assert.Equal(before, file.CurrentText);
        vm.RangeOperands = "new";
        vm.ApplyRange();
        Assert.Equal(text.Replace("SOUND 2", "SOUND 0").Replace("second", "new"), file.CurrentText);
        var events = AnimationEvents.Parse(file.CurrentText, [new("RUN", 4, 2, 0, -10)], []).Effects;
        Assert.Equal(new[] { "first", "new" }, events.Select(e => e.Effect));
        Assert.All(events, e => Assert.Equal(5, e.Frame));
    }
}
