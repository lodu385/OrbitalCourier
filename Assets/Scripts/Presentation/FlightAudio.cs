using System;
using UnityEngine;

namespace OrbitalCourier
{
    public sealed class FlightAudio : IDisposable
    {
        private readonly AudioSource source;
        private readonly AudioSource music;
        private readonly AudioClip pickup, impact, menuHighlight, menuConfirm;
        private MissionPhase musicPhase = MissionPhase.Ready;
        private double nextImpact;

        public FlightAudio(GameObject owner)
        {
            source = owner.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0; // Звук удара по корпусу слышен одинаково при любом положении головы
            source.dopplerLevel = 0;
            source.volume = 1;
            pickup = CreateTone("Cargo signal", .18f, 740, 990);
            menuHighlight = CreateTone("Menu highlight", .055f, 580, 710);
            menuConfirm = CreateTone("Menu confirm", .11f, 780, 1130);
            impact = Resources.Load<AudioClip>("Audio/HullImpact");
            music = owner.AddComponent<AudioSource>();
            music.playOnAwake = false;
            music.clip = Resources.Load<AudioClip>("Audio/SpaceEcho");
            music.loop = true;
            music.spatialBlend = 0;
            music.volume = .36f;
        }

        public void UpdateMusic(MissionPhase phase)
        {
            if (phase == musicPhase) return;
            if (phase == MissionPhase.Flying)
            {
                if (musicPhase == MissionPhase.Paused) music.UnPause();
                else music.Play();
            }
            else if (phase == MissionPhase.Paused) music.Pause();
            else music.Stop();
            musicPhase = phase;
        }

        public void MenuHighlight() => source.PlayOneShot(menuHighlight, .16f);

        public void MenuConfirm() => source.PlayOneShot(menuConfirm, .24f);

        public void Pickup() => source.PlayOneShot(pickup, .2f);

        public void Impact()
        {
            double now = Time.realtimeSinceStartupAsDouble;
            if (now < nextImpact) return; // Несколько одновременных столкновений звучат как один удар
            nextImpact = now + .12;
            source.PlayOneShot(impact, .65f);
            Debug.Log("IMPACT_AUDIO_PLAY");
        }

        private static AudioClip CreateTone(string name, float duration, float startFrequency, float endFrequency)
        {
            const int rate = 22050;
            var samples = new float[(int)(rate * duration)];
            float phase = 0;
            for (int i = 0; i < samples.Length; i++)
            {
                float t = (float)i / samples.Length;
                phase += 2 * Mathf.PI * Mathf.Lerp(startFrequency, endFrequency, t) / rate;
                samples[i] = Mathf.Sin(phase) * Mathf.Sin(t * Mathf.PI) * .4f;
            }
            var clip = AudioClip.Create(name, samples.Length, 1, rate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        public void Dispose()
        {
            if (music != null) { music.Stop(); UnityEngine.Object.Destroy(music); }
            if (source != null) { source.Stop(); UnityEngine.Object.Destroy(source); }
            if (menuHighlight != null) UnityEngine.Object.Destroy(menuHighlight);
            if (menuConfirm != null) UnityEngine.Object.Destroy(menuConfirm);
            if (pickup != null) UnityEngine.Object.Destroy(pickup);
        }
    }
}
