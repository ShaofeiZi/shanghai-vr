using System;
using UnityEngine;

namespace ShanghaiVR
{
    /// <summary>Original, offline scene beds and short material/event cues. No speech or sampled music.</summary>
    public sealed class ShanghaiStoryAudio : IDisposable
    {
        public enum Cue { Chapter, Arrival, Telegraph, Rescue, Supply, Complete, Ending, Truck, Motorbike, Boat, Bell, MetalDoor, Drop }
        private enum Bed { Street, Water, Interior, Bridge, Courtyard, Lab, Ride }
        private const int SampleRate = 22050;
        private const float LoopSeconds = 8f;
        private readonly GameObject _root;
        private readonly AudioSource[] _beds = new AudioSource[2];
        private readonly AudioSource _cue, _detail;
        private readonly AudioClip[] _loops, _cues;
        private int _current;
        private Bed _kind;
        private bool _entered, _paused;

        public ShanghaiStoryAudio(Transform owner)
        {
            _root = new GameObject("Original Shanghai Soundscape");
            _root.transform.SetParent(owner, false);
            _beds[0] = Source("Scene Bed A", true, 0.65f);
            _beds[1] = Source("Scene Bed B", true, 0.65f);
            _cue = Source("Story Cue", false, 0.2f);
            _detail = Source("Scene Arrival", false, 1f);
            _cue.volume = 0.28f;
            _detail.volume = 0.23f;
            _loops = new AudioClip[Enum.GetValues(typeof(Bed)).Length];
            _cues = new AudioClip[Enum.GetValues(typeof(Cue)).Length];
            for (int i = 0; i < _loops.Length; i++)
                _loops[i] = Clip("Original Scene " + (Bed)i, MakeBed((Bed)i));
            for (int i = 0; i < _cues.Length; i++)
                _cues[i] = Clip("Original Event " + (Cue)i, MakeCue((Cue)i));
        }

        private AudioSource Source(string name, bool loop, float spatial)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_root.transform, false);
            var source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = loop;
            source.spatialBlend = spatial;
            source.rolloffMode = AudioRolloffMode.Logarithmic;
            source.minDistance = 9f;
            source.maxDistance = 45f;
            source.dopplerLevel = 0;
            source.volume = 0;
            source.priority = loop ? 220 : 150;
            return source;
        }

        public void EnterRoute(int stage, int route, Vector3 listener)
        {
            Bed next = SceneBed(stage, route);
            if (!_entered || next != _kind || !_beds[_current].isPlaying && !_paused)
            {
                _current = 1 - _current;
                _beds[_current].Stop();
                _beds[_current].clip = _loops[(int)next];
                _beds[_current].volume = 0;
                _beds[_current].Play();
                if (_paused) _beds[_current].Pause();
                _kind = next;
            }
            _entered = true;
            _beds[_current].transform.position = listener + new Vector3(-7, 2, 5);
            _cue.transform.position = listener + new Vector3(-2, 0, 2);
            _detail.transform.position = listener + new Vector3(7, 0, 7);
            _detail.Stop();
            PlayCue(route == 0 && (stage == 0 || GameSimulation.Stages[stage].Chapter !=
                GameSimulation.Stages[stage - 1].Chapter) ? Cue.Chapter : Cue.Arrival);
            var features = CampaignRoute.Get(stage, route).Features;
            if ((features & RouteFeature.CarRide) != 0) return;
            if ((features & RouteFeature.Boat) != 0) PlayOn(_detail, Cue.Boat);
            else if ((features & RouteFeature.Truck) != 0) PlayOn(_detail, Cue.Truck);
            else if ((features & RouteFeature.Motorbike) != 0) PlayOn(_detail, Cue.Motorbike);
            else if ((features & RouteFeature.Vault) != 0) PlayOn(_detail, Cue.MetalDoor);
            else if (stage == 7 && route == 0) PlayOn(_detail, Cue.Bell);
            else if ((features & RouteFeature.Drop) != 0) PlayOn(_detail, Cue.Drop);
        }

        private static Bed SceneBed(int stage, int route)
        {
            var flags = CampaignRoute.Get(stage, route).Features;
            if ((flags & RouteFeature.CarRide) != 0) return Bed.Ride;
            if ((flags & RouteFeature.Lab) != 0) return Bed.Lab;
            if ((flags & RouteFeature.Vault) != 0 || stage == 2 || stage == 7 && route == 2) return Bed.Interior;
            if ((flags & RouteFeature.Boat) != 0 || stage == 3 || stage == 8 && route == 0) return Bed.Water;
            if (stage == 8) return Bed.Bridge;
            if (stage == 10 || stage == 15) return Bed.Courtyard;
            return Bed.Street;
        }

        public void PlayCue(Cue cue)
        {
            if (cue == Cue.Ending) _detail.Stop();
            PlayOn(_cue, cue);
        }

        private void PlayOn(AudioSource source, Cue cue)
        {
            // One voice per role: repeated notices cannot create an unbounded one-shot pile-up.
            source.Stop();
            source.clip = _cues[(int)cue];
            source.Play();
            if (_paused) source.Pause();
        }

        public void Tick(bool suspended, bool active, bool combat, float deltaTime)
        {
            SetPaused(suspended);
            if (_paused) return;
            for (int i = 0; i < _beds.Length; i++)
            {
                float target = active && _entered && i == _current ? (combat ? 0.07f : 0.22f) : 0;
                _beds[i].volume = Mathf.MoveTowards(_beds[i].volume, target, deltaTime * 0.24f);
            }
            _detail.volume = Mathf.MoveTowards(_detail.volume, combat ? 0.08f : 0.23f, deltaTime);
            _cue.volume = Mathf.MoveTowards(_cue.volume, combat ? 0.16f : 0.28f, deltaTime);
        }

        public void SetPaused(bool paused)
        {
            if (_paused == paused) return;
            _paused = paused;
            foreach (var source in _beds) Pause(source, paused);
            Pause(_cue, paused);
            Pause(_detail, paused);
        }

        private static void Pause(AudioSource source, bool paused)
        {
            if (paused) source.Pause();
            else source.UnPause();
        }

        private static AudioClip Clip(string name, float[] samples)
        {
            var clip = AudioClip.Create(name, samples.Length, 1, SampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private static float Tone(float hz, float time) => Mathf.Sin(2 * Mathf.PI * hz * time);

        private static float Strike(float time, float start, float decay)
        {
            float age = time - start;
            return age < 0 ? 0 : (1 - Mathf.Exp(-age * 500)) * Mathf.Exp(-age * decay);
        }

        private static float Engine(float time, float low, float rpm)
        {
            float beat = 0.65f + 0.35f * Tone(rpm * 0.5f, time);
            return (Tone(rpm, time) * 0.18f + Tone(rpm * 2, time) * 0.07f +
                Tone(rpm * 3, time) * 0.025f + low * 1.3f) * beat;
        }

        private static float[] MakeBed(Bed bed)
        {
            int count = (int)(SampleRate * LoopSeconds), blend = SampleRate / 2;
            var raw = new float[count + blend];
            var random = new System.Random(193700 + (int)bed);
            float low = 0, mid = 0, previous = 0, dc = 0;
            for (int i = 0; i < raw.Length; i++)
            {
                float t = i / (float)SampleRate;
                float noise = (float)random.NextDouble() * 2 - 1;
                low += 0.014f * (noise - low);
                mid += 0.12f * (noise - mid);
                float gust = 0.6f + 0.23f * Tone(0.23f, t) + 0.12f * Tone(0.71f, t);
                float sample;
                switch (bed)
                {
                    case Bed.Water:
                        sample = low * 2.8f * gust + mid * 0.16f * (1 + Tone(0.7f, t)) +
                            Tone(193, t) * Strike(t % 3.1f, 0.2f, 8) * 0.055f;
                        break;
                    case Bed.Interior:
                        sample = low * 0.7f + Tone(178, t) * Strike(t % 2.3f, 0.2f, 24) * 0.055f +
                            Tone(283, t) * Strike(t % 2.3f, 0.44f, 18) * 0.025f;
                        break;
                    case Bed.Bridge:
                        sample = low * 3.3f * gust + mid * 0.14f +
                            (Tone(312, t) + Tone(739, t) * 0.4f) * Strike(t % 4.1f, 0.3f, 6) * 0.055f;
                        break;
                    case Bed.Courtyard:
                        sample = low * 1.5f * gust + mid * 0.28f * Mathf.Max(0, Tone(0.35f, t)) +
                            Tone(465, t) * Strike(t % 3.7f, 0.6f, 11) * 0.025f;
                        break;
                    case Bed.Lab:
                        float bubble = t % 0.73f;
                        sample = low * 0.9f + Tone(88, t) * 0.028f +
                            Tone(570 - bubble * 380, bubble) * Strike(bubble, 0.08f, 28) * 0.14f +
                            Tone(1180, t) * Strike(t % 3.1f, 0.45f, 7) * 0.028f;
                        break;
                    case Bed.Ride:
                        sample = Engine(t, low, 43) + mid * 0.14f +
                            low * Strike(t % 0.81f, 0.1f, 22) * 0.5f;
                        break;
                    default:
                        sample = low * 2.2f * gust + mid * Strike(t % 3.4f, 0.2f, 3) * 0.13f +
                            Tone(121, t) * Strike(t % 3.4f, 0.28f, 11) * 0.025f;
                        break;
                }
                dc = sample - previous + 0.995f * dc;
                previous = sample;
                raw[i] = Mathf.Clamp(dc, -0.65f, 0.65f);
            }
            // Crossfade the same noise/filter history across the loop boundary, avoiding clicks.
            var samples = new float[count];
            for (int i = 0; i < count; i++)
            {
                int tail = i - (count - blend);
                samples[i] = tail < 0 ? raw[i + blend] :
                    Mathf.Lerp(raw[i + blend], raw[tail], tail / (float)(blend - 1));
            }
            return samples;
        }

        private static float[] MakeCue(Cue cue)
        {
            float duration = cue == Cue.Ending ? 4.8f : cue == Cue.Boat ? 4.2f :
                cue == Cue.Truck || cue == Cue.Motorbike ? 3.2f : cue == Cue.Bell ? 3.8f : 2.2f;
            var samples = new float[Mathf.CeilToInt(SampleRate * duration)];
            var random = new System.Random(200300 + (int)cue);
            float low = 0, previous = 0, dc = 0;
            for (int i = 0; i < samples.Length; i++)
            {
                float t = i / (float)SampleRate;
                float noise = (float)random.NextDouble() * 2 - 1;
                low += 0.08f * (noise - low);
                float sample = 0;
                switch (cue)
                {
                    case Cue.Truck:
                    case Cue.Motorbike:
                    case Cue.Boat:
                        float pass = Mathf.Sin(Mathf.PI * t / duration);
                        sample = Engine(t, low, cue == Cue.Truck ? 38 : cue == Cue.Motorbike ? 64 : 27) * pass * pass;
                        if (cue == Cue.Boat) sample += low * pass * 0.5f;
                        else sample += noise * Strike(t, duration - 0.65f, 8) * 0.05f;
                        break;
                    case Cue.Telegraph:
                        // Invented rhythm, not a claimed transcription of the original telegram.
                        for (int tap = 0; tap < 9; tap++)
                        {
                            float start = tap * 0.17f + (tap / 3) * 0.12f;
                            sample += (noise * 0.15f + Tone(1420, t) * 0.16f) * Strike(t, start, 90);
                        }
                        break;
                    case Cue.Bell:
                        sample = (Tone(294, t) * 0.25f + Tone(588, t) * 0.12f + Tone(811, t) * 0.06f) * Strike(t, 0, 1.5f);
                        break;
                    case Cue.MetalDoor:
                        sample = (low * 0.8f + Tone(143, t) * 0.18f + Tone(327, t) * 0.11f) * Strike(t, 0.2f, 6) +
                            low * Strike(t, 0.03f, 2) * 0.3f;
                        break;
                    case Cue.Supply:
                    case Cue.Drop:
                    case Cue.Arrival:
                        float delay = cue == Cue.Drop ? 0.42f : 0.23f;
                        sample = (low * 0.6f + Tone(cue == Cue.Supply ? 520 : 137, t) * 0.16f) *
                            (Strike(t, 0.02f, 22) + Strike(t, delay, 26) * 0.6f);
                        break;
                    default:
                        // A short newly composed three-note reed-like phrase, not an original-game theme.
                        float spacing = cue == Cue.Ending ? 0.65f : cue == Cue.Rescue ? 0.25f : 0.32f;
                        for (int note = 0; note < 3; note++)
                        {
                            float age = t - note * spacing;
                            if (age < 0) continue;
                            float hz = note == 0 ? 196 : note == 1 ? 261.63f :
                                cue == Cue.Ending ? 294 : cue == Cue.Rescue ? 392 : 329.63f;
                            float envelope = Strike(age, 0, cue == Cue.Ending ? 2 : 4) * Mathf.Clamp01(age / 0.075f);
                            sample += (Tone(hz, age) * 0.19f + Tone(hz * 2, age) * 0.035f +
                                Tone(hz * 3, age) * 0.012f) * envelope;
                        }
                        if (cue == Cue.Chapter) sample += low * Strike(t, 0, 9) * 0.5f;
                        break;
                }
                dc = sample - previous + 0.995f * dc;
                previous = sample;
                float fade = Mathf.Clamp01(t / 0.012f) * Mathf.Clamp01((duration - t) / 0.15f);
                samples[i] = Mathf.Clamp(dc * fade, -0.65f, 0.65f);
            }
            return samples;
        }

        public void Dispose()
        {
            foreach (var source in _beds) if (source != null) source.Stop();
            if (_cue != null) _cue.Stop();
            if (_detail != null) _detail.Stop();
            foreach (var clip in _loops) if (clip != null) UnityEngine.Object.Destroy(clip);
            foreach (var clip in _cues) if (clip != null) UnityEngine.Object.Destroy(clip);
            UnityEngine.Object.Destroy(_root);
        }
    }
}
