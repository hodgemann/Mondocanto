// Copyright 2026 🪿 MAXIMUM GOOSE LABORATORY
// SPDX-License-Identifier: Apache-2.0

using Mondocanto;

namespace Mondocanto.Tests;

public class SampleWavTests
{
    [Test]
    public void Decodes_16Bit_Mono()
    {
        byte[] wav = Wav(1, 44100, 16, 1, new short[] { 0, 16384, -16384, 32767, -32768 });
        Assert.That(SampleWav.TryDecode(wav, out float[] mono, out int rate), Is.True);
        Assert.That(rate, Is.EqualTo(44100));
        Assert.That(mono.Length, Is.EqualTo(5));
        Assert.That(mono[0], Is.EqualTo(0f));
        Assert.That(mono[1], Is.EqualTo(0.5f).Within(1e-4f));
        Assert.That(mono[2], Is.EqualTo(-0.5f).Within(1e-4f));
        Assert.That(mono[3], Is.EqualTo(32767f / 32768f).Within(1e-4f));
        Assert.That(mono[4], Is.EqualTo(-1f).Within(1e-4f));
    }

    [Test]
    public void Decodes_24Bit_Mono()
    {
        // 0x400000 = +0.5, 0xC00000 = -0.5 (two's complement 24-bit)
        byte[] data = { 0x00, 0x00, 0x40, 0x00, 0x00, 0xC0 };
        byte[] wav = WavRaw(1, 48000, 24, 1, data);
        Assert.That(SampleWav.TryDecode(wav, out float[] mono, out int rate), Is.True);
        Assert.That(rate, Is.EqualTo(48000));
        Assert.That(mono[0], Is.EqualTo(0.5f).Within(1e-5f));
        Assert.That(mono[1], Is.EqualTo(-0.5f).Within(1e-5f));
    }

    [Test]
    public void Decodes_32Bit_Int_Mono()
    {
        byte[] data = BitConverter.GetBytes(int.MaxValue / 2);
        byte[] wav = WavRaw(1, 22050, 32, 1, data);
        Assert.That(SampleWav.TryDecode(wav, out float[] mono, out _), Is.True);
        Assert.That(mono[0], Is.EqualTo(0.5f).Within(1e-4f));
    }

    [Test]
    public void Decodes_32Bit_Float_Mono()
    {
        byte[] data = BitConverter.GetBytes(0.25f);
        byte[] wav = WavRaw(3, 44100, 32, 1, data);
        Assert.That(SampleWav.TryDecode(wav, out float[] mono, out _), Is.True);
        Assert.That(mono[0], Is.EqualTo(0.25f).Within(1e-6f));
    }

    [Test]
    public void Decodes_64Bit_Float_Mono()
    {
        byte[] data = BitConverter.GetBytes(-0.75);
        byte[] wav = WavRaw(3, 44100, 64, 1, data);
        Assert.That(SampleWav.TryDecode(wav, out float[] mono, out _), Is.True);
        Assert.That(mono[0], Is.EqualTo(-0.75f).Within(1e-6f));
    }

    [Test]
    public void Averages_Stereo_To_Mono()
    {
        // L=+1.0, R=-1.0 -> mono 0; L=+0.5, R=+0.5 -> mono 0.5
        byte[] wav = Wav(1, 44100, 16, 2, new short[] { 32767, -32768, 16384, 16384 });
        Assert.That(SampleWav.TryDecode(wav, out float[] mono, out _), Is.True);
        Assert.That(mono.Length, Is.EqualTo(2));
        Assert.That(mono[0], Is.EqualTo(0f).Within(1e-4f));
        Assert.That(mono[1], Is.EqualTo(0.5f).Within(1e-4f));
    }

    [Test]
    public void Skips_Unknown_Chunks()
    {
        byte[] pcm = BitConverter.GetBytes((short)16384);
        var body = new List<byte>();
        // A LIST chunk before fmt/data, and a smpl chunk after data.
        body.AddRange(Chunk("LIST", new byte[] { 1, 2, 3 })); // odd size -> pad byte
        body.AddRange(FmtChunk(1, 44100, 16, 1));
        body.AddRange(Chunk("data", pcm));
        body.AddRange(Chunk("smpl", new byte[36]));
        byte[] wav = Riff(body.ToArray());
        Assert.That(SampleWav.TryDecode(wav, out float[] mono, out int rate), Is.True);
        Assert.That(rate, Is.EqualTo(44100));
        Assert.That(mono.Length, Is.EqualTo(1));
        Assert.That(mono[0], Is.EqualTo(0.5f).Within(1e-4f));
    }

    [Test]
    public void Decodes_Extensible_Format()
    {
        byte[] pcm = BitConverter.GetBytes((short)-16384);
        // fmt chunk of 40 bytes: WAVE_FORMAT_EXTENSIBLE (0xFFFE), cbSize=22, SubFormat GUID = PCM (1)
        var fmt = new List<byte>();
        fmt.AddRange(BitConverter.GetBytes((ushort)0xFFFE));
        fmt.AddRange(BitConverter.GetBytes((ushort)1));   // channels
        fmt.AddRange(BitConverter.GetBytes((uint)44100));
        fmt.AddRange(BitConverter.GetBytes((uint)2));     // byte rate
        fmt.AddRange(BitConverter.GetBytes((ushort)2));   // block align
        fmt.AddRange(BitConverter.GetBytes((ushort)16));  // bits
        fmt.AddRange(BitConverter.GetBytes((ushort)22));  // cbSize
        fmt.AddRange(BitConverter.GetBytes((ushort)16));  // valid bits
        fmt.AddRange(BitConverter.GetBytes((uint)0));     // channel mask
        fmt.AddRange(BitConverter.GetBytes((ushort)1));   // SubFormat = PCM
        fmt.AddRange(new byte[14]);                        // rest of GUID
        var body = new List<byte>();
        body.AddRange(Chunk("fmt ", fmt.ToArray()));
        body.AddRange(Chunk("data", pcm));
        byte[] wav = Riff(body.ToArray());
        Assert.That(SampleWav.TryDecode(wav, out float[] mono, out _), Is.True);
        Assert.That(mono[0], Is.EqualTo(-0.5f).Within(1e-4f));
    }

    [Test]
    public void Decodes_Truncated_Data_As_Far_As_Present()
    {
        // Declare 4 frames but only provide 2.
        byte[] wav = Wav(1, 44100, 16, 1, new short[] { 16384, -16384, 0, 0 });
        byte[] cut = new byte[wav.Length - 4];
        Array.Copy(wav, cut, cut.Length);
        Assert.That(SampleWav.TryDecode(cut, out float[] mono, out _), Is.True);
        Assert.That(mono.Length, Is.EqualTo(2));
    }

    [Test]
    public void Rejects_Malformed()
    {
        Assert.That(SampleWav.TryDecode(Array.Empty<byte>(), out _, out _), Is.False);
        Assert.That(SampleWav.TryDecode(new byte[44], out _, out _), Is.False);
        byte[] notRiff = Wav(1, 44100, 16, 1, new short[] { 0 });
        notRiff[0] = (byte)'X';
        Assert.That(SampleWav.TryDecode(notRiff, out _, out _), Is.False);
    }

    [Test]
    public void Rejects_Unsupported_Bit_Depth()
    {
        byte[] wav = WavRaw(1, 44100, 8, 1, new byte[] { 128 });
        Assert.That(SampleWav.TryDecode(wav, out _, out _), Is.False);
    }

    // ---- WAV builders ----

    private static byte[] Wav(int format, int rate, int bits, int channels, short[] samples)
    {
        var data = new byte[samples.Length * 2];
        for (int i = 0; i < samples.Length; i++)
        {
            data[i * 2] = (byte)(samples[i] & 0xFF);
            data[i * 2 + 1] = (byte)((samples[i] >> 8) & 0xFF);
        }
        return WavRaw(format, rate, bits, channels, data);
    }

    private static byte[] WavRaw(int format, int rate, int bits, int channels, byte[] data)
    {
        var body = new List<byte>();
        body.AddRange(FmtChunk(format, rate, bits, channels));
        body.AddRange(Chunk("data", data));
        return Riff(body.ToArray());
    }

    private static byte[] FmtChunk(int format, int rate, int bits, int channels)
    {
        var fmt = new List<byte>();
        fmt.AddRange(BitConverter.GetBytes((ushort)format));
        fmt.AddRange(BitConverter.GetBytes((ushort)channels));
        fmt.AddRange(BitConverter.GetBytes((uint)rate));
        fmt.AddRange(BitConverter.GetBytes((uint)(rate * channels * bits / 8)));
        fmt.AddRange(BitConverter.GetBytes((ushort)(channels * bits / 8)));
        fmt.AddRange(BitConverter.GetBytes((ushort)bits));
        return Chunk("fmt ", fmt.ToArray());
    }

    private static byte[] Chunk(string id, byte[] data)
    {
        var c = new List<byte>();
        foreach (char ch in id) c.Add((byte)ch);
        c.AddRange(BitConverter.GetBytes((uint)data.Length));
        c.AddRange(data);
        if ((data.Length & 1) != 0) c.Add(0);
        return c.ToArray();
    }

    private static byte[] Riff(byte[] body)
    {
        var w = new List<byte>();
        w.AddRange(new byte[] { (byte)'R', (byte)'I', (byte)'F', (byte)'F' });
        w.AddRange(BitConverter.GetBytes((uint)(4 + body.Length)));
        w.AddRange(new byte[] { (byte)'W', (byte)'A', (byte)'V', (byte)'E' });
        w.AddRange(body);
        return w.ToArray();
    }
}