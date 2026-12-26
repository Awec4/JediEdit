using System;
using System.Text;
using JediEdit.Models.Fa;
using Xunit;

namespace JediEdit.Tests;

public class EncodingDetectorTests
{
    [Fact]
    public void DetectsUtf8WithoutBom()
    {
        byte[] bytes = "name\t\t\"kylé\"\r\n"u8.ToArray();
        var detected = EncodingDetector.Detect(bytes);
        Assert.Equal(EncodingDetector.Utf8NoBom.EncodingName, detected.Encoding.EncodingName);
        Assert.Equal(0, detected.BomLength);
    }

    [Fact]
    public void DetectsUtf8Bom()
    {
        byte[] bytes = [0xEF, 0xBB, 0xBF, .. "name x"u8];
        var detected = EncodingDetector.Detect(bytes);
        Assert.Equal(3, detected.BomLength);
    }

    [Fact]
    public void FallsBackToWindows1252_ForInvalidUtf8()
    {
        // 0x93/0x94 smart quotes are invalid UTF-8 but valid Windows-1252.
        byte[] bytes = [(byte)'a', 0x93, (byte)'b', (byte)'c'];
        var detected = EncodingDetector.Detect(bytes);
        Assert.Equal(1252, detected.Encoding.CodePage);
    }

    [Fact]
    public void PlainAscii_IsWindows1252()
    {
        Assert.Equal(1252, EncodingDetector.Detect("name x\r\n"u8.ToArray()).Encoding.CodePage);
        Assert.Equal(1252, EncodingDetector.Detect([]).Encoding.CodePage);
    }

    [Fact]
    public void Windows1252_RoundTripsAllByteValues()
    {
        var allBytes = Enumerable.Range(0, 256).Select(i => (byte)i).ToArray();
        var detected = EncodingDetector.Detect(allBytes);
        Assert.Equal(1252, detected.Encoding.CodePage);

        string text = detected.Encoding.GetString(allBytes, 0, allBytes.Length);
        byte[] encoded = detected.Encoding.GetBytes(text);
        Assert.Equal(allBytes, encoded);
    }

    [CorpusFact]
    public void RoundTripsNonUtf8CorpusFile()
    {
        // Luke.jkb contains one non-ASCII Windows-1252 byte.
        string path = Path.Combine(TestPaths.ExampleFiles, "botfiles", "Luke.jkb");

        byte[] bytes = File.ReadAllBytes(path);
        var detected = EncodingDetector.Detect(bytes);
        string text = detected.Encoding.GetString(bytes, detected.BomLength, bytes.Length - detected.BomLength);
        string serialized = FaParser.Parse(text).Serialize();
        Assert.Equal(bytes, detected.Encoding.GetBytes(serialized));
    }
}
