using System.Collections.Generic;
using UnityEngine;

namespace ShanghaiVR
{
    // Construction and first-use resource caching allocate; ticking and cached playback do not.
    public sealed class ShanghaiSpatialAudio : System.IDisposable
    {
        private const int VoiceCapacity = 12;
        private const int DelayedCapacity = 16;

        private struct DelayedCue
        {
            public AudioClip Clip;
            public Vector3 WorldPosition;
            public float SecondsLeft;
            public float Volume;
            public float PitchJitter;
        }

        private readonly GameObject _root;
        private readonly AudioSource[] _voices = new AudioSource[VoiceCapacity];
        private readonly bool[] _resumeVoices = new bool[VoiceCapacity];
        private readonly DelayedCue[] _delayed = new DelayedCue[DelayedCapacity];
        private readonly Dictionary<string, AudioClip> _clips = new Dictionary<string, AudioClip>(32);
        private AudioClip _headshotDing;
        private int _cursor;
        private bool _paused;
        private bool _disposed;

        public ShanghaiSpatialAudio()
        {
            // Keep this independent of the player and its existing AudioSource inventory.
            _root = new GameObject("Shanghai spatial audio pool");
            for (int i = 0; i < VoiceCapacity; i++)
            {
                var voiceObject = new GameObject("Shanghai spatial voice " + i);
                voiceObject.transform.SetParent(_root.transform, false);
                var voice = voiceObject.AddComponent<AudioSource>();
                voice.spatialBlend = 1f;
                voice.rolloffMode = AudioRolloffMode.Logarithmic;
                voice.minDistance = 2.5f;
                voice.maxDistance = 58f;
                voice.dopplerLevel = 0f;
                voice.playOnAwake = false;
                voice.loop = false;
                _voices[i] = voice;
            }
        }

        public void Tick(float dt, bool paused)
        {
            if (_disposed) return;
            if (_paused != paused)
            {
                _paused = paused;
                for (int i = 0; i < VoiceCapacity; i++)
                {
                    var voice = _voices[i];
                    if (voice == null) continue;
                    if (paused)
                    {
                        _resumeVoices[i] = voice.isPlaying;
                        if (_resumeVoices[i]) voice.Pause();
                    }
                    else
                    {
                        if (_resumeVoices[i]) voice.UnPause();
                        _resumeVoices[i] = false;
                    }
                }
            }

            if (_paused || !(dt > 0f) || float.IsInfinity(dt)) return;
            for (int i = 0; i < DelayedCapacity; i++)
            {
                if (_delayed[i].Clip == null) continue;
                _delayed[i].SecondsLeft -= dt;
                if (_delayed[i].SecondsLeft > 0f) continue;
                var cue = _delayed[i];
                _delayed[i] = default(DelayedCue);
                PlayClip(cue.Clip, cue.WorldPosition, cue.Volume, cue.PitchJitter);
            }
        }

        public void PlayAt(string clipName, Vector3 worldPosition, float volume = 0.85f, float pitchJitter = 0.06f)
        {
            if (_disposed) return;
            var clip = LoadClip(clipName);
            if (clip != null) PlayClip(clip, worldPosition, volume, pitchJitter);
        }

        public void PlayHeadshotDing(Vector3 worldPosition, float volume = 0.72f)
        {
            if (_disposed) return;
            if (_headshotDing == null) _headshotDing = CreateHeadshotDingClip();
            if (_headshotDing != null) PlayClip(_headshotDing, worldPosition, volume, 0.04f);
        }

        private static AudioClip CreateHeadshotDingClip()
        {
            const int sampleRate = 22050;
            int samples = (int)(sampleRate * 0.16f);
            var data = new float[samples];
            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)sampleRate;
                float env = Mathf.Exp(-t * 26f) * Mathf.Min(1f, t * 400f);
                float tone = Mathf.Sin(2f * Mathf.PI * 1480f * t) * 0.65f +
                             Mathf.Sin(2f * Mathf.PI * 2960f * t) * 0.35f;
                data[i] = tone * env * 0.55f;
            }
            var clip = AudioClip.Create("ShanghaiHeadshotDing", samples, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        public void PlayDelayedAt(string clipName, Vector3 worldPosition, float delaySeconds,
            float volume = 0.55f, float pitchJitter = 0.08f)
        {
            if (_disposed) return;
            if (!(delaySeconds > 0f))
            {
                PlayAt(clipName, worldPosition, volume, pitchJitter);
                return;
            }
            if (float.IsInfinity(delaySeconds)) return;

            for (int i = 0; i < DelayedCapacity; i++)
            {
                if (_delayed[i].Clip != null) continue;
                // Resolve now, never from Tick: even the first resource load stays out of the tick loop.
                var clip = LoadClip(clipName);
                if (clip == null) return;
                _delayed[i] = new DelayedCue
                {
                    Clip = clip,
                    WorldPosition = worldPosition,
                    SecondsLeft = delaySeconds,
                    Volume = volume,
                    PitchJitter = pitchJitter
                };
                return;
            }
            // Saturation drops the new cue rather than growing or cancelling scheduled sounds.
        }

        private AudioClip LoadClip(string clipName)
        {
            if (string.IsNullOrEmpty(clipName)) return null;
            AudioClip clip;
            if (!_clips.TryGetValue(clipName, out clip))
            {
                clip = Resources.Load<AudioClip>("ShanghaiVR/Audio/" + clipName);
                _clips.Add(clipName, clip); // Cache missing assets too, so repeated misses are cheap.
            }
            return clip;
        }

        private void PlayClip(AudioClip clip, Vector3 worldPosition, float volume, float pitchJitter)
        {
            // Prefer a free voice; only steal in round-robin order when all 12 are occupied.
            int index = _cursor;
            for (int i = 0; i < VoiceCapacity; i++)
            {
                int candidate = (_cursor + i) % VoiceCapacity;
                var available = _voices[candidate];
                if (available != null && !available.isPlaying && !_resumeVoices[candidate])
                {
                    index = candidate;
                    break;
                }
            }

            var voice = _voices[index];
            if (voice == null) return;
            voice.Stop();
            voice.transform.position = worldPosition;
            voice.clip = clip;
            voice.volume = Mathf.Clamp01(volume);
            voice.pitch = Mathf.Clamp(1f + (((_cursor * 37) % 11) - 5) * 0.2f * pitchJitter, 0.1f, 3f);
            _cursor = (index + 1) % VoiceCapacity; // Bounded even during very long sessions.
            voice.Play();
            _resumeVoices[index] = _paused;
            if (_paused) voice.Pause();
        }

        public void StopAll()
        {
            if (_disposed) return;
            for (int i = 0; i < VoiceCapacity; i++)
            {
                var voice = _voices[i];
                if (voice != null)
                {
                    voice.Stop();
                    voice.clip = null;
                }
                _resumeVoices[i] = false;
            }
            for (int i = 0; i < DelayedCapacity; i++) _delayed[i] = default(DelayedCue);
            _cursor = 0;
        }

        public void Dispose()
        {
            if (_disposed) return;
            StopAll();
            _disposed = true;
            _clips.Clear(); // Resources owns these clips; never destroy them here.
            if (_headshotDing != null) { Object.Destroy(_headshotDing); _headshotDing = null; }
            Object.Destroy(_root);
        }
    }
}
