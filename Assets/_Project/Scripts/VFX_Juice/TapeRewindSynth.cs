using UnityEngine;

namespace EncoreOfShadows.Juice
{
    /// <summary>음원이 없을 때 쓰는 테이프 되감기 소리입니다. 올라가는 찍찍거림에 떨림과 잡음을 섞습니다.</summary>
    internal static class TapeRewindSynth
    {
        private const int SAMPLE_RATE = 44100;
        private const float SECONDS = 0.42f;
        private const uint NOISE_SEED = 0x9E3779B9u;

        public static AudioClip Create()
        {
            int sampleCount = Mathf.CeilToInt(SAMPLE_RATE * SECONDS);
            var samples = new float[sampleCount];
            uint noiseState = NOISE_SEED;
            float phase = 0f;
            float smoothedNoise = 0f;

            for (int i = 0; i < sampleCount; i++)
            {
                float t = i / (float)sampleCount;
                float flutter = 1f + 0.12f * Mathf.Sin(t * SECONDS * 2f * Mathf.PI * 38f);
                float frequency = Mathf.Lerp(320f, 2600f, t * t) * flutter;
                phase = Mathf.Repeat(phase + frequency / SAMPLE_RATE, 1f);

                // 빠르게 감기는 말소리처럼 들리도록 짧게 끊습니다.
                float chatter = 0.55f + 0.45f * Mathf.Sign(Mathf.Sin(t * SECONDS * 2f * Mathf.PI * 52f));
                float tone = (2f * Mathf.Abs(2f * phase - 1f) - 1f) * chatter;

                noiseState ^= noiseState << 13;
                noiseState ^= noiseState >> 17;
                noiseState ^= noiseState << 5;
                float noise = noiseState / (float)uint.MaxValue * 2f - 1f;
                smoothedNoise = Mathf.Lerp(smoothedNoise, noise, 0.35f);

                float attack = Mathf.Clamp01(t / 0.04f);
                float release = Mathf.Clamp01((1f - t) / 0.12f);
                samples[i] = (tone * 0.32f + smoothedNoise * 0.28f) * attack * release;
            }

            AudioClip clip = AudioClip.Create("SFX_TapeRewind (synth)", sampleCount, 1, SAMPLE_RATE, false);
            clip.SetData(samples, 0);
            return clip;
        }
    }
}
