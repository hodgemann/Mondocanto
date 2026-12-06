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
/// Lantern Cadence and then loops. <c>--piece stride</c> plays Lantern Stride instead. Notices
/// about what the page asks of a player go to standard error; the file is still written. An
/// existing file is left untouched.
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

    private static int Run(string[] args, TextWriter stdout, TextWriter stderr)
    {
        const string usage = "mondocanto render --out file.wav [--seed N] [--level N] [--expression N] [--seconds N] [--rate N] [--piece lantern|stride] [--isolate rubato|roll|lead|voicing|tenuto|agogic|breath|hands|all|none]";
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
        string piece = "lantern";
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
            else if (opt == "--piece")
            {
                if (i + 1 >= args.Length || args[i + 1].StartsWith("--", StringComparison.Ordinal))
                    throw new ArgumentException("missing piece name for --piece");
                piece = args[++i].Trim().ToLowerInvariant();
                if (piece != "lantern" && piece != "stride")
                    throw new ArgumentException("unknown piece '" + piece + "'; choose lantern or stride");
            }
            else if (opt == "--isolate")
            {
                if (i + 1 >= args.Length || args[i + 1].StartsWith("--", StringComparison.Ordinal))
                    throw new ArgumentException("missing gesture list for --isolate");
                gestures = ParseGestures(args[++i]);
            }
            else throw new ArgumentException("unknown or incomplete music option '" + opt + "'");
        }
        if (outPath == null || string.IsNullOrWhiteSpace(outPath)) throw new ArgumentException("mondocanto render needs --out file.wav");
        if (rate <= 0) throw new ArgumentException("sample rate must be a positive number of samples per second");
        if (seconds < 0) throw new ArgumentException("seconds must be zero (one pass of the prelude) or positive");

        var plan = new PerformancePlan(seed, level, expression, rate);
        plan.Gestures = gestures;
        var rotation = new Rotation();
        if (piece == "stride")
        {
            rotation.Add(Repertoire.LanternStride());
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
            foreach (string notice in notices) stderr.WriteLine("notice: " + score.Id + ": " + notice);
        }
        long frames;
        if (seconds > 0)
        {
            if (seconds > long.MaxValue / rate) throw new ArgumentException("that many seconds does not fit in a sample count");
            frames = seconds * rate;
        }
        else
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
        var conductor = new Conductor(rotation, plan);
        string[] conductorIssues = conductor.Issues();
        if (conductorIssues.Length > 0)
        {
            foreach (string issue in conductorIssues) stderr.WriteLine(issue);
            return 1;
        }
        WavFile.Write(outPath, rate, conductor, frames);
        stdout.WriteLine("wrote " + frames + " frames at " + rate + " Hz to " + outPath);
        return 0;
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
