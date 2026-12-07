// Copyright 2026 🪿 MAXIMUM GOOSE LABORATORY
// SPDX-License-Identifier: Apache-2.0

using Mondocanto;

namespace Mondocanto.Tests;

public class RichSoundTests
{
    [Test]
    public void Sound_Defaults_To_House()
    {
        Assert.That(new PerformancePlan(1, 0, 100, 8000).Sound, Is.EqualTo(Sound.House));
    }

    [Test]
    public void Conductor_Plan_RoundTrips_Sound()
    {
        var rotation = new Rotation();
        rotation.Add(OneNote(Timbre.Piano));
        var plan = new PerformancePlan(1, 0, 100, 8000) { Sound = Sound.Rich };
        var conductor = new Conductor(rotation, plan);
        Assert.That(conductor.Plan.Sound, Is.EqualTo(Sound.Rich));
    }

    [Test]
    public void Explicit_House_Matches_The_Default()
    {
        float[] implicitHouse = Note(Timbre.Piano, Sound.House);
        var dst = new float[4000];
        Synth.Add(Timbre.Piano, 60, 100, 0, 4000, 8000, 0, 4000, dst, 0);
        Assert.That(implicitHouse, Is.EqualTo(dst));
    }

    [TestCase(Timbre.Piano)]
    [TestCase(Timbre.Strings)]
    [TestCase(Timbre.Horn)]
    [TestCase(Timbre.Bell)]
    public void Rich_Differs_From_House(Timbre timbre)
    {
        float[] house = Note(timbre, Sound.House);
        float[] rich = Note(timbre, Sound.Rich);
        Assert.That(Differs(house, rich), Is.True, timbre + " rich should not be the house tone");
    }

    [TestCase(Timbre.Piano)]
    [TestCase(Timbre.Strings)]
    [TestCase(Timbre.Horn)]
    [TestCase(Timbre.Bell)]
    public void Rich_Is_Deterministic(Timbre timbre)
    {
        Assert.That(Note(timbre, Sound.Rich), Is.EqualTo(Note(timbre, Sound.Rich)));
    }

    [TestCase(Timbre.Piano)]
    [TestCase(Timbre.Strings)]
    [TestCase(Timbre.Horn)]
    [TestCase(Timbre.Bell)]
    public void Rich_Is_Chunk_Independent(Timbre timbre)
    {
        // The tone is a pure function of the note's age, so the chunk size a host mixes in
        // never changes a sample. Noise and unison must key off the note, not the buffer.
        Assert.That(Note(timbre, Sound.Rich, chunk: 100), Is.EqualTo(Note(timbre, Sound.Rich, chunk: 0)));
    }

    [TestCase(Timbre.Piano)]
    [TestCase(Timbre.Strings)]
    [TestCase(Timbre.Horn)]
    [TestCase(Timbre.Bell)]
    public void Rich_Stays_Finite_And_In_Range(Timbre timbre)
    {
        float peak = 0;
        foreach (float sample in Note(timbre, Sound.Rich))
        {
            float shaped = (float)Math.Tanh(sample);
            Assert.That(float.IsFinite(shaped), Is.True);
            Assert.That(shaped, Is.InRange(-1f, 1f));
            peak = Math.Max(peak, Math.Abs(shaped));
        }
        Assert.That(peak, Is.GreaterThan(0.01f));
    }

    [TestCase(Timbre.Strings)]
    [TestCase(Timbre.Horn)]
    public void Rich_Still_Breathes(Timbre timbre)
    {
        // The breath gesture survives the richer tone: a phrase-start note is shaped differently
        // from the same note without breath.
        var plain = new float[4000];
        var breathed = new float[4000];
        Synth.Add(timbre, 57, 100, 0, 4000, 8000, 0, 4000, plain, 0, -1, 0, Sound.Rich);
        Synth.Add(timbre, 57, 100, 0, 4000, 8000, 0, 4000, breathed, 0, -1, 1000, Sound.Rich);
        Assert.That(Differs(plain, breathed), Is.True);
    }

    [Test]
    public void Original_Add_Signatures_Are_Preserved()
    {
        // The pre-rich public signatures still exist, so a delegate of the old shape (or an
        // already-compiled caller) keeps binding instead of CS0123 / MissingMethodException.
        Action<Timbre, int, int, long, long, int, long, int, float[], int, long> decay = Synth.Add;
        Action<Timbre, int, int, long, long, int, long, int, float[], int, long, long> breath = Synth.Add;
        var dst = new float[100];
        decay(Timbre.Piano, 60, 100, 0, 100, 8000, 0, 100, dst, 0, -1);
        breath(Timbre.Piano, 60, 100, 0, 100, 8000, 0, 100, dst, 0, -1, 0);
        Assert.That(dst[50], Is.Not.EqualTo(0f));
    }

    [Test]
    public void Rich_Partials_Are_Bandlimited_So_None_Alias()
    {
        // A5 (880 Hz) horn at 8 kHz: the 9th partial (7920 Hz) is above the 4 kHz Nyquist and would
        // fold back to 80 Hz, a spurious low tone. A band-limited voice keeps partials under Nyquist.
        var dst = new float[8000];
        Synth.Add(Timbre.Horn, 81, 127, 0, 8000, 8000, 0, 8000, dst, 0, -1, 0, Sound.Rich);
        Assert.That(Magnitude(dst, 80.0, 8000, 2000, 6000), Is.LessThan(1e-3));
    }

    [Test]
    public void Rich_Bus_Rings_A_Hall_Tail_The_House_Bus_Does_Not()
    {
        // A short note ends at 2000 of 8000 frames; after it house is silent and the rich hall rings on.
        float[] house = Bus(Sound.House, 8000, 1000);
        float[] rich = Bus(Sound.Rich, 8000, 1000);
        Assert.That(Energy(house, 2100, 8000), Is.LessThan(1e-9f));
        Assert.That(Energy(rich, 2100, 8000), Is.GreaterThan(1e-7f));
        Assert.That(Energy(rich, 2100, 8000), Is.GreaterThan(Energy(house, 2100, 8000) + 1e-7f));
    }

    [Test]
    public void Rich_Bus_Is_Deterministic_And_Chunk_Independent()
    {
        Assert.That(Bus(Sound.Rich, 8000, 1000), Is.EqualTo(Bus(Sound.Rich, 8000, 1000)));
        Assert.That(Bus(Sound.Rich, 8000, 1000), Is.EqualTo(Bus(Sound.Rich, 8000, 256)));
    }

    [Test]
    public void Rich_Hold_At_Piece_End_Rings_The_Hall_Past_The_Score()
    {
        // A one-pass export holds at the score end and keeps mixing silence so the hall decays
        // instead of being cut off. The score is 8000 frames; the tail runs on to 10000.
        float[] house = BusHold(Sound.House);
        float[] rich = BusHold(Sound.Rich);
        Assert.That(Energy(house, 8000, 10000), Is.LessThan(1e-9f));
        Assert.That(Energy(rich, 8000, 10000), Is.GreaterThan(1e-8f));
        Assert.That(Energy(rich, 9000, 10000), Is.LessThan(Energy(rich, 8000, 9000)));
    }

    private static bool Differs(float[] a, float[] b)
    {
        for (int i = 0; i < a.Length; i++)
            if (Math.Abs(a[i] - b[i]) > 1e-6f) return true;
        return false;
    }

    private static float Energy(float[] buffer, int from, int to)
    {
        double sum = 0;
        for (int i = from; i < to; i++) sum += (double)buffer[i] * buffer[i];
        return (float)(sum / (to - from));
    }

    // Amplitude of one frequency over a whole-cycle window (a single DFT bin).
    private static double Magnitude(float[] buffer, double freq, int rate, int from, int to)
    {
        double re = 0, im = 0;
        for (int i = from; i < to; i++)
        {
            double phase = 2.0 * Math.PI * freq * i / rate;
            re += buffer[i] * Math.Cos(phase);
            im += buffer[i] * Math.Sin(phase);
        }
        return 2.0 * Math.Sqrt(re * re + im * im) / (to - from);
    }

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

    private static Score OneNote(Timbre timbre) => new Score
    {
        Id = "t",
        Divisions = 1,
        BeatsPerBar = 4,
        TempoBpm = 60,
        LengthTicks = 4,
        Voices = new[] { new Voice { Id = "p", Timbre = timbre } },
        Notes = new[] { new ScoreNote { Voice = 0, Pitch = 60, Start = 0, Duration = 1, Velocity = 100 } },
    };

    private static float[] Bus(Sound sound, int frames, int chunk)
    {
        // 4 ticks per quarter at 60 bpm: one tick is 0.25 s, so the note ends at 2000 of 8000 frames.
        var score = OneNote(Timbre.Piano);
        score.Divisions = 4;
        var rotation = new Rotation();
        rotation.Add(score);
        var conductor = new Conductor(rotation, new PerformancePlan(1, 0, 100, 8000) { Sound = sound });
        var mixed = new float[frames];
        var buffer = new float[chunk];
        for (int at = 0; at < frames; at += chunk)
        {
            int n = Math.Min(chunk, frames - at);
            if (n != chunk) buffer = new float[n];
            conductor.Mix(buffer, 1, 1f);
            Array.Copy(buffer, 0, mixed, at, n);
        }
        return mixed;
    }

    // A one-pass export: hold at the 8000-frame score end and mix 2000 more frames of silence.
    // The note fills the score, so the piece finishes on a sounding note and the hall rings past it.
    private static float[] BusHold(Sound sound)
    {
        var score = OneNote(Timbre.Piano);
        score.Divisions = 4;
        score.Notes = new[] { new ScoreNote { Voice = 0, Pitch = 60, Start = 0, Duration = 4, Velocity = 100 } };
        var rotation = new Rotation();
        rotation.Add(score);
        var conductor = new Conductor(rotation, new PerformancePlan(1, 0, 100, 8000) { Sound = sound });
        conductor.HoldAtPieceEnd = true;
        var mixed = new float[10000];
        var buffer = new float[1000];
        for (int at = 0; at < 10000; at += 1000)
        {
            conductor.Mix(buffer, 1, 1f);
            Array.Copy(buffer, 0, mixed, at, 1000);
        }
        return mixed;
    }
}
