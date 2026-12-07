// Copyright 2026 🪿 MAXIMUM GOOSE LABORATORY
// SPDX-License-Identifier: Apache-2.0

using System;

namespace Mondocanto
{
    /// <summary>
    /// Decodes a RIFF/WAVE file to mono floating-point samples, in [-1, 1]. Handles PCM 16/24/32-bit
    /// integer and 32/64-bit IEEE float, mono or multi-channel (channels are averaged to mono), the
    /// WAVE_FORMAT_EXTENSIBLE container, and unknown chunks (LIST, smpl, ...) which are skipped.
    /// A truncated data chunk decodes the frames actually present. Malformed or unsupported input
    /// returns false rather than throwing, so a damaged sample is reported, never fatal.
    /// </summary>
    internal static class SampleWav
    {
        internal static bool TryDecode(byte[] bytes, out float[] mono, out int sampleRate)
        {
            mono = Array.Empty<float>();
            sampleRate = 0;
            if (bytes == null || bytes.Length < 44) return false;
            if (!FourCC(bytes, 0, "RIFF") || !FourCC(bytes, 8, "WAVE")) return false;

            int channels = 0, bits = 0, format = 0;
            long rate = 0;
            int dataOffset = -1;
            long dataLength = 0;
            bool haveFmt = false;

            long pos = 12;
            while (pos + 8 <= bytes.Length)
            {
                long size = ReadU32(bytes, pos + 4);
                long body = pos + 8;
                if (FourCC(bytes, pos, "fmt "))
                {
                    if (body + 16 > bytes.Length) return false;
                    format = ReadU16(bytes, body);
                    channels = ReadU16(bytes, body + 2);
                    rate = ReadU32(bytes, body + 4);
                    bits = ReadU16(bytes, body + 14);
                    if (format == 0xFFFE && body + 40 <= bytes.Length)
                    {
                        // WAVE_FORMAT_EXTENSIBLE: the real format is the first two bytes of the
                        // SubFormat GUID (the rest is the fixed KSDATAFORMAT_SUBTYPE marker).
                        int cbSize = ReadU16(bytes, body + 16);
                        if (cbSize >= 22 && body + 24 + 2 <= bytes.Length)
                            format = ReadU16(bytes, body + 24);
                    }
                    haveFmt = true;
                }
                else if (FourCC(bytes, pos, "data"))
                {
                    dataOffset = (int)body;
                    dataLength = size;
                }
                // Chunks are word-aligned: an odd size is followed by one pad byte.
                pos = body + size + (size & 1);
                if (size < 0) return false;
            }

            if (!haveFmt || dataOffset < 0 || channels < 1 || rate <= 0 || rate > int.MaxValue) return false;
            if (format != 1 && format != 3) return false;
            int bytesPerSample = bits / 8;
            if (bits != 16 && bits != 24 && bits != 32 && bits != 64) return false;
            if (format == 3 && bits != 32 && bits != 64) return false;
            if (format == 1 && bits == 64) return false;
            long frameBytes = (long)bytesPerSample * channels;
            if (frameBytes <= 0) return false;

            long available = bytes.Length - dataOffset;
            if (available < 0) available = 0;
            long declared = dataLength;
            long usable = Math.Min(declared, available);
            long frames = usable / frameBytes;
            if (frames <= 0) return false;
            if (frames > int.MaxValue) return false;

            var result = new float[(int)frames];
            for (long f = 0; f < frames; f++)
            {
                long frameAt = dataOffset + f * frameBytes;
                double sum = 0;
                for (int c = 0; c < channels; c++)
                {
                    long at = frameAt + (long)c * bytesPerSample;
                    sum += ReadSample(bytes, at, format, bits);
                }
                result[f] = (float)(sum / channels);
            }
            mono = result;
            sampleRate = (int)rate;
            return true;
        }

        private static double ReadSample(byte[] b, long at, int format, int bits)
        {
            if (format == 3)
            {
                if (bits == 32) return BitConverter.ToSingle(b, (int)at);
                return BitConverter.ToDouble(b, (int)at);
            }
            switch (bits)
            {
                case 16:
                    return ReadI16(b, at) / 32768.0;
                case 24:
                    {
                        int v = b[at] | (b[at + 1] << 8) | (b[at + 2] << 16);
                        if ((v & 0x800000) != 0) v |= unchecked((int)0xFF000000);
                        return v / 8388608.0;
                    }
                case 32:
                    return ReadI32(b, at) / 2147483648.0;
                default:
                    return 0;
            }
        }

        private static short ReadI16(byte[] b, long at) => (short)(b[at] | (b[at + 1] << 8));
        private static int ReadI32(byte[] b, long at) => b[at] | (b[at + 1] << 8) | (b[at + 2] << 16) | (b[at + 3] << 24);
        private static int ReadU16(byte[] b, long at) => b[at] | (b[at + 1] << 8);
        private static long ReadU32(byte[] b, long at) => (uint)(b[at] | (b[at + 1] << 8) | (b[at + 2] << 16) | (b[at + 3] << 24));

        private static bool FourCC(byte[] b, long at, string tag)
        {
            if (at + 4 > b.Length) return false;
            for (int i = 0; i < 4; i++)
                if (b[at + i] != tag[i]) return false;
            return true;
        }
    }
}