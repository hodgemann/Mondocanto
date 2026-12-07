// Copyright 2026 🪿 MAXIMUM GOOSE LABORATORY
// SPDX-License-Identifier: Apache-2.0

using Mondocanto;

namespace Mondocanto.Tests;

// Realism refinements of the sampled voice: velocity-layer crossfading, a recorded piano damper
// fall at the release, and natural (recorded-contour) strings/horn releases. Each is pinned with a
// small synthetic fixture so the behaviour is checked without the multi-GB shipped libraries.
public class SampledRealismTests
{
    private string _root = "";

    [SetUp]
    public void SetUp()
    {
        _root = Path.Combine(Path.GetTempPath(), "mondocanto-realism-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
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

    // ---- velocity-layer crossfading ----

    [Test]
    public void Velocity_Crossfades_Between_Adjacent_Layers()
    {
        // Two layers at C4: pp (0.2) and f (0.8), bands 1-63 and 64-127, centres 32 and 95.5.
        // Gain scales with velocity, so compare gain-normalised peaks. At the pp centre (32) the
        // note is pure pp; at 63 — still inside the pp band — a crossfade must already blend f in,
        // raising the normalised peak above pure pp. A hard switch would leave it equal to pp.
        string up = Dir("vsco2ce", "Keys", "Upright Nr1");
        Sine(Path.Combine(up, "UR1_C3_pp_RR1.wav"), 440, 1.0, 0.2);
        Sine(Path.Combine(up, "UR1_C3_f_RR1.wav"), 440, 1.0, 0.8);
        SampledVoice.SetLibrary(SampleLibrary.Load(_root));

        double centre = NormPeak(Render(Timbre.Piano, 60, 32, 44100, 8000), 32);
        double edge = NormPeak(Render(Timbre.Piano, 60, 63, 44100, 8000), 63);
        double fCentre = NormPeak(Render(Timbre.Piano, 60, 96, 44100, 8000), 96);
        Assert.That(edge, Is.GreaterThan(centre * 1.3), "the pp band edge must blend the f layer in");
        Assert.That(edge, Is.LessThan(fCentre), "the blend must stay below the pure f layer");
    }

    private static double NormPeak(float[] b, int vel) => Peak(b) / (vel / 127.0);

    [Test]
    public void Velocity_Crossfade_Is_Deterministic_And_Chunk_Independent()
    {
        string up = Dir("vsco2ce", "Keys", "Upright Nr1");
        Sine(Path.Combine(up, "UR1_C3_pp_RR1.wav"), 440, 1.0, 0.2);
        Sine(Path.Combine(up, "UR1_C3_f_RR1.wav"), 440, 1.0, 0.8);
        SampledVoice.SetLibrary(SampleLibrary.Load(_root));
        float[] a = Render(Timbre.Piano, 60, 64, 44100, 8000);
        float[] b = Render(Timbre.Piano, 60, 64, 44100, 8000);
        Assert.That(a, Is.EqualTo(b));
        var chunked = new float[8000];
        for (int at = 0; at < 8000; at += 97)
        {
            int n = Math.Min(97, 8000 - at);
            Synth.Add(Timbre.Piano, 60, 64, 0, 8000, 44100, at, n, chunked, at, -1, 0, Sound.Sampled);
        }
        Assert.That(chunked, Is.EqualTo(a));
    }

    // ---- recorded piano damper fall ----

    private void PianoWithDamper()
    {
        // A piano162-style SFZ with a pedal-on take (long ring) and a pedal-off take whose tail
        // carries a recorded damper fall: quiet ring, then a clear bump, then silence.
        string pdir = Dir("piano162");
        Sine(Path.Combine(pdir, "on.wav"), 440, 1.0, 0.8);
        DamperTake(Path.Combine(pdir, "off.wav"));
        File.WriteAllText(Path.Combine(pdir, "p.sfz"),
            "<region>\nsample=on.wav\nlokey=60\nhikey=60\npitch_keycenter=60\nlovel=1\nhivel=127\nlocc64=64\n" +
            "<region>\nsample=off.wav\nlokey=60\nhikey=60\npitch_keycenter=60\nlovel=1\nhivel=127\nhicc64=63\n");
        SampledVoice.SetLibrary(SampleLibrary.Load(_root));
    }

    [Test]
    public void Piano_Damper_Fall_Sounds_Past_The_Written_Release()
    {
        PianoWithDamper();
        // A 0.2 s note in a 0.6 s buffer: the recorded damper fall rings past the written end.
        var dst = new float[26460];
        Synth.Add(Timbre.Piano, 60, 100, 0, 8820, 44100, 0, 26460, dst, 0, -1, 0, Sound.Sampled);
        Assert.That(Energy(dst, 9500, 20000), Is.GreaterThan(1e-6f), "the recorded damper fall must sound after the release");
        Assert.That(Energy(dst, 24000, 26460), Is.LessThan(1e-7f), "the damper fall must settle to silence");
    }

    [Test]
    public void Piano_Damper_Is_Chunk_Independent()
    {
        PianoWithDamper();
        var whole = new float[26460];
        Synth.Add(Timbre.Piano, 60, 100, 0, 8820, 44100, 0, 26460, whole, 0, -1, 0, Sound.Sampled);
        var chunked = new float[26460];
        for (int at = 0; at < 26460; at += 1000)
        {
            int n = Math.Min(1000, 26460 - at);
            Synth.Add(Timbre.Piano, 60, 100, 0, 8820, 44100, at, n, chunked, at, -1, 0, Sound.Sampled);
        }
        Assert.That(chunked, Is.EqualTo(whole));
    }

    [Test]
    public void Piano_Without_Damper_Takes_Stops_At_The_Release()
    {
        // The upright fallback has no pedal-off takes: the house fade still ends the note cleanly.
        string up = Dir("vsco2ce", "Keys", "Upright Nr1");
        Sine(Path.Combine(up, "UR1_C3_f_RR1.wav"), 440, 1.0, 0.8);
        SampledVoice.SetLibrary(SampleLibrary.Load(_root));
        var dst = new float[22050];
        Synth.Add(Timbre.Piano, 60, 100, 0, 8820, 44100, 0, 22050, dst, 0, -1, 0, Sound.Sampled);
        Assert.That(Energy(dst, 10000, 22050), Is.LessThan(1e-5f));
    }

    // ---- natural strings/horn release ----

    [Test]
    public void Strings_Loop_Does_Not_Dip_Into_The_Recorded_Release()
    {
        // A cello take: 1 s steady sustain, then a long 1.5 s recorded release. A 3 s note loops the
        // take; the loop must cycle the steady sustain only, not dip into the quiet release each pass.
        string cel = Dir("vsco2ce", "Strings", "Cello Section", "susvib");
        SustainThenRelease(Path.Combine(cel, "susvib_A2_v1_1.wav"), 220, sustainSecs: 1.0, releaseSecs: 1.5);
        SampledVoice.SetLibrary(SampleLibrary.Load(_root));
        float[] note = Render(Timbre.Strings, 57, 100, 44100, 132300);
        double early = Energy(note, 5000, 15000);
        double late = Energy(note, 110000, 120000);
        Assert.That(late, Is.GreaterThan(early * 0.5), "the sustain loop must not cycle through the recorded release");
    }

    [Test]
    public void Strings_Release_Follows_The_Recorded_Contour_Not_A_Linear_Ramp()
    {
        // The recorded release drops fast then settles. The house fade must follow that contour, so
        // the level just after the release starts is well below a linear ramp's halfway point.
        string cel = Dir("vsco2ce", "Strings", "Cello Section", "susvib");
        SustainThenRelease(Path.Combine(cel, "susvib_A2_v1_1.wav"), 220, sustainSecs: 1.0, releaseSecs: 0.5);
        SampledVoice.SetLibrary(SampleLibrary.Load(_root));
        // A 0.5 s note: the 100 ms house fade is the last 0.1 s (samples 17640..22050). The recorded
        // contour is cubic (front-loaded): at 80% progress it is 0.2^3 = 0.008 of the start, where a
        // linear ramp would still be at 0.2. So the late fade is near-silent under the contour.
        float[] note = Render(Timbre.Strings, 57, 100, 44100, 22050);
        Assert.That(Energy(note, 17640, 18081), Is.GreaterThan(1e-6f), "the release still sounds at its start");
        Assert.That(Energy(note, 21168, 21609), Is.LessThan(1e-5f), "a front-loaded contour is near-silent at 80% progress");
        Assert.That(Energy(note, 21900, 22050), Is.LessThan(1e-7f), "the release reaches silence at the end");
    }

    // ---- the conductor must mix the damper fall past the score end ----

    [Test]
    public void Conductor_Mixes_The_Damper_Fall_Past_The_Score_End()
    {
        PianoWithDamper();
        // The same note ends at the score end in a 4-tick score, but has a rest after it in an
        // 8-tick score. The note and its recorded damper fall must render identically in both:
        // the conductor must keep mixing the fall past the musical end, not cut it there.
        float[] shortScore = ConductorRender(lengthTicks: 4, frames: 12000);
        float[] longScore = ConductorRender(lengthTicks: 8, frames: 12000);
        Assert.That(shortScore, Is.EqualTo(longScore),
            "the damper fall past the note end must not depend on trailing rests in the score");
    }

    private float[] ConductorRender(int lengthTicks, int frames)
        => ConductorRender(lengthTicks, frames, noteDuration: 4, tempo: 60, cues: null, expression: 100);

    private float[] ConductorRender(int lengthTicks, int frames, int noteDuration, int tempo,
        IList<(long Bar, int Level)>? cues, int expression)
    {
        var score = new Score
        {
            Id = "t",
            Divisions = 4,
            BeatsPerBar = 4,
            TempoBpm = tempo,
            LengthTicks = lengthTicks,
            Voices = new[] { new Voice { Id = "p", Timbre = Timbre.Piano } },
            Notes = new[] { new ScoreNote { Voice = 0, Pitch = 60, Start = 0, Duration = noteDuration, Velocity = 100 } },
        };
        var rotation = new Rotation();
        rotation.Add(score);
        var conductor = new Conductor(rotation, new PerformancePlan(1, 0, expression, 8000) { Sound = Sound.Sampled }, cues);
        conductor.HoldAtPieceEnd = true;
        var mixed = new float[frames];
        var buffer = new float[1000];
        for (int at = 0; at < frames; at += 1000)
        {
            conductor.Mix(buffer, 1, 1f);
            Array.Copy(buffer, 0, mixed, at, 1000);
        }
        return mixed;
    }

    [Test]
    public void A_Cue_Bar_Does_Not_Cut_A_Fall_Still_Ringing()
    {
        PianoWithDamper();
        // At 240 bpm a tick is 500 frames: bar 2 is at 8000, the note ends at 7000 (14 ticks), and
        // its recorded damper fall rings past bar 2. A same-level cue at bar 2 must not cut that
        // fall: the render must match the no-cue render of the same score.
        // Expression 0 is the page at every level, and the one piano voice plays at all levels, so
        // a level-changing cue at bar 2 must render identically to no cue — except that the join it
        // triggers must not drop the note whose fall still rings past the bar.
        var cues = new List<(long Bar, int Level)> { (2, 3) };
        float[] noCue = ConductorRender(32, 12000, noteDuration: 14, tempo: 240, cues: null, expression: 0);
        float[] withCue = ConductorRender(32, 12000, noteDuration: 14, tempo: 240, cues: cues, expression: 0);
        Assert.That(withCue, Is.EqualTo(noCue),
            "a cue bar must keep a note whose damper fall still rings past it");
    }

    // ---- helpers ----

    private static float[] Render(Timbre timbre, int pitch, int vel, int rate, int frames)
    {
        var dst = new float[frames];
        Synth.Add(timbre, pitch, vel, 0, frames, rate, 0, frames, dst, 0, -1, 0, Sound.Sampled);
        return dst;
    }

    private static float Peak(float[] b)
    {
        float p = 0;
        foreach (float v in b) p = Math.Max(p, Math.Abs(v));
        return p;
    }

    private static double Energy(float[] b, int from, int to)
    {
        double s = 0;
        for (int i = from; i < to; i++) s += (double)b[i] * b[i];
        return s / (to - from);
    }

    private static void Sine(string path, double freq, double seconds, double amp, int rate = 44100)
        => Wav(path, rate, Enumerable.Range(0, (int)(seconds * rate)).Select(i => amp * Math.Sin(2.0 * Math.PI * freq * i / rate)));

    // A pedal-off take: quiet ring, a clear damper bump, then a short settle to silence.
    private static void DamperTake(string path, int rate = 44100)
    {
        var samples = new List<double>();
        for (int i = 0; i < (int)(0.6 * rate); i++) samples.Add(0.05 * Math.Sin(2.0 * Math.PI * 440 * i / rate));
        for (int i = 0; i < (int)(0.15 * rate); i++)
        {
            double env = 1.0 - (double)i / (0.15 * rate);
            samples.Add(0.5 * env * Math.Sin(2.0 * Math.PI * 120 * i / rate));
        }
        for (int i = 0; i < (int)(0.05 * rate); i++) samples.Add(0.0);
        Wav(path, rate, samples);
    }

    // A sustained take with a recorded release: steady tone, then a fast front-loaded drop to silence.
    private static void SustainThenRelease(string path, double freq, double sustainSecs, double releaseSecs, int rate = 44100)
    {
        var samples = new List<double>();
        for (int i = 0; i < (int)(sustainSecs * rate); i++) samples.Add(0.6 * Math.Sin(2.0 * Math.PI * freq * i / rate));
        int rn = (int)(releaseSecs * rate);
        for (int i = 0; i < rn; i++)
        {
            double p = (double)i / rn;
            double env = Math.Pow(1.0 - p, 3.0);   // fast initial drop, long quiet tail
            samples.Add(0.6 * env * Math.Sin(2.0 * Math.PI * freq * (sustainSecs * rate + i) / rate));
        }
        Wav(path, rate, samples);
    }

    private static void Wav(string path, int rate, IEnumerable<double> samples)
    {
        var data = new List<byte>();
        foreach (double v in samples)
        {
            short s = (short)Math.Round(Math.Max(-1, Math.Min(1, v)) * 32767);
            data.Add((byte)(s & 0xFF));
            data.Add((byte)((s >> 8) & 0xFF));
        }
        var wav = new List<byte>();
        wav.AddRange(new byte[] { (byte)'R', (byte)'I', (byte)'F', (byte)'F' });
        wav.AddRange(BitConverter.GetBytes((uint)(36 + data.Count)));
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
        wav.AddRange(BitConverter.GetBytes((uint)data.Count));
        wav.AddRange(data);
        File.WriteAllBytes(path, wav.ToArray());
    }
}