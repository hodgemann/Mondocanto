// Copyright 2026 🪿 MAXIMUM GOOSE LABORATORY
// SPDX-License-Identifier: Apache-2.0

using Mondocanto;

namespace Mondocanto.Tests;

public class SampledSoundTests
{
    private string _root = "";

    [SetUp]
    public void SetUp()
    {
        _root = Path.Combine(Path.GetTempPath(), "mondocanto-sampled-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        // The orchestral libraries name middle C "C3" (VSCO/VCSL convention), so a file named C3
        // sounds at MIDI 60; the loader applies a +12 octave offset to those folders. The solo
        // violin uses scientific names (no offset). Fixtures follow the real convention.
        // Piano: the CC0 upright fallback (pp/f dynamics, two round-robins). C3 -> MIDI 60 = 440 Hz.
        string up = Dir("vsco2ce", "Keys", "Upright Nr1");
        Sine(Path.Combine(up, "UR1_C3_f_RR1.wav"), 440, 1.0, 0.8);
        Sine(Path.Combine(up, "UR1_C3_f_RR2.wav"), 550, 1.0, 0.8);   // a different take, distinguishable
        Sine(Path.Combine(up, "UR1_C3_pp_RR1.wav"), 440, 1.0, 0.2);
        // Strings: a short sustain that must loop. A2 (VSCO) -> MIDI 57 = 220 Hz.
        string cel = Dir("vsco2ce", "Strings", "Cello Section", "susvib");
        Sine(Path.Combine(cel, "susvib_A2_v1_1.wav"), 220, 0.2, 0.5);
        // Horn sustain and staccato. C3 -> MIDI 60.
        string hs = Dir("vsco2ce", "Brass", "F Horn", "sus");
        Sine(Path.Combine(hs, "MOHorn_sus_C3_v1_1.wav"), 330, 0.5, 0.6);
        Sine(Path.Combine(hs, "MOHorn_sus_C3_v2_1.wav"), 500, 0.5, 0.6);
        Sine(Path.Combine(hs, "MOHorn_sus_D3_v1_1.wav"), 392, 0.5, 0.6);  // D3 has only one layer
        string hst = Dir("vsco2ce", "Brass", "F Horn", "stac");
        Sine(Path.Combine(hst, "MOHorn_stac_C3_v1_rr1.wav"), 660, 0.3, 0.6);
        Sine(Path.Combine(hst, "MOHorn_stac_C3_v1_rr2.wav"), 660, 0.3, 0.6);
        // Bell. C3 -> MIDI 60.
        string bell = Dir("vcsl", "Idiophones", "Struck Idiophones", "Tubular Bells 1");
        Sine(Path.Combine(bell, "chimes_C3_f_rr1.wav"), 880, 0.6, 0.7);
        SampledVoice.SetLibrary(SampleLibrary.Load(_root));
    }

    [TearDown]
    public void TearDown()
    {
        SampledVoice.SetLibrary(null);
        try { if (Directory.Exists(_root)) Directory.Delete(_root, true); } catch { }
    }

    private string Dir(params string[] parts)
    {
        string p = _root;
        foreach (string s in parts) p = Path.Combine(p, s);
        Directory.CreateDirectory(p);
        return p;
    }

    [Test]
    public void Sampled_Is_Available_With_A_Library()
    {
        Assert.That(SampledVoice.Available, Is.True);
    }

    [TestCase(Timbre.Piano)]
    [TestCase(Timbre.Strings)]
    [TestCase(Timbre.Horn)]
    [TestCase(Timbre.Bell)]
    public void Sampled_Differs_From_House(Timbre timbre)
    {
        Assert.That(Differs(Note(timbre, Sound.House), Note(timbre, Sound.Sampled)), Is.True);
    }

    [TestCase(Timbre.Piano)]
    [TestCase(Timbre.Strings)]
    [TestCase(Timbre.Horn)]
    [TestCase(Timbre.Bell)]
    public void Sampled_Is_Deterministic(Timbre timbre)
    {
        Assert.That(Note(timbre, Sound.Sampled), Is.EqualTo(Note(timbre, Sound.Sampled)));
    }

    [TestCase(Timbre.Piano)]
    [TestCase(Timbre.Strings)]
    [TestCase(Timbre.Horn)]
    [TestCase(Timbre.Bell)]
    public void Sampled_Is_Chunk_Independent(Timbre timbre)
    {
        Assert.That(Note(timbre, Sound.Sampled, chunk: 97), Is.EqualTo(Note(timbre, Sound.Sampled, chunk: 0)));
    }

    [Test]
    public void Pitch_Resamples_From_The_Recorded_Root()
    {
        // The cello take is a 220 Hz sine named A2 in the VSCO convention (MIDI 57), a single take.
        // Playing 57 keeps 220 Hz; playing 69 (+12) reads it twice as fast and sounds 440 Hz. This
        // also pins the octave offset: without it the take would map to MIDI 45 and sound an octave high.
        float[] at57 = Render(Timbre.Strings, 57, 100, 44100, 22050);
        float[] at69 = Render(Timbre.Strings, 69, 100, 44100, 22050);
        Assert.That(Magnitude(at57, 220, 44100), Is.GreaterThan(Magnitude(at57, 440, 44100) * 3));
        Assert.That(Magnitude(at69, 440, 44100), Is.GreaterThan(Magnitude(at69, 220, 44100) * 3));
    }

    [Test]
    public void Velocity_Selects_The_Layer()
    {
        // pp take is 0.2 amplitude, f take 0.8. A soft note picks pp, a hard note picks f.
        float[] soft = Render(Timbre.Piano, 60, 20, 44100, 8000);
        float[] hard = Render(Timbre.Piano, 60, 120, 44100, 8000);
        Assert.That(Peak(hard), Is.GreaterThan(Peak(soft) * 2.5));
    }

    [Test]
    public void Round_Robins_Alternate_But_Are_Deterministic()
    {
        // The two f takes are 440 Hz and 550 Hz. Across many attacks both appear; a fixed attack
        // always gives the same one.
        bool saw440 = false, saw550 = false;
        for (int start = 0; start < 40; start++)
        {
            float[] a = RenderAt(Timbre.Piano, 60, 120, 44100, 4000, start * 1000);
            float[] b = RenderAt(Timbre.Piano, 60, 120, 44100, 4000, start * 1000);
            Assert.That(a, Is.EqualTo(b), "the same attack must render identically");
            double m440 = Magnitude(a, 440, 44100), m550 = Magnitude(a, 550, 44100);
            if (m440 > m550) saw440 = true; else saw550 = true;
        }
        Assert.That(saw440 && saw550, Is.True, "both round-robin takes should be used across attacks");
    }

    [Test]
    public void Strings_Sustain_Loops_Past_The_Sample_End()
    {
        // The take is 0.2 s; a 1 s note must keep sounding well past it via the crossfade loop.
        float[] note = Render(Timbre.Strings, 57, 100, 44100, 44100);
        Assert.That(Energy(note, 13000, 40000), Is.GreaterThan(1e-4f), "the sustain should loop, not stop");
        // No click anywhere in the loop: a clean 220 Hz sine at 44.1 kHz changes by at most ~0.03
        // per sample, so a large sample-to-sample jump means a discontinuity (first entry or wrap).
        float maxJump = 0;
        for (int i = 2206; i < 40000; i++) maxJump = Math.Max(maxJump, Math.Abs(note[i] - note[i - 1]));
        Assert.That(maxJump, Is.LessThan(0.1f), "the loop must be click-free at entry and wrap");
        // The loop must keep CYCLING, not freeze at a constant once past the sample length: the late
        // sustain still varies like the recorded tone rather than sitting at DC.
        double mean = 0;
        for (int i = 22050; i < 40000; i++) mean += note[i];
        mean /= 40000 - 22050;
        double var = 0;
        for (int i = 22050; i < 40000; i++) var += (note[i] - mean) * (note[i] - mean);
        var /= 40000 - 22050;
        Assert.That(var, Is.GreaterThan(1e-5f), "the sustain loop must keep cycling, not freeze at a constant");
    }

    [Test]
    public void Release_Fades_At_The_Sounding_End()
    {
        // A piano note ending at 0.2 s of a 0.5 s buffer is damped to silence shortly after.
        var dst = new float[22050];
        Synth.Add(Timbre.Piano, 60, 100, 0, 8820, 44100, 0, 22050, dst, 0, -1, 0, Sound.Sampled);
        Assert.That(Energy(dst, 10000, 22050), Is.LessThan(1e-5f));
    }

    [Test]
    public void Horn_Staccato_Uses_The_Staccato_Take()
    {
        // The staccato take is 660 Hz; the sustain take is 330 Hz. A staccato horn note picks 660.
        var sus = new float[8000];
        var stac = new float[8000];
        Synth.Add(new ScheduledNote { Timbre = Timbre.Horn, Pitch = 60, Velocity = 50, StartSample = 0, EndSample = 8000, Articulation = Articulation.Sustain }, 44100, 0, 8000, sus, 0, Sound.Sampled);
        Synth.Add(new ScheduledNote { Timbre = Timbre.Horn, Pitch = 60, Velocity = 50, StartSample = 0, EndSample = 8000, Articulation = Articulation.Staccato }, 44100, 0, 8000, stac, 0, Sound.Sampled);
        Assert.That(Magnitude(stac, 660, 44100), Is.GreaterThan(Magnitude(stac, 330, 44100) * 3));
        Assert.That(Magnitude(sus, 330, 44100), Is.GreaterThan(Magnitude(sus, 660, 44100) * 3));
    }

    [Test]
    public void Missing_Library_Renders_Silence()
    {
        SampledVoice.SetLibrary(null);
        Assert.That(Note(Timbre.Piano, Sound.Sampled), Is.EqualTo(new float[4000]));
    }

    [Test]
    public void House_Is_Unchanged_When_A_Sampled_Library_Is_Loaded()
    {
        // Loading samples must not touch the house voice.
        float[] house = Note(Timbre.Piano, Sound.House);
        var baseline = new float[4000];
        Synth.Add(Timbre.Piano, 60, 100, 0, 4000, 8000, 0, 4000, baseline, 0);
        Assert.That(house, Is.EqualTo(baseline));
    }

    [Test]
    public void Pedaled_Piano_Rings_To_The_Pedal_Lift_While_A_Damped_Note_Stops()
    {
        // The performer extends a pedaled note's end to the pedal lift; a damped note ends at its
        // written release. The sampled piano rings under the longer end and stops under the shorter.
        var pedaled = new float[8000];
        var damped = new float[8000];
        Synth.Add(Timbre.Piano, 60, 100, 0, 6000, 8000, 0, 8000, pedaled, 0, 6000, 0, Sound.Sampled);
        Synth.Add(Timbre.Piano, 60, 100, 0, 2000, 8000, 0, 8000, damped, 0, -1, 0, Sound.Sampled);
        Assert.That(Energy(pedaled, 3000, 5500), Is.GreaterThan(1e-5f), "a pedaled note keeps ringing");
        Assert.That(Energy(damped, 2600, 8000), Is.LessThan(1e-6f), "a damped note stops at its release");
    }

    [TestCase(21)]
    [TestCase(40)]
    [TestCase(60)]
    [TestCase(84)]
    [TestCase(108)]
    public void Piano_Sounds_Across_The_Keyboard(int pitch)
    {
        // The fixture has one root (C4); every other pitch resamples from the nearest root and must
        // still sound, finite and in range.
        float[] note = Render(Timbre.Piano, pitch, 100, 44100, 8000);
        Assert.That(Peak(note), Is.GreaterThan(0.001f), "pitch " + pitch + " should sound");
        foreach (float v in note) Assert.That(float.IsFinite(v), Is.True);
    }

    [Test]
    public void Velocity_Above_127_Still_Sounds()
    {
        // Voicing/tenuto lifts can push velocity past 127; slot selection must clamp, not go silent.
        float[] note = Render(Timbre.Piano, 60, 140, 44100, 8000);
        Assert.That(Peak(note), Is.GreaterThan(0.001f), "a lifted velocity above 127 must still sound");
    }

    [Test]
    public void Velocity_Bands_Are_Per_Root_So_A_Note_Uses_Its_Own_Layers()
    {
        // D3 has only v1; C3 has v1+v2. A loud D3 must use D3's own v1 (392 Hz), not fall back to
        // C3's v2 (500 Hz) shifted up — which is what a folder-wide band would do.
        float[] note = Render(Timbre.Horn, 62, 120, 44100, 8000);
        Assert.That(Magnitude(note, 392, 44100), Is.GreaterThan(Magnitude(note, 561, 44100) * 2));
        Assert.That(Magnitude(note, 392, 44100), Is.GreaterThan(Magnitude(note, 500, 44100) * 2));
    }

    [Test]
    public void Sfz_Sample_Path_With_Spaces_Loads()
    {
        // Piano in 162's SFZ sample paths contain spaces ("Piano in 162 Samples\..."). The reader
        // must take the whole path, not stop at the first space. Build a piano-only root so a failed
        // load cannot fall back to an upright.
        string root = Path.Combine(Path.GetTempPath(), "mondocanto-sfz-" + Guid.NewGuid().ToString("N"));
        string pdir = Path.Combine(root, "piano162");
        string sub = Path.Combine(pdir, "Sub Folder");
        Directory.CreateDirectory(sub);
        Sine(Path.Combine(sub, "note.wav"), 440, 0.5, 0.8);
        File.WriteAllText(Path.Combine(pdir, "p.sfz"),
            "<region>\nsample=Sub Folder/note.wav\nlokey=60\nhikey=60\npitch_keycenter=60\nlovel=1\nhivel=127\n");
        try
        {
            SampledVoice.SetLibrary(SampleLibrary.Load(root));
            float[] note = Render(Timbre.Piano, 60, 100, 44100, 8000);
            Assert.That(Peak(note), Is.GreaterThan(0.001f), "the SFZ piano with a spaced sample path must load");
        }
        finally
        {
            SampledVoice.SetLibrary(SampleLibrary.Load(_root));
            try { Directory.Delete(root, true); } catch { }
        }
    }

    // ---- helpers ----

    private static float[] Note(Timbre timbre, Sound sound, int frames = 4000, int rate = 8000, int chunk = 0)
    {
        var dst = new float[frames];
        if (chunk <= 0 || chunk >= frames)
        {
            Synth.Add(timbre, 60, 100, 0, frames, rate, 0, frames, dst, 0, -1, 0, sound);
            return dst;
        }
        for (int at = 0; at < frames; at += chunk)
        {
            int n = Math.Min(chunk, frames - at);
            Synth.Add(timbre, 60, 100, 0, frames, rate, at, n, dst, at, -1, 0, sound);
        }
        return dst;
    }

    private static float[] Render(Timbre timbre, int pitch, int vel, int rate, int frames)
        => RenderAt(timbre, pitch, vel, rate, frames, 0);

    private static float[] RenderAt(Timbre timbre, int pitch, int vel, int rate, int frames, long start)
    {
        var dst = new float[frames];
        Synth.Add(timbre, pitch, vel, start, start + frames, rate, start, frames, dst, 0, -1, 0, Sound.Sampled);
        return dst;
    }

    private static bool Differs(float[] a, float[] b)
    {
        for (int i = 0; i < a.Length; i++)
            if (Math.Abs(a[i] - b[i]) > 1e-6f) return true;
        return false;
    }

    private static float Peak(float[] b)
    {
        float p = 0;
        foreach (float v in b) p = Math.Max(p, Math.Abs(v));
        return p;
    }

    private static float Energy(float[] b, int from, int to)
    {
        double s = 0;
        for (int i = from; i < to; i++) s += (double)b[i] * b[i];
        return (float)(s / (to - from));
    }

    private static double Magnitude(float[] b, double freq, int rate)
    {
        double re = 0, im = 0;
        int from = 1000, to = b.Length - 1000;
        for (int i = from; i < to; i++)
        {
            double phase = 2.0 * Math.PI * freq * i / rate;
            re += b[i] * Math.Cos(phase);
            im += b[i] * Math.Sin(phase);
        }
        return 2.0 * Math.Sqrt(re * re + im * im) / (to - from);
    }

    // Writes a 16-bit mono PCM sine WAV.
    private static void Sine(string path, double freq, double seconds, double amp, int rate = 44100)
    {
        int n = (int)(seconds * rate);
        var data = new byte[n * 2];
        for (int i = 0; i < n; i++)
        {
            double v = amp * Math.Sin(2.0 * Math.PI * freq * i / rate);
            short s = (short)Math.Round(v * 32767);
            data[i * 2] = (byte)(s & 0xFF);
            data[i * 2 + 1] = (byte)((s >> 8) & 0xFF);
        }
        var wav = new List<byte>();
        wav.AddRange(new byte[] { (byte)'R', (byte)'I', (byte)'F', (byte)'F' });
        wav.AddRange(BitConverter.GetBytes((uint)(36 + data.Length)));
        wav.AddRange(new byte[] { (byte)'W', (byte)'A', (byte)'V', (byte)'E' });
        wav.AddRange(new byte[] { (byte)'f', (byte)'m', (byte)'t', (byte)' ' });
        wav.AddRange(BitConverter.GetBytes((uint)16));
        wav.AddRange(BitConverter.GetBytes((ushort)1));
        wav.AddRange(BitConverter.GetBytes((ushort)1));
        wav.AddRange(BitConverter.GetBytes((uint)rate));
        wav.AddRange(BitConverter.GetBytes((uint)(rate * 2)));
        wav.AddRange(BitConverter.GetBytes((ushort)2));
        wav.AddRange(BitConverter.GetBytes((ushort)16));
        wav.AddRange(new byte[] { (byte)'d', (byte)'a', (byte)'t', (byte)'a' });
        wav.AddRange(BitConverter.GetBytes((uint)data.Length));
        wav.AddRange(data);
        File.WriteAllBytes(path, wav.ToArray());
    }
}