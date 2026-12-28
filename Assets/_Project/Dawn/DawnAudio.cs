using System;
using System.Collections.Generic;
using UnityEngine;

namespace SpaceStationVR.Dawn
{
    // Procedural cabin sound set: no external clips needed, deterministic, works on desktop and headset.
    public static class DawnAudio
    {
        const int Rate = 44100;
        static readonly Dictionary<string, AudioClip> Cache = new Dictionary<string, AudioClip>();
        static readonly System.Random Noise = new System.Random(20261213);

        static float N() => (float)(Noise.NextDouble() * 2.0 - 1.0);

        public static AudioClip Get(string id)
        {
            if (Cache.TryGetValue(id, out var cached) && cached) return cached;
            AudioClip clip;
            switch (id)
            {
                case "relay": clip = Build(id, .34f, t =>
                {
                    float click = t < .006f ? N() * (1f - t / .006f) * .8f : 0f;
                    float body = Mathf.Sin(2f * Mathf.PI * 186f * t) * Mathf.Exp(-t * 48f) * .45f;
                    float ping = Mathf.Sin(2f * Mathf.PI * 1450f * t) * Mathf.Exp(-t * 70f) * .18f;
                    return click + body + ping + N() * .02f;
                }); break;
                case "breaker": clip = Build(id, .55f, t =>
                {
                    float thump = Mathf.Sin(2f * Mathf.PI * 68f * t) * Mathf.Exp(-t * 13f) * .75f;
                    float clack = t < .012f ? N() * (1f - t / .012f) * .5f : 0f;
                    float ring = Mathf.Sin(2f * Mathf.PI * 980f * t) * Mathf.Exp(-t * 26f) * .12f;
                    float air = N() * .015f * Mathf.Exp(-t * 8f);
                    return thump + clack + ring + air;
                }); break;
                case "ratchet": clip = Build(id, .5f, t =>
                {
                    float v = 0f;
                    for (int i = 0; i < 3; i++)
                    {
                        float d = t - i * .12f;
                        if (d < 0f || d > .05f) continue;
                        v += N() * Mathf.Exp(-d * 130f) * .45f;
                        v += Mathf.Sin(2f * Mathf.PI * 2200f * d) * Mathf.Exp(-d * 90f) * .15f;
                    }
                    return v;
                }); break;
                case "slide": clip = Build(id, .42f, t =>
                {
                    float env = Mathf.Sin(Mathf.Clamp01(t / .42f) * Mathf.PI);
                    float body = Mathf.Sin(2f * Mathf.PI * 340f * t + Mathf.Sin(t * 60f) * 2f) * .18f;
                    return N() * env * .18f + body * env;
                }); break;
                case "beep": clip = Build(id, .16f, t =>
                {
                    float env = Mathf.Min(1f, t / .01f) * Mathf.Exp(-t * 12f);
                    return Mathf.Sin(2f * Mathf.PI * 1180f * t) * env * .3f;
                }); break;
                case "servo": clip = Build(id, .7f, t =>
                {
                    float env = Mathf.Sin(Mathf.Clamp01(t / .7f) * Mathf.PI);
                    float saw = Mathf.Repeat(t * 190f, 1f) * 2f - 1f;
                    return (saw * .12f + N() * .05f) * env;
                }); break;
                case "spool": clip = Build(id, 1.7f, t =>
                {
                    float rise = Mathf.Clamp01(t / 1.5f);
                    float f = Mathf.Lerp(64f, 132f, rise);
                    float tone = Mathf.Sin(2f * Mathf.PI * f * t) * .18f + Mathf.Sin(2f * Mathf.PI * f * 2f * t) * .07f;
                    float air = N() * (.04f + rise * .1f);
                    float env = Mathf.Min(1f, t / .12f);
                    return (tone + air) * env;
                }); break;
                case "fan_loop": clip = Build(id, 2f, t =>
                {
                    float hum = Mathf.Sin(2f * Mathf.PI * 96f * t) * .1f + Mathf.Sin(2f * Mathf.PI * 192f * t) * .04f;
                    float air = N() * .05f;
                    float edge = Mathf.Min(1f, Mathf.Min(t / .08f, (2f - t) / .08f));
                    return (hum + air) * edge;
                }, true); break;
                case "success": clip = Build(id, .8f, t =>
                {
                    float a = Mathf.Sin(2f * Mathf.PI * 660f * t) * Mathf.Exp(-t * 5f) * .18f;
                    float b = t > .12f ? Mathf.Sin(2f * Mathf.PI * 990f * (t - .12f)) * Mathf.Exp(-(t - .12f) * 5f) * .18f : 0f;
                    return a + b;
                }); break;
                case "warn": clip = Build(id, .5f, t =>
                {
                    float d = Mathf.Repeat(t, .25f);
                    float env = d < .16f ? Mathf.Exp(-d * 14f) : 0f;
                    return Mathf.Sin(2f * Mathf.PI * 300f * d) * env * .25f;
                }); break;
                case "tick": clip = Build(id, .07f, t => N() * Mathf.Exp(-t * 220f) * .35f + Mathf.Sin(2f * Mathf.PI * 2400f * t) * Mathf.Exp(-t * 160f) * .1f); break;
                case "vent_shift": clip = Build(id, .22f, t =>
                {
                    float env = Mathf.Sin(Mathf.Clamp01(t / .22f) * Mathf.PI);
                    float damper = Mathf.Sin(2f * Mathf.PI * 290f * t) * Mathf.Exp(-t * 24f) * .22f;
                    float breeze = N() * .16f * env;
                    return damper + breeze;
                }); break;
                case "airflow_ok": clip = Build(id, 1.55f, t =>
                {
                    float env = Mathf.Min(1f, t / .18f) * Mathf.Min(1f, (1.55f - t) / .22f);
                    float laminar = (Mathf.Sin(2f * Mathf.PI * 138f * t) * .12f + Mathf.Sin(2f * Mathf.PI * 276f * t) * .05f);
                    return (laminar + N() * .09f) * env;
                }); break;
                case "airflow_skew": clip = Build(id, 1.55f, t =>
                {
                    float env = Mathf.Min(1f, t / .15f) * Mathf.Min(1f, (1.55f - t) / .20f);
                    float surge = .65f + .35f * Mathf.Sin(2f * Mathf.PI * 4.8f * t);
                    float duct = Mathf.Sin(2f * Mathf.PI * 98f * t) * .15f * surge;
                    return (duct + N() * .13f * surge) * env;
                }); break;
                default: clip = Build(id, .1f, t => 0f); break;
            }
            Cache[id] = clip;
            return clip;
        }

        static AudioClip Build(string id, float seconds, Func<float, float> sample, bool loop = false)
        {
            int count = Mathf.Max(16, Mathf.CeilToInt(seconds * Rate));
            var data = new float[count];
            for (int i = 0; i < count; i++) data[i] = Mathf.Clamp(sample(i / (float)Rate), -1f, 1f);
            if (loop)
            {
                int fade = Mathf.Min(count / 4, 2205);
                for (int i = 0; i < fade; i++)
                {
                    float k = i / (float)fade;
                    data[i] *= k;
                    data[count - 1 - i] *= k;
                }
            }
            var clip = AudioClip.Create("Dawn_" + id, count, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        public static AudioSource PlayAt(string id, Vector3 position, float volume = 1f, float pitch = 1f, Transform parent = null)
        {
            var clip = Get(id);
            if (!clip) return null;
            var go = new GameObject("DawnSfx_" + id);
            go.transform.SetParent(parent, true);
            go.transform.position = position;
            var source = go.AddComponent<AudioSource>();
            source.clip = clip;
            source.volume = volume;
            source.pitch = pitch;
            source.spatialBlend = .9f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = .5f;
            source.maxDistance = 16f;
            source.dopplerLevel = 0f;
            source.Play();
            UnityEngine.Object.Destroy(go, clip.length / Mathf.Max(.2f, Mathf.Abs(pitch)) + .2f);
            return source;
        }

        public static AudioSource Play2D(string id, float volume = 1f, float pitch = 1f, Transform parent = null)
        {
            var clip = Get(id);
            if (!clip) return null;
            var go = new GameObject("DawnSfx2D_" + id);
            if (parent) go.transform.SetParent(parent, false);
            var source = go.AddComponent<AudioSource>();
            source.clip = clip;
            source.volume = volume;
            source.pitch = pitch;
            source.spatialBlend = 0f;
            source.Play();
            UnityEngine.Object.Destroy(go, clip.length / Mathf.Max(.2f, Mathf.Abs(pitch)) + .2f);
            return source;
        }

        public static AudioSource Loop(string id, Transform parent, float volume, float pitch = 1f)
        {
            var clip = Get(id);
            var go = new GameObject("DawnLoop_" + id);
            go.transform.SetParent(parent, false);
            var source = go.AddComponent<AudioSource>();
            source.clip = clip;
            source.loop = true;
            source.volume = volume;
            source.pitch = pitch;
            source.spatialBlend = .55f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 1f;
            source.maxDistance = 18f;
            source.Play();
            return source;
        }
    }
}
