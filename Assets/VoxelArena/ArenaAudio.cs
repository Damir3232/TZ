using System;
using UnityEngine;

namespace VoxelArena
{
    internal sealed class ArenaAudio : IDisposable
    {
        internal enum Cue { Tap, Cut, Hurt, Fall, Spawn, PowerUp, Coin, Victory, Defeat }

        private const int SampleRate = 24000;
        private readonly AudioSource source;
        private readonly AudioClip[] clips;

        internal ArenaAudio(AudioSource source)
        {
            this.source = source;
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            clips = new AudioClip[]
            {
                Sweep("Tap", 0.075f, 520f, 680f, 0.04f),
                Sweep("Laser cut", 0.23f, 430f, 72f, 0.67f),
                Sweep("Armor hit", 0.17f, 192f, 57f, 0.46f),
                Sweep("Fall", 0.28f, 295f, 75f, 0.12f),
                Sweep("Buff appears", 0.23f, 320f, 760f, 0.10f),
                Melody("Buff collected", 0.064f, 440f, 554.37f, 659.25f, 880f),
                Sweep("Coin lands", 0.12f, 1150f, 1640f, 0.02f),
                Melody("Victory", 0.12f, 523.25f, 659.25f, 783.99f, 1046.5f),
                Melody("Defeat", 0.14f, 440f, 349.23f, 261.63f)
            };
        }

        internal void Play(Cue cue, float volume) => source.PlayOneShot(clips[(int)cue], volume);

        private static AudioClip Sweep(string name, float duration, float startHz, float endHz, float grit)
        {
            var samples = new float[Mathf.CeilToInt(duration * SampleRate)];
            var random = new System.Random(43);
            float phase = 0f;
            float previousNoise = 0f;
            for (int i = 0; i < samples.Length; i++)
            {
                float t = i / (float)(samples.Length - 1);
                phase += Mathf.Lerp(startHz, endHz, Mathf.Sqrt(t)) * (2f * Mathf.PI / SampleRate);
                float noise = (float)random.NextDouble() * 2f - 1f;
                float transient = (noise - previousNoise * 0.62f) * Mathf.Exp(-8f * t);
                previousNoise = noise;
                float tone = Mathf.Sin(phase) + 0.27f * Mathf.Sin(phase * 2.7f);
                float envelope = Mathf.Min(1f, t * 38f) * (1f - t) * (1f - t);
                samples[i] = (tone * 0.56f + transient * grit * 0.52f) * envelope;
            }
            return MakeClip(name, samples);
        }

        private static AudioClip Melody(string name, float spacing, params float[] notes)
        {
            const float tail = 0.28f;
            var samples = new float[Mathf.CeilToInt(((notes.Length - 1) * spacing + tail) * SampleRate)];
            for (int note = 0; note < notes.Length; note++)
            {
                int start = Mathf.RoundToInt(note * spacing * SampleRate);
                for (int i = start; i < samples.Length; i++)
                {
                    float time = (i - start) / (float)SampleRate;
                    if (time >= tail)
                        break;

                    float phase = time * notes[note] * 2f * Mathf.PI;
                    float decay = 1f - time / tail;
                    float envelope = Mathf.Min(1f, time * 150f) * decay * decay;
                    samples[i] += (Mathf.Sin(phase) + 0.21f * Mathf.Sin(phase * 2f)) * envelope * 0.38f;
                }
            }
            return MakeClip(name, samples);
        }

        private static AudioClip MakeClip(string name, float[] samples)
        {
            var clip = AudioClip.Create(name, samples.Length, 1, SampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        public void Dispose()
        {
            foreach (AudioClip clip in clips)
                UnityEngine.Object.Destroy(clip);
        }
    }
}
