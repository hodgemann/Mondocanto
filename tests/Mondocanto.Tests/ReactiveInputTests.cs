// Copyright 2026 🪿 MAXIMUM GOOSE LABORATORY
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Generic;
using System.IO;
using Mondocanto;

namespace Mondocanto.Tests;

/// <summary>
/// The engine's generic real-time reactive inputs: a global tempo scale, a live expression,
/// a global dynamics scale (all landing on a bar line through the conductor's join) and a
/// smooth duck on the mix bus. With no input given the page is unchanged.
/// </summary>
public class ReactivePerformerTests
{
    private static Score TwoNotes() => new Score
    {
        Id = "react",
        Divisions = 4,
        BeatsPerBar = 4,
        TempoBpm = 60,
        LengthTicks = 16,
        Voices = new[] { new Voice { Id = "p", Timbre = Timbre.Piano } },
        Notes = new[]
        {
            new ScoreNote { Voice = 0, Pitch = 60, Start = 0, Duration = 4, Velocity = 80 },
            new ScoreNote { Voice = 0, Pitch = 64, Start = 4, Duration = 4, Velocity = 80 },
        },
    };

    private static Realization Play(Score score, PerformancePlan plan)
    {
        var issues = new List<string>();
        Realization made = Performer.Realize(score, plan, issues);
        Assert.That(issues, Is.Empty, string.Join("; ", issues));
        return made;
    }

    private static long StartOf(Realization made, int pitch)
    {
        foreach (RealizedNote n in made.Notes) if (n.Pitch == pitch) return n.StartSample;
        throw new AssertionException("no note at pitch " + pitch);
    }

    [Test]
    public void TempoScale_Halves_And_Doubles_The_Speed()
    {
        // 60 bpm, 4 ticks per quarter, rate 1000: one quarter is 1000 samples.
        var page = new PerformancePlan(1, 0, 0, 1000);
        Realization normal = Play(TwoNotes(), page);
        Assert.That(StartOf(normal, 64), Is.EqualTo(1000));

        var half = new PerformancePlan(1, 0, 0, 1000) { TempoPerMille = 500 };
        Assert.That(StartOf(Play(TwoNotes(), half), 64), Is.EqualTo(2000));

        var twice = new PerformancePlan(1, 0, 0, 1000) { TempoPerMille = 2000 };
        Assert.That(StartOf(Play(TwoNotes(), twice), 64), Is.EqualTo(500));
    }

    [Test]
    public void TempoScale_Of_1000_Is_The_Page()
    {
        var plain = new PerformancePlan(1, 0, 0, 1000);
        var explicitPage = new PerformancePlan(1, 0, 0, 1000) { TempoPerMille = 1000 };
        Realization a = Play(TwoNotes(), plain);
        Realization b = Play(TwoNotes(), explicitPage);
        Assert.That(StartOf(b, 64), Is.EqualTo(StartOf(a, 64)));
        Assert.That(b.LengthSamples, Is.EqualTo(a.LengthSamples));
    }

    [Test]
    public void TempoScale_Multiplies_The_Written_Tempo_Marks()
    {
        var score = TwoNotes();
        // A written ritard to half speed over the second quarter.
        score.TempoMarks = new[] { new TempoMark { Start = 4, End = 8, FromPerMille = 1000, ToPerMille = 500 } };
        var page = new PerformancePlan(1, 0, 0, 1000);
        Realization normal = Play(score, page);
        var twice = new PerformancePlan(1, 0, 0, 1000) { TempoPerMille = 2000 };
        Realization faster = Play(score, twice);
        // Every sample time is halved by the global double-speed scale, marks included.
        Assert.That(StartOf(faster, 64), Is.EqualTo(StartOf(normal, 64) / 2));
        Assert.That(faster.LengthSamples, Is.EqualTo(normal.LengthSamples / 2));
    }

    [Test]
    public void Register_Shifts_Every_Pitch()
    {
        var page = new PerformancePlan(1, 0, 0, 1000);
        Realization normal = Play(TwoNotes(), page);
        Assert.That(Pitches(normal), Is.EqualTo(new[] { 60, 64 }));

        var down = new PerformancePlan(1, 0, 0, 1000) { RegisterSemitones = -12 };
        Assert.That(Pitches(Play(TwoNotes(), down)), Is.EqualTo(new[] { 48, 52 }));

        var up = new PerformancePlan(1, 0, 0, 1000) { RegisterSemitones = 7 };
        Assert.That(Pitches(Play(TwoNotes(), up)), Is.EqualTo(new[] { 67, 71 }));
    }

    [Test]
    public void Register_Holds_A_Pitch_To_The_Midi_Range()
    {
        var score = TwoNotes();
        score.Notes[0].Pitch = 120;
        var up = new PerformancePlan(1, 0, 0, 1000) { RegisterSemitones = 24 };
        Realization made = Play(score, up);
        foreach (RealizedNote n in made.Notes) Assert.That(n.Pitch, Is.InRange(0, 127));
        // 64+24 = 88; 120+24 = 144 is held to the top of the MIDI range.
        Assert.That(Pitches(made), Is.EqualTo(new[] { 88, 127 }));
    }

    [Test]
    public void Register_Zero_Is_The_Page()
    {
        var plain = new PerformancePlan(1, 0, 0, 1000);
        var explicitPage = new PerformancePlan(1, 0, 0, 1000) { RegisterSemitones = 0 };
        Assert.That(Pitches(Play(TwoNotes(), explicitPage)), Is.EqualTo(Pitches(Play(TwoNotes(), plain))));
    }

    [Test]
    public void Articulation_Shortens_And_Lengthens_The_Sounding_Note()
    {
        var page = new PerformancePlan(1, 0, 0, 1000);
        Realization normal = Play(TwoNotes(), page);
        long normalLen = EndOf(normal, 60) - StartOf(normal, 60);

        var detached = new PerformancePlan(1, 0, 0, 1000) { ArticulationPerMille = 500 };
        Realization shorter = Play(TwoNotes(), detached);
        Assert.That(EndOf(shorter, 60) - StartOf(shorter, 60), Is.EqualTo(normalLen / 2));

        var flowing = new PerformancePlan(1, 0, 0, 1000) { ArticulationPerMille = 1500 };
        Realization longer = Play(TwoNotes(), flowing);
        Assert.That(EndOf(longer, 60) - StartOf(longer, 60), Is.EqualTo(normalLen * 3 / 2));
    }

    [Test]
    public void Articulation_1000_Is_The_Page()
    {
        var plain = new PerformancePlan(1, 0, 0, 1000);
        var explicitPage = new PerformancePlan(1, 0, 0, 1000) { ArticulationPerMille = 1000 };
        Realization a = Play(TwoNotes(), plain);
        Realization b = Play(TwoNotes(), explicitPage);
        Assert.That(EndOf(b, 60), Is.EqualTo(EndOf(a, 60)));
        Assert.That(b.LengthSamples, Is.EqualTo(a.LengthSamples));
    }

    [Test]
    public void NonPositive_Tempo_Scale_Is_Reported()
    {
        var issues = new List<string>();
        Performer.Realize(TwoNotes(), new PerformancePlan(1, 0, 0, 1000) { TempoPerMille = 0 }, issues);
        Assert.That(issues, Is.Not.Empty);
    }

    [Test]
    public void NonPositive_Articulation_Scale_Is_Reported()
    {
        var issues = new List<string>();
        Performer.Realize(TwoNotes(), new PerformancePlan(1, 0, 0, 1000) { ArticulationPerMille = 0 }, issues);
        Assert.That(issues, Is.Not.Empty);
    }

    private static int[] Pitches(Realization made)
    {
        var list = new List<int>();
        foreach (RealizedNote n in made.Notes) list.Add(n.Pitch);
        list.Sort();
        return list.ToArray();
    }

    private static long EndOf(Realization made, int pitch)
    {
        foreach (RealizedNote n in made.Notes) if (n.Pitch == pitch) return n.EndSample;
        throw new AssertionException("no note at pitch " + pitch);
    }
}

/// <summary>
/// The conductor's real-time seam: a host change lands on the next bar line through the join,
/// keeps a sounding note's attack, and the same trajectory mixes the same however it is chunked.
/// </summary>
public class ReactiveConductorTests
{
    // 60 bpm, 1 tick per quarter, rate 1000: a bar (4 ticks) is 4000 samples.
    // note 60 rings 0..8000 across both bars; note 64 sounds in bar 2 (4000..8000).
    private static Score TwoBars() => new Score
    {
        Id = "rb",
        Divisions = 1,
        BeatsPerBar = 4,
        TempoBpm = 60,
        LengthTicks = 8,
        Voices = new[] { new Voice { Id = "p", Timbre = Timbre.Piano } },
        Notes = new[]
        {
            new ScoreNote { Voice = 0, Pitch = 60, Start = 0, Duration = 8, Velocity = 80 },
            new ScoreNote { Voice = 0, Pitch = 64, Start = 4, Duration = 4, Velocity = 80 },
        },
    };

    private static Conductor Start(Score score, PerformancePlan plan)
    {
        var rotation = new Rotation();
        rotation.Add(score);
        return new Conductor(rotation, plan);
    }

    private static ScheduledNote Note(Conductor conductor, int pitch)
    {
        foreach (ScheduledNote n in conductor.Scheduled()) if (n.Pitch == pitch) return n;
        throw new AssertionException("no scheduled note at pitch " + pitch);
    }

    private static bool Has(Conductor conductor, int pitch)
    {
        foreach (ScheduledNote n in conductor.Scheduled()) if (n.Pitch == pitch) return true;
        return false;
    }

    [Test]
    public void SetTempo_Lands_On_The_Next_Bar_And_Keeps_The_Held_Attack()
    {
        Conductor c = Start(TwoBars(), new PerformancePlan(1, 0, 0, 1000));
        c.Mix(new float[1000], 1, 1f);
        c.SetTempo(2000);
        c.Mix(new float[4000], 1, 1f);
        Assert.That(c.Position, Is.EqualTo(5000));
        Assert.That(Note(c, 60).StartSample, Is.EqualTo(0)); // the ringing note keeps its attack
        Assert.That(Note(c, 64).StartSample, Is.EqualTo(4000)); // bar 2 still begins on its line
        Assert.That(Note(c, 64).EndSample, Is.LessThan(8000)); // and plays faster
        Assert.That(Note(c, 60).EndSample, Is.LessThan(8000)); // the held end follows the new reading
    }

    [Test]
    public void SetTempo_Eases_Across_The_Landing_Bar_Rather_Than_Jumping()
    {
        Conductor c = Start(TwoBars(), new PerformancePlan(1, 0, 0, 1000));
        c.Mix(new float[1000], 1, 1f);
        c.SetTempo(2000);
        c.Mix(new float[4000], 1, 1f);
        long bar2 = Note(c, 64).EndSample - Note(c, 64).StartSample;
        // A subito double would make bar 2 exactly 2000 samples; the page is 4000. The ramp starts
        // at the old speed and accelerates, so the bar lands between the two, nearer the fast end.
        Assert.That(bar2, Is.GreaterThan(2000));
        Assert.That(bar2, Is.LessThan(4000));
    }

    [Test]
    public void SetTempo_Coalesces_Frequent_Calls_To_The_Last()
    {
        Conductor c = Start(TwoBars(), new PerformancePlan(1, 0, 0, 1000));
        c.Mix(new float[1000], 1, 1f);
        c.SetTempo(1500);
        c.SetTempo(2000);
        c.Mix(new float[4000], 1, 1f);
        Conductor direct = Start(TwoBars(), new PerformancePlan(1, 0, 0, 1000));
        direct.Mix(new float[1000], 1, 1f);
        direct.SetTempo(2000);
        direct.Mix(new float[4000], 1, 1f);
        Assert.That(Note(c, 64).EndSample, Is.EqualTo(Note(direct, 64).EndSample));
    }

    [Test]
    public void Two_Tempo_Changes_On_One_Bar_Act_As_One_Ramp_From_The_Playing_Tempo()
    {
        Conductor c = Start(TwoBars(), new PerformancePlan(1, 0, 0, 1000));
        c.Mix(new float[4000], 1, 1f); // cursor on the bar-2 line
        c.SetTempo(1500);
        c.SetTempo(2000);
        c.Mix(new float[4000], 1, 1f);

        Conductor direct = Start(TwoBars(), new PerformancePlan(1, 0, 0, 1000));
        direct.Mix(new float[4000], 1, 1f);
        direct.SetTempo(2000);
        direct.Mix(new float[4000], 1, 1f);

        // The two changes act as one change to the last tempo, ramping from the tempo that was
        // playing (1000), not from the first change's 1500.
        Assert.That(Note(c, 64).EndSample, Is.EqualTo(Note(direct, 64).EndSample));
    }

    [Test]
    public void SetExpression_Rolls_A_Chord_Only_After_The_Bar()
    {
        var score = new Score
        {
            Id = "chord",
            Divisions = 1,
            BeatsPerBar = 4,
            TempoBpm = 60,
            LengthTicks = 8,
            Voices = new[] { new Voice { Id = "p", Timbre = Timbre.Piano } },
            Notes = new[]
            {
                new ScoreNote { Voice = 0, Pitch = 60, Start = 4, Duration = 4, Velocity = 80 },
                new ScoreNote { Voice = 0, Pitch = 67, Start = 4, Duration = 4, Velocity = 80 },
            },
        };
        Conductor c = Start(score, new PerformancePlan(1, 0, 0, 1000));
        c.Mix(new float[1000], 1, 1f);
        Assert.That(Note(c, 67).StartSample, Is.EqualTo(Note(c, 60).StartSample)); // page: block chord
        c.SetExpression(100);
        c.Mix(new float[4000], 1, 1f);
        Assert.That(Note(c, 67).StartSample, Is.GreaterThan(Note(c, 60).StartSample)); // rolled
    }

    [Test]
    public void SetRegister_Transposes_New_Notes_And_Keeps_A_Ringing_Pitch()
    {
        Conductor c = Start(TwoBars(), new PerformancePlan(1, 0, 0, 1000));
        c.Mix(new float[1000], 1, 1f);
        c.SetRegister(-12);
        c.Mix(new float[4000], 1, 1f);
        Assert.That(Note(c, 60).StartSample, Is.EqualTo(0)); // held note keeps its pitch and attack
        Assert.That(Has(c, 52), Is.True); // bar 2's 64 sounds an octave lower
        Assert.That(Note(c, 52).StartSample, Is.EqualTo(4000));
    }

    [Test]
    public void SetArticulation_Shortens_The_Notes_After_The_Bar()
    {
        Conductor c = Start(TwoBars(), new PerformancePlan(1, 0, 0, 1000));
        c.Mix(new float[1000], 1, 1f);
        c.SetArticulation(500);
        c.Mix(new float[4000], 1, 1f);
        long bar2 = Note(c, 64).EndSample - Note(c, 64).StartSample;
        Assert.That(bar2, Is.LessThan(4000)); // detached: shorter than the page's whole bar
    }

    [Test]
    public void A_Pending_Tempo_Carries_Across_A_Skip()
    {
        var rotation = new Rotation();
        rotation.Add(TwoBars());
        var next = TwoBars();
        next.Id = "next";
        rotation.Add(next);
        var c = new Conductor(rotation, new PerformancePlan(1, 0, 0, 1000));
        c.Mix(new float[1000], 1, 1f);
        c.SetTempo(2000);
        c.Skip();
        Assert.That(c.CurrentId, Is.EqualTo("next"));
        // The next piece reads at the carried tempo: its bar 2 is faster than the page.
        c.Mix(new float[7000], 1, 1f);
        Assert.That(Note(c, 64).EndSample - Note(c, 64).StartSample, Is.LessThan(4000));
    }

    [Test]
    public void SetBrightness_Changes_The_Tone_Bus()
    {
        float[] page = RenderSteps(TwoBars(), new PerformancePlan(1, 0, 0, 1000), 4000, 1000, Array.Empty<(int, Action<Conductor>)>());
        float[] bright = RenderSteps(TwoBars(), new PerformancePlan(1, 0, 0, 1000), 4000, 1000,
            new (int, Action<Conductor>)[] { (0, c => c.SetBrightness(2000)) });
        Assert.That(bright, Is.Not.EqualTo(page));
    }

    [Test]
    public void No_Reactive_Input_Is_The_Page()
    {
        var plain = new PerformancePlan(1, 0, 40, 1000);
        var explicitPage = new PerformancePlan(1, 0, 40, 1000)
        {
            TempoPerMille = 1000, RegisterSemitones = 0, ArticulationPerMille = 1000, BrightnessPerMille = 1000,
        };
        float[] a = RenderSteps(TwoBars(), plain, 8000, 256, Array.Empty<(int, Action<Conductor>)>());
        float[] b = RenderSteps(TwoBars(), explicitPage, 8000, 256, Array.Empty<(int, Action<Conductor>)>());
        Assert.That(b, Is.EqualTo(a));
    }

    [Test]
    public void A_Tempo_Trajectory_Mixes_The_Same_In_Chunks()
    {
        var steps = new (int, Action<Conductor>)[] { (1000, c => c.SetTempo(2000)) };
        float[] whole = RenderSteps(TwoBars(), new PerformancePlan(1, 0, 0, 1000), 8000, 8000, steps);
        float[] chunked = RenderSteps(TwoBars(), new PerformancePlan(1, 0, 0, 1000), 8000, 100, steps);
        Assert.That(chunked, Is.EqualTo(whole));
    }

    [Test]
    public void A_Brightness_Trajectory_Mixes_The_Same_In_Chunks()
    {
        var steps = new (int, Action<Conductor>)[] { (0, c => c.SetBrightness(1800)) };
        float[] whole = RenderSteps(TwoBars(), new PerformancePlan(1, 0, 0, 1000), 4000, 4000, steps);
        float[] chunked = RenderSteps(TwoBars(), new PerformancePlan(1, 0, 0, 1000), 4000, 64, steps);
        Assert.That(chunked, Is.EqualTo(whole));
    }

    [Test]
    public void The_Same_Trajectory_Produces_The_Same_Samples()
    {
        var steps = new (int, Action<Conductor>)[]
        {
            (1000, c => c.SetTempo(1500)),
            (1000, c => c.SetRegister(-3)),
            (0, c => c.SetBrightness(1300)),
        };
        float[] a = RenderSteps(TwoBars(), new PerformancePlan(1, 0, 0, 1000), 8000, 512, steps);
        float[] b = RenderSteps(TwoBars(), new PerformancePlan(1, 0, 0, 1000), 8000, 512, steps);
        Assert.That(b, Is.EqualTo(a));
    }

    /// <summary>
    /// Renders frames applying each host step at its exact cursor frame, then mixing the gaps in
    /// buffers of chunk. The trajectory (calls at fixed cursor positions) is the same for every
    /// chunk size, so any difference is the engine's, not the harness's.
    /// </summary>
    private static float[] RenderSteps(Score score, PerformancePlan plan, int frames, int chunk, (int AtFrame, Action<Conductor> Apply)[] steps)
    {
        Conductor conductor = Start(score, plan);
        var mixed = new float[frames];
        var ordered = new List<(int AtFrame, Action<Conductor> Apply)>(steps);
        ordered.Sort((a, b) => a.AtFrame.CompareTo(b.AtFrame));
        int at = 0;
        void MixTo(int target)
        {
            while (at < target)
            {
                int n = Math.Min(chunk, target - at);
                var buffer = new float[n];
                conductor.Mix(buffer, 1, 1f);
                Array.Copy(buffer, 0, mixed, at, n);
                at += n;
            }
        }
        foreach (var step in ordered)
        {
            MixTo(step.AtFrame);
            step.Apply(conductor);
        }
        MixTo(frames);
        return mixed;
    }
}

/// <summary>The reactive inputs shape the sampled voice too: transposition resamples, the tilt
/// colors the recorded tone, and a tempo trajectory stays chunk-independent.</summary>
public class ReactiveSampledTests
{
    private static float[] Render(PerformancePlan plan, int frames, int chunk, (int AtFrame, Action<Conductor> Apply)[] steps)
    {
        var score = new Score
        {
            Id = "rs",
            Divisions = 4,
            BeatsPerBar = 4,
            TempoBpm = 60,
            LengthTicks = 16,
            Voices = new[] { new Voice { Id = "p", Timbre = Timbre.Piano } },
            Notes = new[]
            {
                new ScoreNote { Voice = 0, Pitch = 60, Start = 0, Duration = 8, Velocity = 90 },
                new ScoreNote { Voice = 0, Pitch = 67, Start = 8, Duration = 8, Velocity = 90 },
            },
        };
        var rotation = new Rotation();
        rotation.Add(score);
        plan.Sound = Sound.Sampled;
        var conductor = new Conductor(rotation, plan);
        conductor.HoldAtPieceEnd = true;
        var mixed = new float[frames];
        var ordered = new List<(int AtFrame, Action<Conductor> Apply)>(steps);
        ordered.Sort((a, b) => a.AtFrame.CompareTo(b.AtFrame));
        int at = 0;
        void MixTo(int target)
        {
            while (at < target)
            {
                int n = Math.Min(chunk, target - at);
                var buffer = new float[n];
                conductor.Mix(buffer, 1, 1f);
                Array.Copy(buffer, 0, mixed, at, n);
                at += n;
            }
        }
        foreach (var step in ordered) { MixTo(step.AtFrame); step.Apply(conductor); }
        MixTo(frames);
        return mixed;
    }

    [Test]
    public void Register_Brightness_And_Tempo_Shape_The_Sampled_Voice()
    {
        if (!SampledVoice.Available) { Assert.Ignore("no sample library"); return; }
        float[] page = Render(new PerformancePlan(1, 0, 100, 8000), 8000, 1000, Array.Empty<(int, Action<Conductor>)>());
        float[] dark = Render(new PerformancePlan(1, 0, 100, 8000) { RegisterSemitones = -12 }, 8000, 1000, Array.Empty<(int, Action<Conductor>)>());
        float[] bright = Render(new PerformancePlan(1, 0, 100, 8000) { BrightnessPerMille = 1600 }, 8000, 1000, Array.Empty<(int, Action<Conductor>)>());
        Assert.That(dark, Is.Not.EqualTo(page), "transposition resamples the recorded take");
        Assert.That(bright, Is.Not.EqualTo(page), "the tilt colors the recorded tone");
    }

    [Test]
    public void A_Sampled_Tempo_Trajectory_Mixes_The_Same_In_Chunks()
    {
        if (!SampledVoice.Available) { Assert.Ignore("no sample library"); return; }
        var steps = new (int, Action<Conductor>)[] { (2000, c => c.SetTempo(1800)) };
        float[] whole = Render(new PerformancePlan(1, 0, 100, 8000), 8000, 8000, steps);
        float[] chunked = Render(new PerformancePlan(1, 0, 100, 8000), 8000, 128, steps);
        Assert.That(chunked, Is.EqualTo(whole));
    }

    [Test]
    public void Brightness_Eases_Over_Output_Frames_While_The_Playhead_Holds()
    {
        if (!SampledVoice.Available) { Assert.Ignore("no sample library"); return; }
        // A short note ends well before frame 2000; the playhead holds at the piece end while the
        // hall tail rings. A brightness change made there must ease over the frames written, the
        // same however the host chunks its mix.
        float[] RenderHeld(int chunk)
        {
            var score = new Score
            {
                Id = "hold",
                Divisions = 1,
                BeatsPerBar = 4,
                TempoBpm = 480,
                LengthTicks = 1,
                Voices = new[] { new Voice { Id = "p", Timbre = Timbre.Piano } },
                Notes = new[] { new ScoreNote { Voice = 0, Pitch = 60, Start = 0, Duration = 1, Velocity = 90 } },
            };
            var rotation = new Rotation();
            rotation.Add(score);
            var conductor = new Conductor(rotation, new PerformancePlan(1, 0, 100, 8000) { Sound = Sound.Sampled });
            conductor.HoldAtPieceEnd = true;
            var mixed = new float[6000];
            int at = 0;
            void MixTo(int target)
            {
                while (at < target)
                {
                    int n = Math.Min(chunk, target - at);
                    var buffer = new float[n];
                    conductor.Mix(buffer, 1, 1f);
                    Array.Copy(buffer, 0, mixed, at, n);
                    at += n;
                }
            }
            MixTo(2000);
            conductor.SetBrightness(1600);
            MixTo(6000);
            return mixed;
        }
        Assert.That(RenderHeld(64), Is.EqualTo(RenderHeld(1000)));
    }
}

/// <summary>The command line exposes the reactive inputs as static scales and bar-line cues.</summary>
public class ReactiveCliTests
{
    private static int Run(string dir, string name, out string stderr, params string[] extra)
    {
        var stdout = new StringWriter();
        var err = new StringWriter();
        var args = new List<string> { "render", "--out", Path.Combine(dir, name), "--rate", "8000" };
        args.AddRange(extra);
        int code = Mondocanto.Cli.Program.Run(args.ToArray(), stdout, err);
        stderr = err.ToString();
        return code;
    }

    [Test]
    public void Static_Tempo_Scale_Changes_The_Render_Length()
    {
        string dir = Path.Combine(Path.GetTempPath(), "mondocanto-react-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            Assert.That(Run(dir, "page.wav", out _), Is.EqualTo(0));
            Assert.That(Run(dir, "fast.wav", out _, "--tempo", "2000"), Is.EqualTo(0));
            Assert.That(new FileInfo(Path.Combine(dir, "fast.wav")).Length, Is.LessThan(new FileInfo(Path.Combine(dir, "page.wav")).Length));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Test]
    public void Cue_Trajectory_And_Static_Mood_Options_Render()
    {
        string dir = Path.Combine(Path.GetTempPath(), "mondocanto-react-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            Assert.That(Run(dir, "cue.wav", out _, "--cue", "5:tempo=1500,register=-3"), Is.EqualTo(0));
            Assert.That(Run(dir, "mood.wav", out _, "--register", "-12", "--articulation", "700", "--brightness", "1400"), Is.EqualTo(0));
            Assert.That(Run(dir, "expr.wav", out _, "--cue", "3:expression=100"), Is.EqualTo(0));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Test]
    public void Invalid_Reactive_Values_Are_Refused()
    {
        string dir = Path.Combine(Path.GetTempPath(), "mondocanto-react-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            Assert.Throws<ArgumentException>(() => Run(dir, "a.wav", out _, "--tempo", "0"));
            Assert.Throws<ArgumentException>(() => Run(dir, "b.wav", out _, "--articulation", "0"));
            Assert.Throws<ArgumentException>(() => Run(dir, "c.wav", out _, "--brightness", "-1"));
            Assert.Throws<ArgumentException>(() => Run(dir, "d.wav", out _, "--cue", "5:loudness=1"));
            Assert.Throws<ArgumentException>(() => Run(dir, "e.wav", out _, "--cue", "0:tempo=1500"));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Test]
    public void Cue_Values_Are_Validated_Like_The_Static_Options()
    {
        string dir = Path.Combine(Path.GetTempPath(), "mondocanto-react-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            Assert.Throws<ArgumentException>(() => Run(dir, "a.wav", out _, "--cue", "5:tempo=0"));
            Assert.Throws<ArgumentException>(() => Run(dir, "b.wav", out _, "--cue", "5:articulation=0"));
            Assert.Throws<ArgumentException>(() => Run(dir, "c.wav", out _, "--cue", "5:expression=-1"));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Test]
    public void Cues_Play_In_Bar_Order_Not_Typed_Order()
    {
        string dir = Path.Combine(Path.GetTempPath(), "mondocanto-react-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            Assert.That(Run(dir, "typed.wav", out _, "--seconds", "30", "--cue", "9:tempo=1500", "--change", "5:3"), Is.EqualTo(0));
            Assert.That(Run(dir, "ordered.wav", out _, "--seconds", "30", "--change", "5:3", "--cue", "9:tempo=1500"), Is.EqualTo(0));
            Assert.That(File.ReadAllBytes(Path.Combine(dir, "typed.wav")), Is.EqualTo(File.ReadAllBytes(Path.Combine(dir, "ordered.wav"))));
        }
        finally { Directory.Delete(dir, true); }
    }
}
