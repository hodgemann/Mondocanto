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
    public void Piano_Quiet_Damper_Thump_Is_Still_Detected()
    {
        // The real Piano in 162 pedal-off thumps sit only ~2-3.5x above the settled noise floor.
        // A quiet thump (2.2x here) is a genuine recorded damper fall and must still sound — a
        // threshold that rejects it drops the fall from nearly half the real takes.
        string pdir = Dir("piano162");
        Sine(Path.Combine(pdir, "on.wav"), 440, 1.0, 0.8);
        QuietDamperTake(Path.Combine(pdir, "off.wav"));
        File.WriteAllText(Path.Combine(pdir, "p.sfz"),
            "<region>\nsample=on.wav\nlokey=60\nhikey=60\npitch_keycenter=60\nlovel=1\nhivel=127\nlocc64=64\n" +
            "<region>\nsample=off.wav\nlokey=60\nhikey=60\npitch_keycenter=60\nlovel=1\nhivel=127\nhicc64=63\n");
        SampledVoice.SetLibrary(SampleLibrary.Load(_root));
        var dst = new float[26460];
        Synth.Add(Timbre.Piano, 60, 100, 0, 8820, 44100, 0, 26460, dst, 0, -1, 0, Sound.Sampled);
        Assert.That(Energy(dst, 9500, 20000), Is.GreaterThan(1e-6f),
            "a quiet but genuine damper thump must still sound past the release");
    }

    [Test]
    public void Piano_Short_Decayed_Take_Does_Not_Replay_Its_Attack()
    {
        // A high-note pedal-off take decays to silence in a fraction of a second with no damper
        // thump. There is no recorded damper fall to play, so the release must not replay the
        // take's attack (the old "loudest in the last 1.2 s" picked the attack on short takes).
        string pdir = Dir("piano162");
        Sine(Path.Combine(pdir, "on.wav"), 440, 1.0, 0.8);
        ShortDecay(Path.Combine(pdir, "off.wav"));
        File.WriteAllText(Path.Combine(pdir, "p.sfz"),
            "<region>\nsample=on.wav\nlokey=60\nhikey=60\npitch_keycenter=60\nlovel=1\nhivel=127\nlocc64=64\n" +
            "<region>\nsample=off.wav\nlokey=60\nhikey=60\npitch_keycenter=60\nlovel=1\nhivel=127\nhicc64=63\n");
        SampledVoice.SetLibrary(SampleLibrary.Load(_root));
        var dst = new float[44100];
        Synth.Add(Timbre.Piano, 60, 100, 0, 8820, 44100, 0, 44100, dst, 0, -1, 0, Sound.Sampled);
        // Past the 0.2 s note and its 15 ms fade there must be no second attack.
        float peak = 0;
        for (int i = 10000; i < 44100; i++) peak = Math.Max(peak, Math.Abs(dst[i]));
        Assert.That(peak, Is.LessThan(0.02f), "a take with no damper thump must not replay its attack at the release");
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

    // ---- steady section sustain (no tremolo) ----

    [Test]
    public void Strings_Sustain_Is_Steady_Not_A_Tremolo()
    {
        // The VSCO susvib recordings carry a deep ~5 Hz amplitude vibrato: one player's pulse,
        // not a section's. A real section's vibrato desynchronizes across desks, so the sampled
        // section must sound steady. A 4 s take at 70 % AM depth renders a 3 s note whose sustain
        // envelope must not pulse with the take.
        string cel = Dir("vsco2ce", "Strings", "Cello Section", "susvib");
        TremoloSustain(Path.Combine(cel, "susvib_A2_v1_1.wav"), 220, sustainSecs: 4.0, releaseSecs: 1.0);
        SampledVoice.SetLibrary(SampleLibrary.Load(_root));
        float[] note = Render(Timbre.Strings, 57, 100, 44100, 132300);
        double min = double.MaxValue, max = 0;
        for (int k = 5; k < 25; k++)   // 0.5 s .. 2.5 s: past the bow catch, before the release
        {
            double e = Energy(note, k * 4410, (k + 1) * 4410);
            min = Math.Min(min, e); max = Math.Max(max, e);
        }
        Assert.That(min / max, Is.GreaterThan(0.7),
            "the sampled section's sustain must be steady, not the take's 5 Hz tremolo");
    }

    [Test]
    public void Strings_Flattening_Keeps_The_Bow_Catch_And_Is_Chunk_Independent()
    {
        string cel = Dir("vsco2ce", "Strings", "Cello Section", "susvib");
        TremoloSustain(Path.Combine(cel, "susvib_A2_v1_1.wav"), 220, sustainSecs: 4.0, releaseSecs: 1.0);
        SampledVoice.SetLibrary(SampleLibrary.Load(_root));
        float[] a = Render(Timbre.Strings, 57, 100, 44100, 132300);
        // The bow catch still rises out of silence: the flattening must not boost the attack onset.
        Assert.That(Energy(a, 0, 441), Is.LessThan(Energy(a, 2205, 4410) * 0.1),
            "the note must still start with the recorded bow catch, not a flattened level");
        var chunked = new float[132300];
        for (int at = 0; at < 132300; at += 97)
        {
            int n = Math.Min(97, 132300 - at);
            Synth.Add(Timbre.Strings, 57, 100, 0, 132300, 44100, at, n, chunked, at, -1, 0, Sound.Sampled);
        }
        Assert.That(chunked, Is.EqualTo(a));
    }

    // ---- the release contour is the bow lift, not the vibrato ----

    [Test]
    public void Strings_Release_Contour_Is_Monotonic_Not_The_Take_Vibrato()
    {
        // The recorded release still carries the take's 5 Hz pulse. The contour that shapes the
        // house fade must be the bow lift alone — a lift only falls, so any upward bump in the
        // contour is vibrato and would flutter the fade.
        string cel = Dir("vsco2ce", "Strings", "Cello Section", "susvib");
        TremoloRelease(Path.Combine(cel, "susvib_A2_v1_1.wav"), 220, sustainSecs: 2.0, releaseSecs: 1.0);
        var lib = SampleLibrary.Load(_root);
        Assert.That(lib, Is.Not.Null);
        SampledVoice.SetLibrary(lib);
        lib!.EnsureDecoded(lib.Strings[0].Takes[0]);
        float[]? c = lib.Strings[0].Takes[0].ReleaseContour;
        Assert.That(c, Is.Not.Null, "a clear recorded release must be detected");
        for (int i = 1; i < c!.Length; i++)
            Assert.That(c[i], Is.LessThanOrEqualTo(c[i - 1] + 1e-6),
                $"the release contour must only fall (point {i}: {c[i - 1]:F3} -> {c[i]:F3})");
    }

    [Test]
    public void Strings_Release_Contour_Follows_The_Bow_Lift_Not_A_Trough()
    {
        // A running-min contour locks onto the first vibrato trough after the onset and plateaus
        // there, dipping the fade early. The contour must follow the bow lift's upper envelope
        // (the peaks), so a gradual lift stays substantial through its first quarter.
        string cel = Dir("vsco2ce", "Strings", "Cello Section", "susvib");
        VibratoLinearRelease(Path.Combine(cel, "susvib_A2_v1_1.wav"), 220, sustainSecs: 2.0, releaseSecs: 1.5);
        var lib = SampleLibrary.Load(_root);
        Assert.That(lib, Is.Not.Null);
        SampledVoice.SetLibrary(lib);
        lib!.EnsureDecoded(lib.Strings[0].Takes[0]);
        float[]? c = lib.Strings[0].Takes[0].ReleaseContour;
        Assert.That(c, Is.Not.Null);
        Assert.That(c![16], Is.GreaterThan(0.5f),
            "a gradual bow lift must not collapse to a vibrato trough in its first quarter");
    }

    // ---- the loop seam must not dip ----

    [Test]
    public void Strings_Loop_Seam_Keeps_The_Sustain_Level()
    {
        // The loop head and tail are different moments of the take — uncorrelated material.
        // Crossfading them must keep the sustain level (equal-power), not dip 3 dB (linear).
        string cel = Dir("vsco2ce", "Strings", "Cello Section", "susvib");
        VibratoSustain(Path.Combine(cel, "susvib_A2_v1_1.wav"), 220, sustainSecs: 2.5, releaseSecs: 0.5);
        SampledVoice.SetLibrary(SampleLibrary.Load(_root));
        // Geometry: attack 0.75 s, loop end ~2.5 s, xfade 0.3 s. The first-pass crossfade centre
        // is ~2.35 s; the wrapped head crossfade centre ~3.8 s. A 4.5 s note reaches both.
        float[] note = Render(Timbre.Strings, 57, 100, 44100, 198450);
        double sustain = Energy(note, 44100, 88200);
        double seam1 = Energy(note, 101430, 105840);   // 2.30..2.40 s
        double seam2 = Energy(note, 165375, 169785);   // 3.75..3.85 s
        Assert.That(seam1 / sustain, Is.GreaterThan(0.85), "the first-pass seam must not dip");
        Assert.That(seam2 / sustain, Is.GreaterThan(0.85), "the wrapped seam must not dip");
    }

    // ---- the loop points are chosen by waveform correlation ----

    [Test]
    public void Loop_Points_Are_Chosen_By_Waveform_Correlation()
    {
        // A steady periodic take: the head and tail windows can be aligned in phase, so the chosen
        // loop points must carry a high measured correlation (the fixed fallback points carry 0).
        string cel = Dir("vsco2ce", "Strings", "Cello Section", "susvib");
        SustainThenRelease(Path.Combine(cel, "susvib_A2_v1_1.wav"), 220, sustainSecs: 3.0, releaseSecs: 0.5);
        var lib = SampleLibrary.Load(_root);
        Assert.That(lib, Is.Not.Null);
        SampledVoice.SetLibrary(lib);
        SampleTake take = lib!.Strings[0].Takes[0];
        lib.EnsureDecoded(take);
        Assert.That(take.LoopCorrelation, Is.GreaterThan(0.9), "a periodic take must yield correlated loop points");
        Assert.That(take.LoopStart, Is.GreaterThanOrEqualTo((long)(take.Rate * 0.8)), "the loop stays past the attack");
        Assert.That(take.LoopEnd, Is.LessThanOrEqualTo(take.ReleaseOnset), "the loop stays before the release");
    }

    [Test]
    public void The_Correlated_Seam_Is_Level_Stable()
    {
        string cel = Dir("vsco2ce", "Strings", "Cello Section", "susvib");
        SustainThenRelease(Path.Combine(cel, "susvib_A2_v1_1.wav"), 220, sustainSecs: 3.0, releaseSecs: 0.5);
        SampledVoice.SetLibrary(SampleLibrary.Load(_root));
        float[] note = Render(Timbre.Strings, 57, 100, 44100, 220500);   // 5 s, well past the 3 s take
        double min = double.MaxValue, max = 0;
        for (int k = 2; k < 18; k++)   // 0.5 s .. 4.5 s: the looping sustain, away from catch and release
        {
            double e = Energy(note, k * 11025, (k + 1) * 11025);
            min = Math.Min(min, e); max = Math.Max(max, e);
        }
        Assert.That(min / max, Is.GreaterThan(0.9), "the correlated seam must not swing the sustain level");
    }

    [Test]
    public void A_Recorded_Bow_Change_Dip_Is_Excluded_From_The_Loop()
    {
        // A section take with a broad bow-change dip in the sustain. The dip is located before
        // flattening levels it and excluded from the loop, so it does not repeat once per pass.
        string cel = Dir("vsco2ce", "Strings", "Cello Section", "susvib");
        DipSustain(Path.Combine(cel, "susvib_A2_v1_1.wav"), 220);
        var lib = SampleLibrary.Load(_root);
        Assert.That(lib, Is.Not.Null);
        SampledVoice.SetLibrary(lib);
        SampleTake take = lib!.Strings[0].Takes[0];
        lib.EnsureDecoded(take);
        // The dip sits at 1.05..1.30 s; the loop must start after it (the only long dip-free span).
        Assert.That(take.LoopStart, Is.GreaterThanOrEqualTo((long)(1.30 * take.Rate)),
            "the loop must avoid the recorded bow-change dip");
        Assert.That(take.LoopCorrelation, Is.GreaterThan(0.8));
    }

    [Test]
    public void Loop_Search_Is_Deterministic_And_Chunk_Independent()
    {
        string cel = Dir("vsco2ce", "Strings", "Cello Section", "susvib");
        VibratoSustain(Path.Combine(cel, "susvib_A2_v1_1.wav"), 220, sustainSecs: 2.5, releaseSecs: 0.5);
        SampledVoice.SetLibrary(SampleLibrary.Load(_root));
        float[] a = Render(Timbre.Strings, 57, 100, 44100, 198450);
        float[] b = Render(Timbre.Strings, 57, 100, 44100, 198450);
        Assert.That(a, Is.EqualTo(b));
        var chunked = new float[198450];
        for (int at = 0; at < 198450; at += 97)
        {
            int n = Math.Min(97, 198450 - at);
            Synth.Add(Timbre.Strings, 57, 100, 0, 198450, 44100, at, n, chunked, at, -1, 0, Sound.Sampled);
        }
        Assert.That(chunked, Is.EqualTo(a));
    }

    [Test]
    public void A_Mid_Sustain_Bow_Change_Dip_Is_Excluded_From_The_Loop_Body()
    {
        // A long steady sustain with a broad dip in the MIDDLE (not near the loop start, so
        // correlation alone would not move past it). The loop body must avoid the dip.
        string cel = Dir("vsco2ce", "Strings", "Cello Section", "susvib");
        MidDipSustain(Path.Combine(cel, "susvib_A2_v1_1.wav"), 220);
        var lib = SampleLibrary.Load(_root);
        Assert.That(lib, Is.Not.Null);
        SampledVoice.SetLibrary(lib);
        SampleTake take = lib!.Strings[0].Takes[0];
        lib.EnsureDecoded(take);
        // The dip sits at 1.55..1.80 s; the only long dip-free span starts at 1.80 s.
        Assert.That(take.LoopStart, Is.GreaterThanOrEqualTo((long)(1.80 * take.Rate)),
            "the loop body must exclude a mid-sustain bow-change dip");
    }

    [Test]
    public void A_Brief_Trough_Does_Not_Shrink_The_Loop()
    {
        // A 30 ms trough is musical vibrato, not a bow change: it must not fragment the span.
        string cel = Dir("vsco2ce", "Strings", "Cello Section", "susvib");
        MidDipSustain(Path.Combine(cel, "susvib_A2_v1_1.wav"), 220, dipSecs: 0.03);
        var lib = SampleLibrary.Load(_root);
        SampledVoice.SetLibrary(lib);
        SampleTake take = lib!.Strings[0].Takes[0];
        lib.EnsureDecoded(take);
        Assert.That(take.LoopStart, Is.LessThan((long)(1.55 * take.Rate)),
            "a brief trough must not push the loop past the whole pre-dip sustain");
    }

    // A section take: bow catch, steady tone, a broad bow-change dip, steady tone, recorded release.
    private static void DipSustain(string path, double freq, int rate = 44100)
    {
        var samples = new List<double>();
        void Tone(double secs, double amp)
        {
            int start = samples.Count;
            for (int i = 0; i < (int)(secs * rate); i++)
                samples.Add(amp * Math.Sin(2.0 * Math.PI * freq * (start + i) / rate));
        }
        for (int i = 0; i < (int)(0.05 * rate); i++)
            samples.Add(0.6 * (i / (0.05 * rate)) * Math.Sin(2.0 * Math.PI * freq * i / rate));
        Tone(1.0, 0.6);
        Tone(0.25, 0.1);   // the bow-change dip
        Tone(1.5, 0.6);
        int sn = samples.Count;
        for (int i = 0; i < (int)(0.5 * rate); i++)
        {
            double p = (double)i / (0.5 * rate);
            samples.Add(0.6 * Math.Pow(1.0 - p, 3.0) * Math.Sin(2.0 * Math.PI * freq * (sn + i) / rate));
        }
        Wav(path, rate, samples);
    }

    // A long steady sustain with a dip in the middle: catch, 1.5 s tone, dip, 1.5 s tone, release.
    private static void MidDipSustain(string path, double freq, double dipSecs = 0.25, int rate = 44100)
    {
        var samples = new List<double>();
        void Tone(double secs, double amp)
        {
            int start = samples.Count;
            for (int i = 0; i < (int)(secs * rate); i++)
                samples.Add(amp * Math.Sin(2.0 * Math.PI * freq * (start + i) / rate));
        }
        for (int i = 0; i < (int)(0.05 * rate); i++)
            samples.Add(0.6 * (i / (0.05 * rate)) * Math.Sin(2.0 * Math.PI * freq * i / rate));
        Tone(1.5, 0.6);
        Tone(dipSecs, 0.1);
        Tone(1.5, 0.6);
        int sn = samples.Count;
        for (int i = 0; i < (int)(0.5 * rate); i++)
        {
            double p = (double)i / (0.5 * rate);
            samples.Add(0.6 * Math.Pow(1.0 - p, 3.0) * Math.Sin(2.0 * Math.PI * freq * (sn + i) / rate));
        }
        Wav(path, rate, samples);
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

    // A section take with a deep amplitude vibrato: a 50 ms bow catch, steady tone under a
    // 5 Hz ±70 % pulse, then a cubic recorded release.
    private static void TremoloSustain(string path, double freq, double sustainSecs, double releaseSecs, int rate = 44100)
    {
        var samples = new List<double>();
        int sn = (int)(sustainSecs * rate);
        for (int i = 0; i < sn; i++)
        {
            double t = (double)i / rate;
            double catchUp = Math.Min(1.0, t / 0.05);
            double am = 1.0 + 0.7 * Math.Sin(2.0 * Math.PI * 5.0 * t);
            samples.Add(0.6 * catchUp * am * Math.Sin(2.0 * Math.PI * freq * i / rate));
        }
        int rn = (int)(releaseSecs * rate);
        for (int i = 0; i < rn; i++)
        {
            double p = (double)i / rn;
            double env = Math.Pow(1.0 - p, 3.0);
            samples.Add(0.6 * env * Math.Sin(2.0 * Math.PI * freq * (sn + i) / rate));
        }
        Wav(path, rate, samples);
    }

    // A take whose 5 Hz pulse continues into a gradual (linear) recorded release.
    private static void VibratoLinearRelease(string path, double freq, double sustainSecs, double releaseSecs, int rate = 44100)
    {
        var samples = new List<double>();
        int sn = (int)(sustainSecs * rate);
        int rn = (int)(releaseSecs * rate);
        for (int i = 0; i < sn + rn; i++)
        {
            double t = (double)i / rate;
            double am = 1.0 + 0.7 * Math.Sin(2.0 * Math.PI * 5.0 * t);
            double env = i < sn ? 0.6 * Math.Min(1.0, t / 0.05) * am : 0.6 * am * (1.0 - (double)(i - sn) / rn);
            samples.Add(env * Math.Sin(2.0 * Math.PI * freq * i / rate));
        }
        Wav(path, rate, samples);
    }

    // A pedal-off take with a quiet damper thump only ~2.2x the settled ring floor (as the real
    // Piano in 162 thumps sit ~2-3.5x above the noise floor).
    private static void QuietDamperTake(string path, int rate = 44100)
    {
        var samples = new List<double>();
        for (int i = 0; i < (int)(0.6 * rate); i++) samples.Add(0.05 * Math.Sin(2.0 * Math.PI * 440 * i / rate));
        for (int i = 0; i < (int)(0.15 * rate); i++)
        {
            double env = 1.0 - (double)i / (0.15 * rate);
            samples.Add(0.11 * env * Math.Sin(2.0 * Math.PI * 120 * i / rate));
        }
        for (int i = 0; i < (int)(0.05 * rate); i++) samples.Add(0.0);
        Wav(path, rate, samples);
    }

    // A high-note pedal-off take: a brief attack, a fast decay to silence, no damper thump.
    private static void ShortDecay(string path, int rate = 44100)
    {
        var samples = new List<double>();
        for (int i = 0; i < rate; i++)
        {
            double t = (double)i / rate;
            double env = Math.Exp(-t * 12.0) * Math.Min(1.0, t / 0.005);
            samples.Add(0.5 * env * Math.Sin(2.0 * Math.PI * 440 * i / rate));
        }
        Wav(path, rate, samples);
    }

    // A take whose 5 Hz amplitude pulse continues into the recorded release.
    private static void TremoloRelease(string path, double freq, double sustainSecs, double releaseSecs, int rate = 44100)
    {
        var samples = new List<double>();
        int sn = (int)(sustainSecs * rate);
        for (int i = 0; i < sn; i++)
        {
            double t = (double)i / rate;
            double am = 1.0 + 0.7 * Math.Sin(2.0 * Math.PI * 5.0 * t);
            samples.Add(0.6 * Math.Min(1.0, t / 0.05) * am * Math.Sin(2.0 * Math.PI * freq * i / rate));
        }
        int rn = (int)(releaseSecs * rate);
        for (int i = 0; i < rn; i++)
        {
            double t = (double)(sn + i) / rate;
            double p = (double)i / rn;
            double env = Math.Pow(1.0 - p, 3.0) * (1.0 + 0.7 * Math.Sin(2.0 * Math.PI * 5.0 * t));
            samples.Add(0.6 * env * Math.Sin(2.0 * Math.PI * freq * (sn + i) / rate));
        }
        Wav(path, rate, samples);
    }

    // A steady-level take with pitch vibrato only: the loop head and tail decorrelate over the
    // crossfade, as a real take's do.
    private static void VibratoSustain(string path, double freq, double sustainSecs, double releaseSecs, int rate = 44100)
    {
        var samples = new List<double>();
        int sn = (int)(sustainSecs * rate);
        double phase = 0;
        for (int i = 0; i < sn + (int)(releaseSecs * rate); i++)
        {
            double t = (double)i / rate;
            double f = freq * (1.0 + 0.006 * Math.Sin(2.0 * Math.PI * 5.0 * t));
            phase += 2.0 * Math.PI * f / rate;
            double env = i < sn ? 0.6 * Math.Min(1.0, t / 0.05) : 0.6 * Math.Pow(1.0 - (double)(i - sn) / (releaseSecs * rate), 3.0);
            samples.Add(env * Math.Sin(phase));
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