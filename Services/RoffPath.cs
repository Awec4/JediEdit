using System;
using System.IO;
using System.Numerics;
using static System.Buffers.Binary.BinaryPrimitives;

namespace JediEdit.Services;

// ROFF v2 uses relative XYZ positions and pitch/yaw/roll in degrees.
// Keep world coordinates and milliseconds in both directions.
internal sealed record RoffPath(int Milliseconds, RoffStep[] Steps)
{
    internal const int Limit = 20 + 32 * 100000;
    internal long Duration => (long)Milliseconds * Steps.Length;

    internal static RoffPath Read(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length is < 20 or > Limit || !bytes.StartsWith("ROFF"u8) ||
            ReadInt32LittleEndian(bytes[4..]) != 2 || ReadInt32LittleEndian(bytes[16..]) != 0)
            throw new InvalidDataException("Expected note-free ROFF v2.");
        int count = ReadInt32LittleEndian(bytes[8..]);
        int interval = ReadInt32LittleEndian(bytes[12..]);
        if (count is <= 0 or > 100000 || interval <= 0 || bytes.Length != 20 + count * 32)
            throw new InvalidDataException("Invalid ROFF length or timing.");
        var steps = new RoffStep[count];
        for (int i = 0; i < count; i++)
        {
            var row = bytes[(20 + i * 32)..];
            if (ReadInt32LittleEndian(row[28..]) != 0 || ReadInt32LittleEndian(row[24..]) != -1)
                throw new InvalidDataException("ROFF notes are unsupported.");
            steps[i] = new(Vector(row), Vector(row[12..]));
        }
        return new(interval, steps);

        static Vector3 Vector(ReadOnlySpan<byte> row) => new(ReadSingleLittleEndian(row),
            ReadSingleLittleEndian(row[4..]), ReadSingleLittleEndian(row[8..]));
    }

    internal byte[] Write()
    {
        if (Steps.Length is <= 0 or > 100000 || Milliseconds <= 0)
            throw new InvalidDataException("Invalid ROFF duration.");
        using var buffer = new MemoryStream();
        using var writer = new BinaryWriter(buffer);
        writer.Write("ROFF"u8);
        writer.Write(2);
        writer.Write(Steps.Length);
        writer.Write(Milliseconds);
        writer.Write(0);
        foreach (var step in Steps)
        {
            WriteVector(step.Translation);
            WriteVector(step.Angles);
            writer.Write(-1);
            writer.Write(0);
        }
        return buffer.ToArray();

        void WriteVector(Vector3 value)
        {
            writer.Write(value.X);
            writer.Write(value.Y);
            writer.Write(value.Z);
        }
    }
}

internal readonly record struct RoffStep
{
    public Vector3 Translation { get; }
    public Vector3 Angles { get; }

    public RoffStep(Vector3 translation, Vector3 angles)
    {
        if (!Finite(translation) || !Finite(angles)) throw new InvalidDataException("Non-finite ROFF transform.");
        Translation = translation;
        Angles = angles;
    }

    private static bool Finite(Vector3 value) => float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
}
