using JediEdit.Services.Audio;

namespace JediEdit.Tests;

public sealed partial class AssetAuthoringTests
{
    [Fact]
    public async Task ConvertedSoundIsStagedUnderItsNewNameAndSaved()
    {
        string source = Pack("a.pk3", ("sound/on.mp3", SoundSamplesTests.VariableMp3), ("sound/off.mp3", [1]));
        byte[] before = File.ReadAllBytes(source);
        var browser = await SelectSounds(r => r.GamePath == "sound/on.mp3");
        using (var conversion = browser.ConvertSound())
        {
            await conversion.Review.Running;
            Assert.Contains(conversion.Review.Changes, c => c.Contains("becomes sound/on.wav"));
            Assert.False(browser.HasChanges);
            conversion.Stage();
            Assert.Contains("(converted sound)", browser.Selected!.Description);
            // The asset is no longer the one that was converted.
            Assert.Throws<InvalidOperationException>(conversion.Stage);
        }
        string target = Path.Combine(_dir, "converted.pk3");
        await browser.SaveAsync(target, Token);
        var members = Members(target);
        Assert.Equal(["sound/off.mp3", "sound/on.wav"], members.Keys.Order());
        Assert.Equal((44_100, 1), SoundSamples.ReadFormat(members["sound/on.wav"]));
        Assert.Equal(before, File.ReadAllBytes(source));
    }

    [Fact]
    public async Task ConversionReportsATakenNameAndKeepsTheFormatOfLooseFiles()
    {
        Pack("a.pk3", ("sound/on.mp3", SoundSamplesTests.VariableMp3), ("sound/on.wav", [1]));
        var browser = await SelectSounds(r => r.GamePath == "sound/on.mp3");
        using var conversion = browser.ConvertSound();
        await conversion.Review.Running;
        Assert.False(conversion.Review.CanStage);
        Assert.Throws<InvalidOperationException>(conversion.Stage);
        Assert.False(browser.HasChanges);

        using var loose = new ViewModels.SoundConversionViewModel("sound/a.wav", false, _ => SoundPlayerTests.Wav(1), path => path);
        await loose.Running;
        Assert.Equal("sound/a.wav", loose.Destination);
        Assert.True(loose.CanStage);
    }
}
