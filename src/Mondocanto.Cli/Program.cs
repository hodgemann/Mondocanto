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
/// Lantern Cadence and then loops. An existing file is left untouched.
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
        if (args.Length == 0 || args[0] == "--help" || args[0] == "-h")
        {
            stderr.WriteLine("mondocanto render --out file.wav [--seed N] [--level N] [--expression N] [--seconds N] [--rate N]");
            return args.Length == 0 ? 2 : 0;
        }
        if (args[0] != "render")
            throw new ArgumentException("mondocanto render --out file.wav [--seed N] [--level N] [--expression N] [--seconds N] [--rate N]");

        string outPath = null;
        int seed = 1;
        int level = 3;
        int expression = 40;
        int rate = HouseStyle.DefaultSampleRate;
        long seconds = 0;
        for (int i = 1; i < args.Length; i++)
        {
            string opt = args[i];
            int number;
            long span;
            if (opt == "--out" && i + 1 < args.Length) outPath = args[++i];
            else if (opt == "--seed" && TakeInt(args, ref i, out number)) seed = number;
            else if (opt == "--level" && TakeInt(args, ref i, out number)) level = number;
            else if (opt == "--expression" && TakeInt(args, ref i, out number)) expression = number;
            else if (opt == "--rate" && TakeInt(args, ref i, out number)) rate = number;
            else if (opt == "--seconds" && TakeLong(args, ref i, out span)) seconds = span;
            else throw new ArgumentException("unknown or incomplete music option '" + opt + "'");
        }
        if (string.IsNullOrWhiteSpace(outPath)) throw new ArgumentException("mondocanto render needs --out file.wav");
        if (rate <= 0) throw new ArgumentException("sample rate must be a positive number of samples per second");
        if (seconds < 0) throw new ArgumentException("seconds must be zero (one pass of the prelude) or positive");

        var plan = new PerformancePlan(seed, level, expression, rate);
        var issues = new List<string>();
        Score prelude = Repertoire.LanternPrelude();
        Realization made = Performer.Realize(prelude, plan, issues);
        if (issues.Count > 0)
        {
            foreach (string issue in issues) stderr.WriteLine(issue);
            return 1;
        }
        long frames = made.LengthSamples;
        if (seconds > 0)
        {
            if (seconds > long.MaxValue / rate) throw new ArgumentException("that many seconds does not fit in a sample count");
            frames = seconds * rate;
        }
        var rotation = new Rotation();
        rotation.Add(prelude);
        rotation.Add(Repertoire.LanternCadence());
        var conductor = new Conductor(rotation, plan);
        WavFile.Write(outPath, rate, conductor, frames);
        stdout.WriteLine("wrote " + frames + " frames at " + rate + " Hz to " + outPath);
        return 0;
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
