// Copyright 2026 🪿 MAXIMUM GOOSE LABORATORY
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace Mondocanto.Cli;

/// <summary>
/// <c>mondocanto render</c> writes one performance of the house repertoire to a WAV file.
/// The default length is one pass of Lantern Prelude. A longer <c>--seconds</c> continues into
/// Lantern Cadence and then loops. <c>--piece stride</c> plays Lantern Stride instead.
/// <c>--score file.mid</c> reads an external score through the score reader and plays it instead
/// of the repertoire; the reader's diagnostics go to standard error and a score the performer
/// refuses is not rendered. Notices about what the page asks of a player go to standard error;
/// the file is still written. An existing file is left untouched. <c>--change BAR:LEVEL</c>
/// (repeatable) changes the intensity on that bar, counted from 1 as played across pieces, so a
/// bar-line join can be heard.
/// </summary>
internal static class Program
{
    private static int Main(string[] args)
    {
        try
        {
            return Run(args, Console.Out, Console.Error);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 2;
        }
    }

    internal static int Run(string[] args, TextWriter stdout, TextWriter stderr)
    {
        const string usage = "mondocanto render --out file.wav [--score file.mid] [--seed N] [--level N] [--expression N] [--seconds N] [--rate N] [--piece lantern|stride|strings] [--isolate rubato|roll|lead|voicing|tenuto|agogic|breath|hands|bowing|bowcarry|phrasing|all|none] [--sound house|rich|sampled] [--tempo PM] [--register N] [--articulation PM] [--brightness PM] [--change BAR:LEVEL ...] [--cue BAR:key=val,... ...]";
        if (args.Length == 0)
        {
            stderr.WriteLine(usage);
            return 2;
        }
        if (args[0] == "--help" || args[0] == "-h")
        {
            stdout.WriteLine(usage);
            return 0;
        }
        if (args[0] != "render")
            throw new ArgumentException(usage);

        string? outPath = null;
        int seed = 1;
        int level = 3;
        int expression = 40;
        int rate = HouseStyle.DefaultSampleRate;
        long seconds = 0;
        HouseGestures gestures = HouseGestures.All;
        Sound sound = Sound.House;
        string piece = "lantern";
        string? scorePath = null;
        int tempo = 1000;
        int register = 0;
        int articulation = 1000;
        int brightness = 1000;
        var cueSpecs = new List<(long Bar, string Spec)>();
        for (int i = 1; i < args.Length; i++)
        {
            string opt = args[i];
            int number;
            long span;
            if (opt == "--out")
            {
                if (i + 1 >= args.Length || args[i + 1].StartsWith("--", StringComparison.Ordinal))
                    throw new ArgumentException("missing output path for --out");
                outPath = args[++i];
            }
            else if (opt == "--seed") { if (!TakeInt(args, ref i, out number)) throw new ArgumentException("invalid integer value for '--seed'"); seed = number; }
            else if (opt == "--level") { if (!TakeInt(args, ref i, out number)) throw new ArgumentException("invalid integer value for '--level'"); level = number; }
            else if (opt == "--expression") { if (!TakeInt(args, ref i, out number)) throw new ArgumentException("invalid integer value for '--expression'"); expression = number; }
            else if (opt == "--rate") { if (!TakeInt(args, ref i, out number)) throw new ArgumentException("invalid integer value for '--rate'"); rate = number; }
            else if (opt == "--seconds") { if (!TakeLong(args, ref i, out span)) throw new ArgumentException("invalid integer value for '--seconds'"); seconds = span; }
            else if (opt == "--score")
            {
                if (i + 1 >= args.Length || args[i + 1].StartsWith("--", StringComparison.Ordinal))
                    throw new ArgumentException("missing score path for --score");
                scorePath = args[++i];
            }
            else if (opt == "--piece")
            {
                if (i + 1 >= args.Length || args[i + 1].StartsWith("--", StringComparison.Ordinal))
                    throw new ArgumentException("missing piece name for --piece");
                piece = args[++i].Trim().ToLowerInvariant();
                if (piece != "lantern" && piece != "stride" && piece != "strings")
                    throw new ArgumentException("unknown piece '" + piece + "'; choose lantern, stride or strings");
            }
            else if (opt == "--isolate")
            {
                if (i + 1 >= args.Length || args[i + 1].StartsWith("--", StringComparison.Ordinal))
                    throw new ArgumentException("missing gesture list for --isolate");
                gestures = ParseGestures(args[++i]);
            }
            else if (opt == "--sound")
            {
                if (i + 1 >= args.Length || args[i + 1].StartsWith("--", StringComparison.Ordinal))
                    throw new ArgumentException("missing sound name for --sound");
                string name = args[++i].Trim().ToLowerInvariant();
                if (name == "house") sound = Sound.House;
                else if (name == "rich") sound = Sound.Rich;
                else if (name == "sampled") sound = Sound.Sampled;
                else throw new ArgumentException("unknown sound '" + name + "'; choose house, rich or sampled");
            }
            else if (opt == "--tempo") { if (!TakeInt(args, ref i, out number)) throw new ArgumentException("invalid integer value for '--tempo'"); tempo = number; }
            else if (opt == "--register") { if (!TakeInt(args, ref i, out number)) throw new ArgumentException("invalid integer value for '--register'"); register = number; }
            else if (opt == "--articulation") { if (!TakeInt(args, ref i, out number)) throw new ArgumentException("invalid integer value for '--articulation'"); articulation = number; }
            else if (opt == "--brightness") { if (!TakeInt(args, ref i, out number)) throw new ArgumentException("invalid integer value for '--brightness'"); brightness = number; }
            else if (opt == "--change")
            {
                if (i + 1 >= args.Length || args[i + 1].StartsWith("--", StringComparison.Ordinal))
                    throw new ArgumentException("missing BAR:LEVEL for --change");
                (long bar, int cueLevel) = ParseChange(args[++i]);
                cueSpecs.Add((bar, "level=" + cueLevel.ToString(CultureInfo.InvariantCulture)));
            }
            else if (opt == "--cue")
            {
                if (i + 1 >= args.Length || args[i + 1].StartsWith("--", StringComparison.Ordinal))
                    throw new ArgumentException("missing BAR:key=val for --cue");
                cueSpecs.Add(ParseCue(args[++i]));
            }
            else throw new ArgumentException("unknown or incomplete music option '" + opt + "'");
        }
        if (outPath == null || string.IsNullOrWhiteSpace(outPath)) throw new ArgumentException("mondocanto render needs --out file.wav");
        if (rate <= 0) throw new ArgumentException("sample rate must be a positive number of samples per second");
        if (seconds < 0) throw new ArgumentException("seconds must be zero (one pass of the prelude) or positive");
        if (tempo <= 0) throw new ArgumentException("tempo must be a positive number of parts per thousand");
        if (articulation <= 0) throw new ArgumentException("articulation must be a positive number of parts per thousand");
        if (brightness < 0) throw new ArgumentException("brightness must be zero or positive parts per thousand");

        var plan = new PerformancePlan(seed, level, expression, rate);
        plan.Gestures = gestures;
        plan.Sound = sound;
        plan.TempoPerMille = tempo;
        plan.RegisterSemitones = register;
        plan.ArticulationPerMille = articulation;
        plan.BrightnessPerMille = brightness;
        var cues = FoldCues(plan, cueSpecs);
        if (sound == Sound.Sampled && !SampledVoice.Available)
        {
            stderr.WriteLine("samples: no sample library found — run scripts/fetch-samples.sh (or set MONDOCANTO_SAMPLES to a samples directory)");
            return 1;
        }
        var rotation = new Rotation();
        if (scorePath != null)
        {
            var readerIssues = new List<string>();
            Score loaded = ScoreReader.Read(scorePath, readerIssues);
            foreach (string issue in readerIssues) stderr.WriteLine(issue);
            if (loaded.Notes.Length == 0)
            {
                stderr.WriteLine("score: " + scorePath + " has no notes to play");
                return 1;
            }
            rotation.Add(loaded);
        }
        else if (piece == "stride")
        {
            rotation.Add(Repertoire.LanternStride());
        }
        else if (piece == "strings")
        {
            rotation.Add(Repertoire.LanternStrings());
        }
        else
        {
            rotation.Add(Repertoire.LanternPrelude());
            rotation.Add(Repertoire.LanternCadence());
        }
        Score first = rotation.ToArray()[0];
        foreach (Score score in rotation.ToArray())
        {
            var notices = new List<string>();
            Technique.Check(score, notices);
            PhraseInference.Check(score, plan, notices);
            foreach (string notice in notices) stderr.WriteLine("notice: " + score.Id + ": " + notice);
        }
        long frames = 0;
        if (seconds > 0)
        {
            if (seconds > long.MaxValue / rate) throw new ArgumentException("that many seconds does not fit in a sample count");
            frames = seconds * rate;
        }
        else if (cues.Count == 0)
        {
            var issues = new List<string>();
            Realization made = Performer.Realize(first, plan, issues);
            if (issues.Count > 0)
            {
                foreach (string issue in issues) stderr.WriteLine(issue);
                return 1;
            }
            frames = made.LengthSamples;
        }
        var conductor = cues.Count > 0 ? new Conductor(rotation, plan, cues) : new Conductor(rotation, plan);
        string[] conductorIssues = conductor.Issues();
        if (conductorIssues.Length > 0)
        {
            foreach (string issue in conductorIssues) stderr.WriteLine(issue);
            return 1;
        }
        if (cues.Count > 0)
        {
            // Refuse a file WAV cannot hold before rehearsing it.
            if (seconds > 0 && frames > WavFile.MaxFrames)
                throw new IOException("WAV cannot hold that many samples: its size field is 32-bit.");
            // A dry run of the same performance: cues move bars, so it finds where a one-pass render
            // really ends, which bars come and any issue a re-reading meets, before a file is written.
            var dry = new Conductor(rotation, plan, cues);
            dry.HoldAtPieceEnd = seconds == 0;
            // A one-pass rehearsal stops one frame past what WAV can hold, then refuses the file.
            long reached = Rehearse(dry, seconds == 0 ? WavFile.MaxFrames + 1 : frames);
            if (seconds == 0)
            {
                if (reached > WavFile.MaxFrames)
                    throw new IOException("WAV cannot hold that many samples: its size field is 32-bit.");
                frames = reached;
            }
            string[] seen = dry.IssuesSeen();
            if (seen.Length > 0)
            {
                foreach (string issue in seen) stderr.WriteLine(issue);
                return 1;
            }
            long begun = dry.BarsBegun;
            foreach ((long cueBar, string spec) in cueSpecs)
                if (cueBar > begun)
                {
                    // A level-only cue keeps the --change wording; a mixed cue reads as --cue.
                    string label = spec.StartsWith("level=", StringComparison.Ordinal) && spec.IndexOf(',') < 0
                        ? "--change " + cueBar + ":" + spec.Substring("level=".Length)
                        : "--cue " + cueBar + ":" + spec;
                    stderr.WriteLine("notice: " + label + ": the render ends before bar " + cueBar);
                }
        }
        // A one-pass rich or sampled export holds at the score end and mixes silence so the hall
        // decays into it instead of being cut off mid-tail. Continuous (--seconds) playback carries
        // the hall across pieces. The house sound is unaffected.
        if ((sound == Sound.Rich || sound == Sound.Sampled) && seconds == 0)
        {
            conductor.HoldAtPieceEnd = true;
            long tail = 2L * rate;
            if (frames > WavFile.MaxFrames - tail)
                throw new IOException("WAV cannot hold that many samples: its size field is 32-bit.");
            frames += tail;
        }
        WavFile.Write(outPath, rate, conductor, frames);
        stdout.WriteLine("wrote " + frames + " frames at " + rate + " Hz to " + outPath);
        return 0;
    }

    /// <summary>
    /// Plays up to <paramref name="frames"/> frames into a scratch buffer and returns how far the
    /// playhead went. A conductor holding at the piece end stops there.
    /// </summary>
    private static long Rehearse(Conductor conductor, long frames)
    {
        var buffer = new float[4096];
        long played = 0;
        while (played < frames)
        {
            long before = conductor.Position;
            conductor.Mix(frames - played >= buffer.Length ? buffer : new float[frames - played], 1, 1f);
            long moved = conductor.Position - before;
            if (moved <= 0) break;
            played += moved;
        }
        return conductor.Position;
    }

    private static (long Bar, int Level) ParseChange(string value)
    {
        int colon = value.IndexOf(':');
        if (colon <= 0
            || !long.TryParse(value.Substring(0, colon), NumberStyles.Integer, CultureInfo.InvariantCulture, out long bar)
            || !int.TryParse(value.Substring(colon + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out int level))
            throw new ArgumentException("--change takes BAR:LEVEL, for example 5:3; got '" + value + "'");
        if (bar < 1) throw new ArgumentException("--change bars count from 1; got '" + value + "'");
        return (bar, level);
    }

    private static (long Bar, string Spec) ParseCue(string value)
    {
        int colon = value.IndexOf(':');
        if (colon <= 0
            || !long.TryParse(value.Substring(0, colon), NumberStyles.Integer, CultureInfo.InvariantCulture, out long bar))
            throw new ArgumentException("--cue takes BAR:key=val[,key=val...], for example 5:tempo=1500; got '" + value + "'");
        if (bar < 1) throw new ArgumentException("--cue bars count from 1; got '" + value + "'");
        string spec = value.Substring(colon + 1);
        if (spec.Length == 0) throw new ArgumentException("--cue needs at least one key=val; got '" + value + "'");
        return (bar, spec);
    }

    /// <summary>
    /// Folds cue specs into full readings: each cue carries the plan's other inputs unchanged, so a
    /// level-only cue is the page's expression, tempo, register and articulation with a new intensity.
    /// </summary>
    private static List<(long Bar, Reading Reading)> FoldCues(PerformancePlan plan, List<(long Bar, string Spec)> specs)
    {
        var cues = new List<(long Bar, Reading Reading)>(specs.Count);
        if (specs.Count == 0) return cues;
        // Fold in bar order (stable, so cues on one bar keep their typed order): a cue carries the
        // inputs of the bars before it, not the bars typed before it.
        var order = new List<int>(specs.Count);
        for (int i = 0; i < specs.Count; i++) order.Add(i);
        order.Sort(delegate (int a, int b)
        {
            int cmp = specs[a].Bar.CompareTo(specs[b].Bar);
            return cmp != 0 ? cmp : a.CompareTo(b);
        });
        var running = new Reading
        {
            Level = plan.IntensityLevel,
            Expression = plan.Expression,
            TempoPerMille = plan.TempoPerMille,
            RegisterSemitones = plan.RegisterSemitones,
            ArticulationPerMille = plan.ArticulationPerMille,
        };
        foreach (int idx in order)
        {
            (long bar, string spec) = specs[idx];
            foreach (string part in spec.Split(','))
            {
                int eq = part.IndexOf('=');
                if (eq <= 0 || !int.TryParse(part.Substring(eq + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out int val))
                    throw new ArgumentException("--cue takes key=val with an integer value; got '" + part + "'");
                switch (part.Substring(0, eq).Trim().ToLowerInvariant())
                {
                    case "level": running.Level = val; break;
                    case "expression":
                        if (val < 0) throw new ArgumentException("--cue expression must be zero or positive; got '" + part + "'");
                        running.Expression = val; break;
                    case "tempo":
                        if (val <= 0) throw new ArgumentException("--cue tempo must be a positive number of parts per thousand; got '" + part + "'");
                        running.TempoPerMille = val; break;
                    case "register": running.RegisterSemitones = val; break;
                    case "articulation":
                        if (val <= 0) throw new ArgumentException("--cue articulation must be a positive number of parts per thousand; got '" + part + "'");
                        running.ArticulationPerMille = val; break;
                    default: throw new ArgumentException("unknown --cue key '" + part.Substring(0, eq) + "'; choose level, expression, tempo, register or articulation");
                }
            }
            cues.Add((bar, running));
        }
        return cues;
    }

    private static HouseGestures ParseGestures(string value)
    {
        HouseGestures result = HouseGestures.None;
        foreach (string part in value.Split(','))
        {
            switch (part.Trim().ToLowerInvariant())
            {
                case "none": break;
                case "all": result |= HouseGestures.All; break;
                case "rubato": result |= HouseGestures.Rubato; break;
                case "roll": result |= HouseGestures.Roll; break;
                case "lead": result |= HouseGestures.Lead; break;
                case "voicing": result |= HouseGestures.Voicing; break;
                case "tenuto": result |= HouseGestures.Tenuto; break;
                case "agogic": result |= HouseGestures.Agogic; break;
                case "breath": result |= HouseGestures.Breath; break;
                case "hands": result |= HouseGestures.Hands; break;
                case "bowing": result |= HouseGestures.Bowing; break;
                case "bowcarry": result |= HouseGestures.BowCarry; break;
                case "phrasing": result |= HouseGestures.Phrasing; break;
                default: throw new ArgumentException("unknown gesture '" + part + "' in --isolate");
            }
        }
        return result;
    }

    private static bool TakeInt(string[] args, ref int i, out int value)
    {
        value = 0;
        if (i + 1 >= args.Length) return false;
        if (!int.TryParse(args[i + 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out value)) return false;
        i++;
        return true;
    }

    private static bool TakeLong(string[] args, ref int i, out long value)
    {
        value = 0;
        if (i + 1 >= args.Length) return false;
        if (!long.TryParse(args[i + 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out value)) return false;
        i++;
        return true;
    }
}
