#if UNITY_EDITOR
using System;
using System.IO;
using UnityEngine;

namespace Dungeon
{
    // The trailer's timeline and its music. Cards are the black intertitles the director shows and the hits the
    // score lands on; the music is synthesized note by note: a choir and drone under the intro, a brass "braam" on
    // every big title, war drums, strings and brass stabs through the fights, a music box at night. A minor, 90 bpm.
    public static class Score
    {
        public static readonly (float from, float to, string text, int size)[] Cards =
        {
            (0f, 3.4f, "ОН ЗНАЕТ ВСЁ, ЧТО БЫЛО", 84),
            (3.4f, 6.8f, "И ВСЁ, ЧТО БУДЕТ", 84),
            (14.2f, 17.2f, "ЕМУ НУЖЕН МЕНЕДЖЕР", 96),
            (23.8f, 26.2f, "РАССТАВЬ ЧУДОВИЩ", 96),
            (36f, 38.4f, "ЗАМАНИ ЖАДНЫХ", 96),
            (48f, 50.4f, "ПРИНЕСИ ИХ В ЖЕРТВУ", 96),
            (60f, 62.2f, "ПОВЕЛЕВАЙ ТЬМОЙ", 96),
            (71f, 73.4f, "ОНИ ПРИДУТ К ВРАТАМ", 96),
            (83f, 84.6f, "ГНЕВ", 220),
            (100f, 101f, "ЖЕРТВЫ", 150),
            (101f, 102f, "ЗОЛОТО", 150),
            (102f, 103f, "ВЛАСТЬ", 150),
        };

        static float[] L, R;
        static int rate;
        static System.Random rnd;

        const float Beat = 60f / 90f, Bar = Beat * 4;
        static readonly int[][] Chords = { new[] { 57, 60, 64 }, new[] { 53, 57, 60 }, new[] { 48, 52, 55 }, new[] { 55, 59, 62 } }; // Am F C G
        static float Hz(int midi) => 440f * Mathf.Pow(2f, (midi - 69) / 12f);
        static int[] ChordAt(float t) => Chords[(int)(t / (Bar * 2)) % 4];

        static bool InCard(float t)
        {
            foreach (var c in Cards) if (t >= c.from - 0.05f && t < c.to - 0.15f) return true;
            return false;
        }

        public static float[] Render(float length, int sampleRate)
        {
            rate = sampleRate;
            var n = (int)(length * rate);
            L = new float[n];
            R = new float[n];
            rnd = new System.Random(7);

            // ---- intro: drone, a distant choir, bells; soft low hits on the first two titles ----
            Drone(0, 90f, t => t < 14 ? 0.06f + 0.004f * t : t < 83 ? 0.1f : 0.07f);
            Choir(0f, 14.4f, Chords[0], 0.05f);
            int[] penta = { 69, 72, 74, 76, 79, 81 };
            for (var t = 7f; t < 13.6f; t += 1.1f) Bell(t, Hz(penta[rnd.Next(penta.Length)]), 0.07f, (float)rnd.NextDouble() * 1.4f - 0.7f);
            Tom(0.05f, 0.5f, 55); Tom(3.4f, 0.5f, 55);

            // ---- the big titles: a riser, then boom and braam; the smaller ones just boom ----
            foreach (var c in Cards)
            {
                if (c.from < 6 || c.from >= 100) continue;
                var big = c.from is > 14 and < 15 || c.from is > 82 and < 84;
                Riser(c.from - (big ? 2.4f : 1.5f), big ? 2.4f : 1.5f, big ? 0.45f : 0.3f);
                Boom(c.from, big ? 1f : 0.75f);
                if (big) Braam(c.from, 4.5f, 0.55f, 45);
                else Braam(c.from, 2.2f, 0.28f, 45);
            }

            // ---- from the blueprint on: choir chords, then drums that grow shot by shot ----
            for (var t = 17.2f; t < 83f; t += Bar * 2) Choir(t, Bar * 2, ChordAt(t), t < 38 ? 0.035f : 0.045f);
            for (var b = 0; ; b++)
            {
                var t = 17.2f + b * Beat * 0.5f;  // eighth notes
                if (t >= 83f) break;
                if (InCard(t)) continue;           // the music holds its breath under every title
                var e = b % 16;                    // position in the bar, in eighths... two bars of eight
                var root = ChordAt(t)[0] - 24;
                if (t < 26)
                {
                    if (e % 8 == 0) Tom(t, 0.45f, 60);
                    continue;
                }
                // taiko pattern: heavy on 1, answers on the off beats
                if (e % 8 == 0) { Kick(t, 0.7f); Tom(t, 0.5f, 58); }
                if (e % 8 == 3 || e % 8 == 6) Tom(t, 0.35f, 75);
                if (t > 38 && (e % 8 == 4)) Snare(t, 0.32f);
                if (t > 50 && e % 2 == 1) Tom(t, 0.12f, 140);
                if (e % 2 == 0) Bass(t, Beat * 0.45f, Hz(root), 0.18f);
                // strings: an ostinato of the chord, eighths, then sixteenths in the climax
                var ch = ChordAt(t);
                if (t > 38)
                {
                    Strings(t, Beat * 0.45f, Hz(ch[e % 3] + (e % 6 >= 3 ? 12 : 0)), 0.05f);
                    if (t > 62) Strings(t + Beat * 0.25f, Beat * 0.22f, Hz(ch[(e + 1) % 3] + 12), 0.04f);
                }
                // brass stabs on each chord change in the climax
                if (t > 62 && b % 16 == 0) Brass(t, Beat * 1.5f, ch, 0.12f);
                if (t > 50 && t < 83 && e == 15) { Tom(t + Beat * 0.25f, 0.4f, 90); }
            }
            // the gate: a heavy hit every two seconds, like a ram
            for (var t = 75f; t < 82.5f; t += 2f) { Boom(t, 0.35f); }

            // ---- wrath: the biggest hit, choir held over the fallout ----
            Boom(84.6f, 1f);
            Braam(84.6f, 5.5f, 0.6f, 40);
            Choir(84.6f, 5.6f, Chords[0], 0.06f);

            // ---- night: a music box over the city, the casino wheel ticking down ----
            Choir(90f, 10f, Chords[1], 0.025f);
            for (var t = 90.5f; t < 99.8f; t += 0.32f)
            {
                var ch = Chords[(int)((t - 90.5f) / 2.56f) % 4];
                var k = (int)((t - 90.5f) / 0.32f);
                Bell(t, Hz(ch[k % 3] + 24 + (k % 6 >= 3 ? 12 : 0)), 0.05f, k % 2 == 0 ? -0.4f : 0.4f, 1.8f);
            }
            for (float t = 97f, gap = 0.045f; t < 99.6f; t += gap, gap *= 1.09f) Tick(t, 0.1f);

            // ---- three hammer blows and the title ----
            Riser(98.2f, 1.8f, 0.4f);
            foreach (var t in new[] { 100f, 101f, 102f }) { Boom(t, 0.8f); Braam(t, 0.9f, 0.35f, 45); Tom(t, 0.6f, 55); }
            Riser(102.2f, 0.8f, 0.3f);
            Boom(103f, 1.1f);
            Braam(103f, 7f, 0.7f, 45);
            Choir(103f, 7f, Chords[0], 0.07f);
            Bell(106.6f, Hz(81), 0.12f, 0, 3f);

            Reverb();
            // fade in/out, glue with a soft clip, normalize
            var peak = 0f;
            for (var i = 0; i < n; i++)
            {
                var t = i / (float)rate;
                var gain = Mathf.Clamp01(t / 0.3f) * Mathf.Clamp01((length - t) / 2.5f);
                L[i] *= gain; R[i] *= gain;
                peak = Mathf.Max(peak, Mathf.Abs(L[i]), Mathf.Abs(R[i]));
            }
            var outBuf = new float[n * 2];
            var norm = peak > 0 ? 1f / peak : 1f;
            const float drive = 2.2f;
            var tanhD = (float)Math.Tanh(drive);
            for (var i = 0; i < n; i++)
            {
                outBuf[i * 2] = 0.93f * (float)Math.Tanh(drive * L[i] * norm) / tanhD;
                outBuf[i * 2 + 1] = 0.93f * (float)Math.Tanh(drive * R[i] * norm) / tanhD;
            }
            return outBuf;
        }

        static void Put(int i, float v, float pan)
        {
            if (i < 0 || i >= L.Length) return;
            L[i] += v * (1f - Mathf.Max(0, pan));
            R[i] += v * (1f + Mathf.Min(0, pan));
        }

        static float Saw(float ph) => 2f * (ph - Mathf.Floor(ph + 0.5f));
        static float Lp(float fc) => 1f - Mathf.Exp(-2f * Mathf.PI * fc / rate);

        static void Drone(float from, float to, Func<float, float> amp)
        {
            int a = (int)(from * rate), b = Mathf.Min(L.Length, (int)(to * rate));
            for (var i = a; i < b; i++)
            {
                var t = i / (float)rate;
                var v = Mathf.Sin(2 * Mathf.PI * 55f * t) + 0.5f * Mathf.Sin(2 * Mathf.PI * 55.3f * t) + 0.25f * Mathf.Sin(2 * Mathf.PI * 110.2f * t);
                v *= amp(t) * (0.85f + 0.15f * Mathf.Sin(t * 0.7f)) * Mathf.Clamp01((to - t) / 2f);
                L[i] += v; R[i] += v;
            }
        }

        // a choir of detuned, darkened saws with a slow vibrato: "aah" in the distance
        static void Choir(float start, float dur, int[] chord, float amp)
        {
            int a = (int)(start * rate), len = (int)(dur * rate);
            var k = Lp(900f);
            foreach (var m in chord)
            foreach (var oct in new[] { -12, 0 })
                for (var v = 0; v < 3; v++)
                {
                    var f = Hz(m + oct) * (1f + (v - 1) * 0.004f);
                    var pan = (v - 1) * 0.6f;
                    float ph = (float)rnd.NextDouble(), lp = 0, lp2 = 0;
                    for (var j = 0; j < len; j++)
                    {
                        var t = j / (float)rate;
                        ph += f * (1f + 0.004f * Mathf.Sin(2 * Mathf.PI * 5.2f * t + v)) / rate;
                        lp += (Saw(ph) - lp) * k;
                        lp2 += (lp - lp2) * k;
                        var env = Mathf.Clamp01(t / 1.0f) * Mathf.Clamp01((dur - t) / 1.0f);
                        Put(a + j, lp2 * env * amp * 0.5f, pan);
                    }
                }
        }

        // the trailer "braam": a low brass cluster whose filter opens hard, then dies away
        static void Braam(float start, float dur, float amp, int root)
        {
            int a = (int)(start * rate), len = (int)(dur * rate);
            foreach (var (m, gain) in new[] { (root - 12, 1f), (root, 0.9f), (root + 7, 0.6f), (root + 12, 0.5f) })
                for (var v = 0; v < 2; v++)
                {
                    var f = Hz(m) * (1f + (v == 0 ? -0.003f : 0.003f));
                    float ph = (float)rnd.NextDouble(), lp = 0, lp2 = 0;
                    for (var j = 0; j < len; j++)
                    {
                        var t = j / (float)rate;
                        ph += f / rate;
                        var fc = 120f + 1500f * Mathf.Exp(-t * 2.2f);
                        var k = Lp(fc);
                        lp += (Saw(ph) - lp) * k;
                        lp2 += (lp - lp2) * k;
                        var env = Mathf.Clamp01(t / 0.04f) * Mathf.Exp(-t * 2.6f / dur) * Mathf.Clamp01((dur - t) / 0.3f);
                        Put(a + j, lp2 * env * amp * gain * 0.6f, v == 0 ? -0.3f : 0.3f);
                    }
                }
        }

        static void Brass(float start, float dur, int[] chord, float amp)
        {
            int a = (int)(start * rate), len = (int)(dur * rate);
            foreach (var m in chord)
            {
                var f = Hz(m - 12);
                float ph = 0, lp = 0;
                for (var j = 0; j < len; j++)
                {
                    var t = j / (float)rate;
                    ph += f / rate;
                    lp += (Saw(ph) - lp) * Lp(300f + 2500f * Mathf.Exp(-t * 6f));
                    var env = Mathf.Clamp01(t / 0.02f) * Mathf.Exp(-t * 3f) * Mathf.Clamp01((dur - t) / 0.1f);
                    Put(a + j, lp * env * amp, 0);
                }
            }
        }

        static void Strings(float start, float dur, float f, float amp)
        {
            int a = (int)(start * rate), len = (int)(dur * rate);
            float ph = 0, lp = 0;
            var k = Lp(2200f);
            for (var j = 0; j < len; j++)
            {
                var t = j / (float)rate;
                ph += f / rate;
                lp += (Saw(ph) - lp) * k;
                var env = Mathf.Clamp01(t / 0.01f) * Mathf.Clamp01((dur - t) / 0.03f);
                Put(a + j, lp * env * amp, 0.25f);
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
            float ph = 0, lp = 0;
            for (var j = 0; j < len; j++)
            {
                var t = j / (float)rate;
                ph += 2 * Mathf.PI * (34f + 80f * Mathf.Exp(-t * 7f)) / rate;
                lp += (Noise() - lp) * 0.08f;
                var v = Mathf.Sin(ph) * Mathf.Exp(-t * 1.0f) + lp * 1.5f * Mathf.Exp(-t * 5f);
                Put(a + j, v * amp, 0);
            }
        }

        // a reversed-cymbal swell with a rising whistle, ending exactly on the hit
        static void Riser(float start, float dur, float amp)
        {
            int a = (int)(start * rate), len = (int)(dur * rate);
            float ph = 0, lp = 0;
            for (var j = 0; j < len; j++)
            {
                var k = j / (float)len;
                ph += 2 * Mathf.PI * (180f + 1100f * k * k) / rate;
                lp += (Noise() - lp) * (0.03f + 0.5f * k);
                var v = (lp * 0.9f + Mathf.Sin(ph) * 0.12f) * k * k * k * amp;
                Put(a + j, v, Mathf.Sin(k * 20f) * 0.3f);
            }
        }

        static void Kick(float start, float amp)
        {
            int a = (int)(start * rate), len = (int)(0.5f * rate);
            var ph = 0f;
            for (var j = 0; j < len; j++)
            {
                var t = j / (float)rate;
                ph += 2 * Mathf.PI * (45f + 120f * Mathf.Exp(-t * 28f)) / rate;
                Put(a + j, Mathf.Sin(ph) * Mathf.Exp(-t * 6f) * amp, 0);
            }
        }

        // taiko-like drum: a pitched body and a slap of noise
        static void Tom(float start, float amp, float f)
        {
            int a = (int)(start * rate), len = (int)(0.9f * rate);
            var ph = 0f;
            for (var j = 0; j < len; j++)
            {
                var t = j / (float)rate;
                ph += 2 * Mathf.PI * f * (1f + 0.6f * Mathf.Exp(-t * 18f)) / rate;
                Put(a + j, (Mathf.Sin(ph) + Noise() * 0.35f * Mathf.Exp(-t * 35f)) * Mathf.Exp(-t * 4.5f) * amp, f > 100 ? 0.3f : -0.15f);
            }
        }

        static void Snare(float start, float amp)
        {
            int a = (int)(start * rate), len = (int)(0.35f * rate);
            var hp = 0f;
            for (var j = 0; j < len; j++)
            {
                var t = j / (float)rate;
                hp = Noise() - hp * 0.5f;
                Put(a + j, (hp * 0.7f + Mathf.Sin(2 * Mathf.PI * 180f * t) * 0.4f) * Mathf.Exp(-t * 11f) * amp, 0.1f);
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
                var v = (Mathf.Sin(2 * Mathf.PI * f * t) * 0.7f + Saw(f * t) * 0.3f) * Mathf.Clamp01(t * 200f) * Mathf.Clamp01((dur - t) * 40f);
                Put(a + j, v * amp, 0);
            }
        }

        static float Noise() => (float)rnd.NextDouble() * 2f - 1f;

        // four feedback combs per side and a long tail: a stone hall
        static void Reverb()
        {
            int[] dl = { 1557, 1617, 1491, 1867 }, dr = { 1422, 1580, 1688, 1931 };
            var outL = new float[L.Length];
            var outR = new float[R.Length];
            foreach (var (src, dst, lens) in new[] { (L, outL, dl), (R, outR, dr) })
                foreach (var d0 in lens)
                {
                    var d = d0 * rate / 44100;
                    var buf = new float[d];
                    var damp = 0f;
                    for (var i = 0; i < src.Length; i++)
                    {
                        var y = buf[i % d];
                        damp += (y - damp) * 0.4f;              // the tail darkens as it decays
                        buf[i % d] = src[i] + damp * 0.84f;
                        dst[i] += y;
                    }
                }
            for (var i = 0; i < L.Length; i++) { L[i] += outL[i] * 0.08f; R[i] += outR[i] * 0.08f; }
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
