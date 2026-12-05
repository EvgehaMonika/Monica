#if UNITY_EDITOR
using System;
using System.IO;
using UnityEngine;

namespace Dungeon
{
    // The trailer's music, synthesized note by note to fit the shots: bells over the intro, a boom on the title,
    // war drums through the fights, a music box at night, a last boom on the end card. A minor, 120 bpm.
    public static class Score
    {
        static float[] L, R;
        static int rate;
        static System.Random rnd;

        const float Beat = 0.5f;
        static readonly int[][] Chords = { new[] { 57, 60, 64 }, new[] { 53, 57, 60 }, new[] { 48, 52, 55 }, new[] { 52, 56, 59 } }; // Am F C E
        static float Hz(int midi) => 440f * Mathf.Pow(2f, (midi - 69) / 12f);
        static int[] ChordAt(float t) => Chords[(int)(t / 4f) % 4];

        public static float[] Render(float length, int sampleRate)
        {
            rate = sampleRate;
            var n = (int)(length * rate);
            L = new float[n];
            R = new float[n];
            rnd = new System.Random(7);

            // drone under everything, louder in the fights
            Drone(0, length, t => t < 15 ? 0.05f : t < 38 ? 0.07f : t < 90 ? 0.1f : t < 103 ? 0.04f : 0.08f);

            // pads: chords every 4 s from the title on; the intro has only the drone and the bells
            for (var t = 16f; t < 90f; t += 4f) Pad(t, 4f, ChordAt(t), t < 38 ? 0.035f : 0.05f);
            for (var t = 103f; t < length; t += 7f) Pad(t, 7f, Chords[0], 0.06f);

            // intro bells: slow, from the A minor pentatonic
            int[] penta = { 69, 72, 74, 76, 79, 81 };
            for (var t = 0.4f; t < 14f; t += 0.9f) Bell(t, Hz(penta[rnd.Next(penta.Length)]), 0.12f, (float)rnd.NextDouble() * 1.4f - 0.7f);

            // risers into the booms
            Riser(12.4f, 2.0f); Riser(82.2f, 2.2f); Riser(101f, 2.0f);
            Boom(14.4f, 0.9f); Boom(84.4f, 0.8f); Boom(103f, 1f);

            // the build shot: a light pulse; then war drums and bass through the fights
            for (var t = 27f; t < 38f; t += Beat * 2) Kick(t, 0.35f);
            for (var b = 0; ; b++)
            {
                var t = 38f + b * Beat;
                if (t >= 84f) break;
                var inBar = b % 8;
                Kick(t, inBar % 2 == 0 ? 0.55f : 0.3f);
                if (inBar == 2 || inBar == 6) Snare(t, 0.3f);
                if (t > 50 && inBar == 7) { Tom(t + Beat * 0.5f, 0.25f, 110); Tom(t + Beat * 0.75f, 0.25f, 90); }
                var root = ChordAt(t)[0] - 24;
                Bass(t, Beat * 0.9f, Hz(root), 0.16f);
                Bass(t + Beat * 0.5f, Beat * 0.4f, Hz(root + 12), 0.09f);
                if (t > 62) Hat(t + Beat * 0.5f, 0.06f);
            }
            // the gate: a heavy hit on every seal broken, roughly
            for (var t = 74f; t < 84f; t += 2f) Tom(t, 0.35f, 70);

            // night: a music box over the city, then the casino wheel ticks slowing down
            for (var t = 90.5f; t < 103f; t += 0.3f)
            {
                var ch = Chords[(int)((t - 90.5f) / 2.4f) % 4];
                var k = (int)((t - 90.5f) / 0.3f);
                Bell(t, Hz(ch[k % 3] + 24 + (k % 6 >= 3 ? 12 : 0)), 0.055f, k % 2 == 0 ? -0.4f : 0.4f, 1.8f);
            }
            for (float t = 99.4f, gap = 0.05f; t < 102.6f; t += gap, gap *= 1.09f) Tick(t, 0.12f);

            Reverb();
            // fade in, fade out, normalize
            var peak = 0f;
            for (var i = 0; i < n; i++)
            {
                var t = i / (float)rate;
                var g = Mathf.Clamp01(t / 0.5f) * Mathf.Clamp01((length - t) / 2.5f);
                L[i] *= g; R[i] *= g;
                peak = Mathf.Max(peak, Mathf.Abs(L[i]), Mathf.Abs(R[i]));
            }
            var outBuf = new float[n * 2];
            var norm = peak > 0 ? 0.89f / peak : 1f;
            for (var i = 0; i < n; i++) { outBuf[i * 2] = L[i] * norm; outBuf[i * 2 + 1] = R[i] * norm; }
            return outBuf;
        }

        static void Put(int i, float v, float pan)
        {
            if (i < 0 || i >= L.Length) return;
            L[i] += v * (1f - Mathf.Max(0, pan));
            R[i] += v * (1f + Mathf.Min(0, pan));
        }

        static void Drone(float from, float to, Func<float, float> amp)
        {
            int a = (int)(from * rate), b = (int)(to * rate);
            for (var i = a; i < b; i++)
            {
                var t = i / (float)rate;
                var v = Mathf.Sin(2 * Mathf.PI * 55f * t) + 0.5f * Mathf.Sin(2 * Mathf.PI * 55.3f * t) + 0.25f * Mathf.Sin(2 * Mathf.PI * 110.2f * t);
                v *= amp(t) * (0.85f + 0.15f * Mathf.Sin(t * 0.7f));
                L[i] += v; R[i] += v;
            }
        }

        static void Pad(float start, float dur, int[] chord, float amp)
        {
            int a = (int)(start * rate), len = (int)(dur * rate);
            for (var j = 0; j < len; j++)
            {
                var t = j / (float)rate;
                var env = Mathf.Clamp01(t / 0.8f) * Mathf.Clamp01((dur - t) / 0.8f);
                float l = 0, r = 0;
                foreach (var m in chord)
                {
                    var f = Hz(m - 12);
                    for (var h = 1; h <= 4; h++)
                    {
                        var ph = 2 * Mathf.PI * f * h * (start + t);
                        l += Mathf.Sin(ph * 1.002f) / h;
                        r += Mathf.Sin(ph * 0.998f) / h;
                    }
                }
                var k = a + j;
                if (k < L.Length) { L[k] += l * amp * env; R[k] += r * amp * env; }
            }
        }

        static void Bell(float start, float f, float amp, float pan, float decay = 2.5f)
        {
            int a = (int)(start * rate), len = (int)(decay * 1.5f * rate);
            for (var j = 0; j < len; j++)
            {
                var t = j / (float)rate;
                var v = (Mathf.Sin(2 * Mathf.PI * f * t) + 0.4f * Mathf.Sin(2 * Mathf.PI * f * 2.76f * t) * Mathf.Exp(-t * 3f)) * Mathf.Exp(-t * 3f / decay) * Mathf.Clamp01(t * 400f);
                Put(a + j, v * amp, pan);
            }
        }

        static void Boom(float start, float amp)
        {
            int a = (int)(start * rate), len = (int)(4f * rate);
            var ph = 0f;
            for (var j = 0; j < len; j++)
            {
                var t = j / (float)rate;
                ph += 2 * Mathf.PI * (38f + 70f * Mathf.Exp(-t * 6f)) / rate;
                var v = Mathf.Sin(ph) * Mathf.Exp(-t * 1.1f) + Noise() * 0.5f * Mathf.Exp(-t * 9f);
                Put(a + j, v * amp, 0);
            }
        }

        static void Riser(float start, float dur)
        {
            int a = (int)(start * rate), len = (int)(dur * rate);
            float ph = 0, lp = 0;
            for (var j = 0; j < len; j++)
            {
                var k = j / (float)len;
                ph += 2 * Mathf.PI * (200f + 900f * k * k) / rate;
                lp += (Noise() - lp) * (0.02f + 0.3f * k);
                var v = (lp * 0.8f + Mathf.Sin(ph) * 0.15f) * k * k * 0.35f;
                Put(a + j, v, Mathf.Sin(k * 20f) * 0.3f);
            }
        }

        static void Kick(float start, float amp)
        {
            int a = (int)(start * rate), len = (int)(0.45f * rate);
            var ph = 0f;
            for (var j = 0; j < len; j++)
            {
                var t = j / (float)rate;
                ph += 2 * Mathf.PI * (50f + 110f * Mathf.Exp(-t * 30f)) / rate;
                Put(a + j, Mathf.Sin(ph) * Mathf.Exp(-t * 7f) * amp, 0);
            }
        }

        static void Tom(float start, float amp, float f)
        {
            int a = (int)(start * rate), len = (int)(0.7f * rate);
            var ph = 0f;
            for (var j = 0; j < len; j++)
            {
                var t = j / (float)rate;
                ph += 2 * Mathf.PI * f * (1f + 0.5f * Mathf.Exp(-t * 15f)) / rate;
                Put(a + j, (Mathf.Sin(ph) + Noise() * 0.3f * Mathf.Exp(-t * 30f)) * Mathf.Exp(-t * 5f) * amp, -0.2f);
            }
        }

        static void Snare(float start, float amp)
        {
            int a = (int)(start * rate), len = (int)(0.3f * rate);
            var hp = 0f;
            for (var j = 0; j < len; j++)
            {
                var t = j / (float)rate;
                var nz = Noise();
                hp = nz - hp * 0.5f;
                Put(a + j, (hp * 0.7f + Mathf.Sin(2 * Mathf.PI * 190f * t) * 0.4f) * Mathf.Exp(-t * 14f) * amp, 0.15f);
            }
        }

        static void Hat(float start, float amp)
        {
            int a = (int)(start * rate), len = (int)(0.08f * rate);
            var prev = 0f;
            for (var j = 0; j < len; j++)
            {
                var nz = Noise();
                Put(a + j, (nz - prev) * Mathf.Exp(-j / (float)rate * 60f) * amp, 0.35f);
                prev = nz;
            }
        }

        static void Tick(float start, float amp)
        {
            int a = (int)(start * rate), len = (int)(0.03f * rate);
            for (var j = 0; j < len; j++) Put(a + j, Mathf.Sin(2 * Mathf.PI * 2400f * j / rate) * Mathf.Exp(-j / (float)rate * 200f) * amp, 0.25f);
        }

        static void Bass(float start, float dur, float f, float amp)
        {
            int a = (int)(start * rate), len = (int)(dur * rate);
            for (var j = 0; j < len; j++)
            {
                var t = j / (float)rate;
                var ph = f * t;
                var saw = 2f * (ph - Mathf.Floor(ph + 0.5f));
                var v = (Mathf.Sin(2 * Mathf.PI * f * t) * 0.7f + saw * 0.3f) * Mathf.Clamp01(t * 200f) * Mathf.Clamp01((dur - t) * 40f);
                Put(a + j, v * amp, 0);
            }
        }

        static float Noise() => (float)rnd.NextDouble() * 2f - 1f;

        // three feedback combs per side, slightly different lengths left and right for width
        static void Reverb()
        {
            int[] dl = { 1557, 1617, 1491 }, dr = { 1422, 1580, 1688 };
            var outL = new float[L.Length];
            var outR = new float[R.Length];
            foreach (var (src, dst, lens) in new[] { (L, outL, dl), (R, outR, dr) })
                foreach (var d0 in lens)
                {
                    var d = d0 * rate / 44100;
                    var buf = new float[d];
                    for (var i = 0; i < src.Length; i++)
                    {
                        var y = buf[i % d];
                        buf[i % d] = src[i] + y * 0.78f;
                        dst[i] += y;
                    }
                }
            for (var i = 0; i < L.Length; i++) { L[i] += outL[i] * 0.09f; R[i] += outR[i] * 0.09f; }
        }

        public static void WriteWav(string path, float[] interleaved, int sampleRate)
        {
            using var w = new BinaryWriter(File.Create(path));
            var bytes = interleaved.Length * 2;
            w.Write("RIFF".ToCharArray()); w.Write(36 + bytes); w.Write("WAVE".ToCharArray());
            w.Write("fmt ".ToCharArray()); w.Write(16); w.Write((short)1); w.Write((short)2); w.Write(sampleRate); w.Write(sampleRate * 4); w.Write((short)4); w.Write((short)16);
            w.Write("data".ToCharArray()); w.Write(bytes);
            foreach (var s in interleaved) w.Write((short)(Mathf.Clamp(s, -1f, 1f) * 32767));
        }
    }
}
#endif
