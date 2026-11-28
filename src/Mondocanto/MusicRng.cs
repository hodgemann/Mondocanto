// Copyright 2026 🪿 MAXIMUM GOOSE LABORATORY
// SPDX-License-Identifier: Apache-2.0

namespace Mondocanto
{
    /// <summary>
    /// One deterministic draw stream for a performance. The stream name is mixed with FNV-1a 64
    /// so two concerns (phrase shape, a later ornament) do not share a sequence.
    /// </summary>
    public sealed class MusicRng
    {
        private ulong _state;

        public MusicRng(int seed, string? stream)
        {
            ulong hash = 14695981039346656037UL;
            string name = stream ?? "";
            for (int i = 0; i < name.Length; i++)
            {
                hash ^= name[i];
                hash *= 1099511628211UL;
            }
            ulong s = (uint)seed;
            _state = hash ^ s ^ (s << 32) ^ 0x9E3779B97F4A7C15UL;
            if (_state == 0) _state = 0x9E3779B97F4A7C15UL;
            NextUInt();
        }

        public uint NextUInt()
        {
            ulong x = _state;
            x ^= x >> 12;
            x ^= x << 25;
            x ^= x >> 27;
            _state = x;
            return (uint)((x * 0x2545F4914F6CDD1DUL) >> 32);
        }

        /// <summary>Uniform in [0, count). A non-positive count yields 0.</summary>
        public int NextInt(int count)
        {
            if (count <= 1) return 0;
            uint span = (uint)count;
            uint limit = uint.MaxValue - uint.MaxValue % span;
            uint value;
            do { value = NextUInt(); } while (value >= limit);
            return (int)(value % span);
        }
    }
}
