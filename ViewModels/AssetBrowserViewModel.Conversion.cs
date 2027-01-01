using System;
using System.IO;
using JediEdit.Services;
using JediEdit.Services.Audio;
using JediEdit.Services.Preview;

namespace JediEdit.ViewModels;

public sealed partial class AssetBrowserViewModel
{
    public bool CanConvertSound => CanReplace && IsSound(Selected!);

    /// <summary>Converts the current bytes of the selected sound. Nothing is staged before the caller says so.</summary>
    internal SoundConversionSession ConvertSound(Mp3Encoder? encoder = null)
    {
        if (!CanConvertSound) throw new InvalidOperationException("Select an active sound to convert.");
        var row = Selected!;
        var expected = row.Change;
        var review = new SoundConversionViewModel(row.GamePath, CanEditPath,
            token => SaveService.ReadMember(row.Member, expected?.Payload, AssetResolver.MaxAssetBytes, token),
            path => path == row.GamePath ? path : ResolveMove(row, path).Path, encoder);
        return new(review, () =>
        {
            if (review.Result is not { } result) throw new InvalidOperationException("The sound is not converted.");
            if (Selected != row || !CanConvertSound || !ReferenceEquals(row.Change, expected))
                throw new InvalidOperationException("Asset changed. Convert the sound again.");
            row.Member.Stamp.Verify(row.Member.Source);
            if (expected?.Payload is FileReplacement file) file.Stamp.Verify(file.Path);
            var payload = new SoundReplacement(result.Bytes);
            string path = review.Destination == row.GamePath ? row.GamePath : ResolveMove(row, review.Destination).Path;
            Stage(row, expected is { } change ? change with { Payload = payload, Destination = path }
                : new AssetEdit(row.Member, path, payload));
        });
    }
}

internal sealed class SoundConversionSession(SoundConversionViewModel review, Action stage) : IDisposable
{
    internal SoundConversionViewModel Review => review;
    internal void Stage() => stage();
    public void Dispose() => review.Dispose();
}
