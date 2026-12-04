using System;
using System.Collections.Generic;
using UnityEngine;

namespace Dungeon
{
    // A number or word that pops over a fighter's head, rises and fades.
    public class FloatText : MonoBehaviour
    {
        static Font font;
        TextMesh tm;
        float t;

        public static void Spawn(Fighter f, string text, Color color, float extraY = 0f)
        {
            if (!f || !f.transform.parent) return;
            if (!font) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var go = new GameObject("FloatText");
            go.transform.SetParent(f.transform.parent, false);
            go.transform.localPosition = f.Pos + new Vector3(UnityEngine.Random.Range(-0.25f, 0.25f), 2.4f + extraY);
            var tm = go.AddComponent<TextMesh>();
            tm.font = font;
            tm.text = text;
            tm.fontSize = 48;
            tm.characterSize = 0.07f;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.fontStyle = FontStyle.Bold;
            tm.color = color;
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = font.material;
            mr.sortingOrder = 4000;
            go.AddComponent<FloatText>().tm = tm;
        }

        void Update()
        {
            t += Time.deltaTime;
            transform.localPosition += Vector3.up * (1.2f * Time.deltaTime);
            var c = tm.color;
            c.a = Mathf.Clamp01(1.5f - t * 1.6f);
            tm.color = c;
            if (t > 0.95f) Destroy(gameObject);
        }
    }

    // Tiny synthesized sound effects: no audio files needed.
    public static class Sfx
    {
        const int Rate = 22050;
        static AudioSource src;
        static readonly Dictionary<string, AudioClip> clips = new();
        static readonly Dictionary<string, float> last = new();
        static readonly System.Random rng = new(7);

        static float Noise() => (float)rng.NextDouble() * 2f - 1f;
        static float Sq(float f, float t) => Mathf.Sin(2 * Mathf.PI * f * t) > 0 ? 1f : -1f;

        static AudioClip Clip(string name, float dur, Func<float, float> wave)
        {
            if (clips.TryGetValue(name, out var c) && c) return c;
            var n = (int)(Rate * dur);
            var data = new float[n];
            for (var i = 0; i < n; i++)
            {
                var t = (float)i / Rate;
                data[i] = Mathf.Clamp(wave(t), -1f, 1f) * Mathf.Clamp01((dur - t) * 30f); // no click at the end
            }
            c = AudioClip.Create(name, n, 1, Rate, false);
            c.SetData(data, 0);
            return clips[name] = c;
        }

        static void Play(string name, float dur, Func<float, float> wave, float volume, float minGap = 0.05f)
        {
            if (last.TryGetValue(name, out var l) && Time.unscaledTime - l < minGap) return;
            last[name] = Time.unscaledTime;
            if (!src)
            {
                src = new GameObject("Sfx").AddComponent<AudioSource>();
                src.ignoreListenerPause = true;
            }
            src.PlayOneShot(Clip(name, dur, wave), volume);
        }

        static AudioSource music;

        // A 16-second dungeon loop: a slow minor chord drone with a soft arpeggio on top.
        public static void Music(float volume)
        {
            if (!music)
            {
                music = new GameObject("Music").AddComponent<AudioSource>();
                music.loop = true;
                music.ignoreListenerPause = true;
                music.clip = Clip("music", 16f, MusicWave);
                music.Play();
            }
            music.volume = volume * 0.6f;
        }

        static readonly float[] roots = { 110f, 87.31f, 130.81f, 98f };                 // Am, F, C, G
        static readonly float[][] chords = { new[] { 1f, 1.2f, 1.5f }, new[] { 1f, 1.25f, 1.5f }, new[] { 1f, 1.25f, 1.5f }, new[] { 1f, 1.25f, 1.5f } };
        static readonly int[] pattern = { 0, 1, 2, 1, 0, 2, 1, 2 };

        static float MusicWave(float t)
        {
            var ci = (int)(t / 2f) % 4;
            var local = t % 2f;
            var root = roots[ci];
            var env = Mathf.Min(1f, local * 3f, (2f - local) * 3f);
            var pad = 0.16f * env * (Mathf.Sin(2 * Mathf.PI * root * t) + 0.5f * Mathf.Sin(2 * Mathf.PI * root * 1.5f * t) + 0.3f * Mathf.Sin(2 * Mathf.PI * root * 0.5f * t));
            var step = (int)(t / 0.25f);
            var lt = t - step * 0.25f;
            var note = root * 2f * chords[ci][pattern[step % pattern.Length]];
            var arp = 0.09f * Mathf.Sin(2 * Mathf.PI * note * t) * Mathf.Exp(-lt * 9f);
            return pad + arp;
        }

        public static void Hit() => Play("hit", 0.12f, t => Noise() * Mathf.Exp(-t * 35f), 0.35f, 0.07f);
        public static void Coin() => Play("coin", 0.3f, t => Sq(t < 0.07f ? 1320f : 1760f, t) * 0.3f * Mathf.Exp(-t * 7f), 0.5f);
        public static void Trap() => Play("trap", 0.35f, t => Mathf.Sin(2 * Mathf.PI * 90f * t) * Mathf.Exp(-t * 10f) + Noise() * 0.6f * Mathf.Exp(-t * 25f), 0.6f);
        public static void Scream() => Play("scream", 0.5f, t => ((t * (700f - 900f * t) % 1f) * 2f - 1f) * 0.35f * Mathf.Exp(-t * 3f), 0.45f, 0.3f);
        public static void Death() => Play("death", 0.4f, t => Mathf.Sin(2 * Mathf.PI * (300f - 450f * t) * t) * Mathf.Exp(-t * 5f), 0.5f);
        public static void Chime() => Play("chime", 0.7f, t => (Mathf.Sin(2 * Mathf.PI * 880f * t) + Mathf.Sin(2 * Mathf.PI * 1320f * t) * 0.6f) * 0.4f * Mathf.Exp(-t * 5f), 0.6f, 0.3f);

        public static void Fanfare() => Play("fanfare", 0.7f, t =>
        {
            float[] notes = { 523f, 659f, 784f, 1047f };
            var i = Mathf.Min(3, (int)(t / 0.13f));
            return Sq(notes[i], t) * 0.25f * Mathf.Exp(-(t - i * 0.13f) * (i == 3 ? 3f : 10f));
        }, 0.6f, 0.5f);
    }
}
