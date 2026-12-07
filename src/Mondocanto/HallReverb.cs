// Copyright 2026 🪿 MAXIMUM GOOSE LABORATORY
// SPDX-License-Identifier: Apache-2.0

using System;

namespace Mondocanto
{
    /// <summary>
    /// A small deterministic hall reverb for the rich sound bus: four feedback comb filters into
    /// two all-pass sections, mixed wet over the dry signal. It processes one sample at a time and
    /// keeps its delay lines between calls, so the tail rings on across the host's chunk boundaries
    /// and a given performance always renders the same samples. The house sound never uses it.
    /// </summary>
    internal sealed class HallReverb
    {
        private readonly double[] _comb1, _comb2, _comb3, _comb4;
        private int _c1, _c2, _c3, _c4;
        private readonly double[] _ap1, _ap2;
        private int _a1, _a2;
        private const double CombFeedback = 0.84;
        private const double AllPassGain = 0.5;
        private const double Wet = 0.30;

        public HallReverb(int sampleRate)
        {
            _comb1 = new double[Delay(sampleRate, 29.7)];
            _comb2 = new double[Delay(sampleRate, 37.1)];
            _comb3 = new double[Delay(sampleRate, 41.1)];
            _comb4 = new double[Delay(sampleRate, 43.7)];
            _ap1 = new double[Delay(sampleRate, 5.0)];
            _ap2 = new double[Delay(sampleRate, 1.7)];
        }

        private static int Delay(int sampleRate, double ms)
        {
            int n = (int)Math.Round(ms * sampleRate / 1000.0);
            return n < 1 ? 1 : n;
        }

        /// <summary>One bus sample: the dry signal plus a decaying hall tail.</summary>
        public double Process(double input)
        {
            double c = Comb(_comb1, ref _c1, input) + Comb(_comb2, ref _c2, input)
                     + Comb(_comb3, ref _c3, input) + Comb(_comb4, ref _c4, input);
            double ap = AllPass(_ap2, ref _a2, AllPass(_ap1, ref _a1, c * 0.25));
            return input + Wet * ap;
        }

        private static double Comb(double[] buf, ref int pos, double input)
        {
            double delayed = buf[pos];
            buf[pos] = input + CombFeedback * delayed;
            pos = pos + 1 == buf.Length ? 0 : pos + 1;
            return delayed;
        }

        private static double AllPass(double[] buf, ref int pos, double input)
        {
            double delayed = buf[pos];
            double output = delayed - AllPassGain * input;
            buf[pos] = input + AllPassGain * output;
            pos = pos + 1 == buf.Length ? 0 : pos + 1;
            return output;
        }
    }
}
