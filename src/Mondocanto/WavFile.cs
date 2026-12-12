// Copyright 2026 🪿 MAXIMUM GOOSE LABORATORY
// SPDX-License-Identifier: Apache-2.0

using System;
using System.IO;

namespace Mondocanto
{
    /// <summary>
    /// Writes 16-bit mono PCM, mastered to full scale: the render's peak is scaled to 0 dBFS, so the
    /// file is a loud master rather than a turned-down stream. The WAV size field is 32-bit, so a
    /// longer buffer is refused rather than cut short. An existing path is refused rather than overwritten.
    /// </summary>
    public static class WavFile
    {
        /// <summary>The most 16-bit mono frames the 32-bit WAV size field can describe.</summary>
        internal const long MaxFrames = (uint.MaxValue - 36L) / 2L;

        public static void Write(string path, int sampleRate, Conductor conductor, long frames)
        {
            if (path == null || string.IsNullOrWhiteSpace(path)) throw new ArgumentException("a path is required", nameof(path));
            if (sampleRate <= 0) throw new ArgumentException("sample rate must be positive", nameof(sampleRate));
            if (conductor == null) throw new ArgumentNullException(nameof(conductor));
            if (frames < 0) throw new ArgumentException("frame count must be zero or positive", nameof(frames));
            if (conductor.Plan.SampleRate != sampleRate)
                throw new ArgumentException("sample rate does not match the performance", nameof(sampleRate));
            if (File.Exists(path)) throw new IOException("refusing to overwrite " + path);
            // Compare before multiplying. frames * 2 wraps negative past long.MaxValue / 2 and would pass a later check.
            if (frames > MaxFrames)
                throw new IOException("WAV cannot hold that many samples: its size field is 32-bit.");
            long bytes = frames * 2L;
            // Master the render to full scale. Mondocanto writes a master audio file, not a
            // turned-down stream: buffer the performance, find its peak, and scale so that peak
            // reaches 0 dBFS. A streaming service may turn a master down for delivery; that is its
            // business, not the file's. The gain is a pure function of the render, so it stays
            // deterministic. Silence (peak 0) is left as silence.
            var all = new float[(int)frames];
            var buffer = new float[4096];
            long filled = 0;
            while (filled < frames)
            {
                int count = frames - filled >= buffer.Length ? buffer.Length : (int)(frames - filled);
                float[] chunk = count == buffer.Length ? buffer : new float[count];
                conductor.Mix(chunk, 1, 1f);
                Array.Copy(chunk, 0, all, filled, count);
                filled += count;
            }
            float peak = 0f;
            for (int i = 0; i < all.Length; i++)
            {
                float a = Math.Abs(all[i]);
                if (a > peak) peak = a;
            }
            float gain = peak > 0f ? 1f / peak : 1f;
            var pcm = new byte[buffer.Length * 2];
            FileStream? stream = null;
            bool opened = false;
            try
            {
                stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
                opened = true;
                WriteHeader(stream, sampleRate, (uint)bytes);
                long left = frames;
                long at = 0;
                while (left > 0)
                {
                    int count = left >= buffer.Length ? buffer.Length : (int)left;
                    int used = 0;
                    for (int i = 0; i < count; i++)
                    {
                        float sample = all[at + i] * gain;
                        if (sample > 1f) sample = 1f;
                        if (sample < -1f) sample = -1f;
                        int value = (int)Math.Round(sample * 32767.0);
                        if (value > 32767) value = 32767;
                        if (value < -32768) value = -32768;
                        pcm[used++] = (byte)(value & 0xFF);
                        pcm[used++] = (byte)((value >> 8) & 0xFF);
                    }
                    stream.Write(pcm, 0, count * 2);
                    at += count;
                    left -= count;
                }
                stream.Flush();
                stream.Dispose();
                stream = null;
            }
            catch
            {
                if (stream != null)
                {
                    try { stream.Dispose(); } catch { /* report the original failure */ }
                    stream = null;
                }
                // Only a file this call created is removed. A failed open must not delete someone else's file.
                if (opened && File.Exists(path))
                {
                    try { File.Delete(path); } catch { /* the write error is the one to surface */ }
                }
                throw;
            }
        }

        private static void WriteHeader(Stream stream, int sampleRate, uint dataBytes)
        {
            uint chunk = 36u + dataBytes;
            var header = new byte[44];
            Header(header, 0, "RIFF");
            Int(header, 4, chunk);
            Header(header, 8, "WAVE");
            Header(header, 12, "fmt ");
            Int(header, 16, 16);
            Short(header, 20, 1);
            Short(header, 22, 1);
            Int(header, 24, (uint)sampleRate);
            Int(header, 28, (uint)sampleRate * 2u);
            Short(header, 32, 2);
            Short(header, 34, 16);
            Header(header, 36, "data");
            Int(header, 40, dataBytes);
            stream.Write(header, 0, header.Length);
        }

        private static void Header(byte[] dst, int at, string text)
        {
            for (int i = 0; i < 4; i++) dst[at + i] = (byte)text[i];
        }

        private static void Int(byte[] dst, int at, uint value)
        {
            dst[at] = (byte)value;
            dst[at + 1] = (byte)(value >> 8);
            dst[at + 2] = (byte)(value >> 16);
            dst[at + 3] = (byte)(value >> 24);
        }

        private static void Short(byte[] dst, int at, ushort value)
        {
            dst[at] = (byte)value;
            dst[at + 1] = (byte)(value >> 8);
        }
    }
}
