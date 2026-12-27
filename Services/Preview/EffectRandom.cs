using System.Numerics;
using JediEdit.Models.Preview;

namespace JediEdit.Services.Preview;

/// <summary>Random numbers that depend only on a seed and a channel, not on the order they are read in.
/// Own code, because the sequence of System.Random can change between .NET versions.</summary>
internal readonly struct EffectRandom(ulong seed)
{
    internal static ulong Mix(ulong value)
    {
        value += 0x9E3779B97F4A7C15;
        value = (value ^ (value >> 30)) * 0xBF58476D1CE4E5B9;
        value = (value ^ (value >> 27)) * 0x94D049BB133111EB;
        return value ^ (value >> 31);
    }

    /// <summary>A number from 0 up to, but not including, 1.</summary>
    public float Next(int channel) => (Mix(seed + (ulong)channel) >> 40) * (1f / (1 << 24));

    public float In(EffectRange range, int channel) => range.First == range.Second ? range.First : range.At(Next(channel));

    /// <summary>Uses three channels, starting at <paramref name="channel"/>.</summary>
    public Vector3 In(EffectVectorRange range, int channel) => range.First == range.Second
        ? range.First : range.At(new(Next(channel), Next(channel + 1), Next(channel + 2)));
}
