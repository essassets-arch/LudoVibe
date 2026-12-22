using System;
using System.Collections.Generic;
using UnityEngine;

namespace LudoVibe
{
    public enum MusicTrack
    {
        Lobby,
        Gameplay
    }

    public enum MusicStyle
    {
        RoyalFiesta = 0,
        FestiveRhythm = 1,
        VelvetLounge = 2
    }

    public enum SfxId
    {
        Click,
        Dice,
        Step,
        Capture,
        Safe,
        Coin,
        Ladder,
        Snake,
        Tick,
        Win,
        Six,
        FinishToken,
        Invalid,
        TurnStart,
        TimerWarn,
        Forfeit,
        ModalOpen,
        ModalClose,
        Emoji,
        Equip
    }

    /// <summary>
    /// Self-contained procedural PCM music &amp; polyphonic SFX engine (zero external asset dependencies).
    /// Supports dual-source crossfading Lobby/Gameplay soundtracks, pause mellowing, stinger ducking,
    /// and a 6-voice SFX pool so overlapping sounds retain independent pitch.
    /// </summary>
    public sealed class SfxManager : MonoBehaviour
    {
        public static SfxManager Instance { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => Instance = null;

        [SerializeField] private float sfxGain = 0.85f;
        [SerializeField] private float musicGain = 0.55f;
        [SerializeField] private bool soundEnabled = true;

        private const int SampleRate = 44100;
        private const int SfxPoolSize = 6;
        private const float MusicMasterScale = 0.44f;
        private const float MusicCrossfadeSeconds = 0.65f;

        private readonly AudioSource[] _sfxPool = new AudioSource[SfxPoolSize];
        private int _sfxCursor;
        private AudioSource _sfxSource;
        private AudioSource _musicSourceA;
        private AudioSource _musicSourceB;
        private bool _usingSourceA = true;
        private float _crossfadeT = 1f; // 1 = fully faded onto active source

        private float _pauseScale = 1f;
        private float _pauseTarget = 1f;
        private float _duckScale = 1f;
        private float _duckHoldTimer;

        private MusicTrack _currentTrack = MusicTrack.Lobby;
        private MusicStyle _currentStyle = MusicStyle.RoyalFiesta;
        private readonly Dictionary<SfxId, AudioClip> _clips = new Dictionary<SfxId, AudioClip>();
        private readonly Dictionary<MusicTrack, AudioClip> _musicClips = new Dictionary<MusicTrack, AudioClip>();
        private readonly List<AudioClip> _retiredMusicClips = new List<AudioClip>();
        private readonly Dictionary<SfxId, float> _lastPlayedTime = new Dictionary<SfxId, float>();

        public float SfxGain => sfxGain;
        public float MusicGain => musicGain;
        public bool SoundEnabled => soundEnabled;
        public MusicTrack CurrentMusicTrack => _currentTrack;
        public MusicStyle CurrentMusicStyle => _currentStyle;
        public AudioSource SfxAudioSource => _sfxSource;
        public AudioSource AmbientAudioSource => _usingSourceA ? _musicSourceA : _musicSourceB;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            for (int i = 0; i < SfxPoolSize; i++)
            {
                var src = gameObject.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.spatialBlend = 0f;
                src.priority = 128;
                _sfxPool[i] = src;
            }
            _sfxSource = _sfxPool[0];

            _musicSourceA = CreateMusicSource(true);
            _musicSourceB = CreateMusicSource(false);

            BuildAllClips();
            BuildMusicTracks();
            SetMusicTrack(MusicTrack.Lobby, immediate: true);
        }

        private AudioSource CreateMusicSource(bool primary)
        {
            var src = gameObject.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.loop = true;
            src.spatialBlend = 0f;
            src.priority = primary ? 32 : 48;
            src.volume = 0f;
            return src;
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            if (dt <= 0f) return;

            if (_crossfadeT < 1f)
                _crossfadeT = Mathf.MoveTowards(_crossfadeT, 1f, dt / MusicCrossfadeSeconds);

            if (!Mathf.Approximately(_pauseScale, _pauseTarget))
                _pauseScale = Mathf.MoveTowards(_pauseScale, _pauseTarget, dt * 3.5f);

            if (_duckHoldTimer > 0f)
            {
                _duckHoldTimer = Mathf.Max(0f, _duckHoldTimer - dt);
            }
            else if (_duckScale < 1f)
            {
                _duckScale = Mathf.MoveTowards(_duckScale, 1f, dt * 1.15f);
            }

            UpdateMusicVolumes();
        }

        public void ApplySettings(bool enabled, float musicVol, float sfxVol)
        {
            soundEnabled = enabled;
            musicGain = Mathf.Clamp01(musicVol);
            sfxGain = Mathf.Clamp01(sfxVol);
            UpdateMusicVolumes();
        }

        public void SetPausedMellow(bool paused)
        {
            _pauseTarget = paused ? 0.42f : 1f;
            UpdateMusicVolumes();
        }

        public void SetMusicStyle(MusicStyle style, bool immediate = false)
        {
            if (_musicSourceA == null || _musicSourceB == null)
            {
                _currentStyle = style;
                return;
            }
            if (_currentStyle == style && _musicClips.Count == 2) return;
            _currentStyle = style;

            // Retire old clips safely (destroyed once outgoing crossfade completes so playback never cuts abruptly)
            foreach (var oldClip in _musicClips.Values)
            {
                if (oldClip != null) _retiredMusicClips.Add(oldClip);
            }
            _musicClips.Clear();
            BuildMusicTracks();

            if (!_musicClips.TryGetValue(_currentTrack, out var newClip) || newClip == null) return;
            var active = AmbientAudioSource;
            if (immediate || active == null || !active.isPlaying)
            {
                _usingSourceA = true;
                _musicSourceB.Stop();
                _musicSourceB.clip = null;
                _musicSourceB.volume = 0f;
                _musicSourceA.clip = newClip;
                _musicSourceA.time = 0f;
                _musicSourceA.Play();
                _crossfadeT = 1f;
                UpdateMusicVolumes();
                CleanupRetiredMusicClips();
                return;
            }

            _usingSourceA = !_usingSourceA;
            var incoming = _usingSourceA ? _musicSourceA : _musicSourceB;
            incoming.clip = newClip;
            incoming.time = 0f;
            incoming.volume = 0f;
            incoming.Play();
            _crossfadeT = 0f;
            UpdateMusicVolumes();
        }

        private void CleanupRetiredMusicClips()
        {
            if (_retiredMusicClips.Count == 0) return;
            for (int i = _retiredMusicClips.Count - 1; i >= 0; i--)
            {
                var c = _retiredMusicClips[i];
                if (c == null) { _retiredMusicClips.RemoveAt(i); continue; }
                bool inUse = (_musicSourceA != null && _musicSourceA.clip == c && _musicSourceA.isPlaying) ||
                             (_musicSourceB != null && _musicSourceB.clip == c && _musicSourceB.isPlaying);
                if (!inUse)
                {
                    if (_musicSourceA != null && _musicSourceA.clip == c) _musicSourceA.clip = null;
                    if (_musicSourceB != null && _musicSourceB.clip == c) _musicSourceB.clip = null;
                    Destroy(c);
                    _retiredMusicClips.RemoveAt(i);
                }
            }
        }

        public void SetMusicTrack(MusicTrack track, bool immediate = false)
        {
            if (!_musicClips.TryGetValue(track, out var clip) || clip == null) return;

            var active = AmbientAudioSource;
            if (_currentTrack == track && active != null && active.clip == clip && active.isPlaying)
            {
                if (immediate) _crossfadeT = 1f;
                UpdateMusicVolumes();
                return;
            }

            _currentTrack = track;

            if (immediate || active == null || !active.isPlaying)
            {
                _usingSourceA = true;
                _musicSourceB.Stop();
                _musicSourceB.volume = 0f;
                _musicSourceA.clip = clip;
                _musicSourceA.time = 0f;
                _musicSourceA.Play();
                _crossfadeT = 1f;
                UpdateMusicVolumes();
                return;
            }

            // Crossfade smoothly to the alternate music source
            _usingSourceA = !_usingSourceA;
            var incoming = _usingSourceA ? _musicSourceA : _musicSourceB;
            incoming.clip = clip;
            incoming.time = 0f;
            incoming.volume = 0f;
            incoming.Play();
            _crossfadeT = 0f;
            UpdateMusicVolumes();
        }

        public void Play(SfxId id, float pitchJitter = 0.05f)
        {
            if (!soundEnabled || _sfxPool[0] == null) return;
            if (!_clips.TryGetValue(id, out var clip) || clip == null) return;

            float now = Time.unscaledTime;
            float minGap = (id == SfxId.Tick || id == SfxId.Step || id == SfxId.TimerWarn) ? 0.015f : 0.025f;
            if (_lastPlayedTime.TryGetValue(id, out float prev) && (now - prev) < minGap)
                return;
            _lastPlayedTime[id] = now;

            var src = AcquireVoice();
            if (src == null) return;
            float jitter = pitchJitter > 0f ? UnityEngine.Random.Range(-pitchJitter, pitchJitter) : 0f;
            src.pitch = Mathf.Clamp(1f + jitter, 0.7f, 1.4f);
            src.PlayOneShot(clip, sfxGain);

            // Briefly duck music for big celebratory or dramatic gameplay stingers
            if (id == SfxId.Win) TriggerMusicDuck(0.24f, 0.85f);
            else if (id == SfxId.FinishToken || id == SfxId.Capture || id == SfxId.Ladder || id == SfxId.Snake || id == SfxId.Forfeit)
                TriggerMusicDuck(0.48f, 0.25f);
        }

        public AudioClip GetClip(SfxId id) => _clips.TryGetValue(id, out var c) ? c : null;
        public AudioClip GetMusicClip(MusicTrack track) => _musicClips.TryGetValue(track, out var c) ? c : null;

        private AudioSource AcquireVoice()
        {
            for (int i = 0; i < SfxPoolSize; i++)
            {
                int idx = (_sfxCursor + i) % SfxPoolSize;
                if (_sfxPool[idx] != null && !_sfxPool[idx].isPlaying)
                {
                    _sfxCursor = (idx + 1) % SfxPoolSize;
                    return _sfxPool[idx];
                }
            }
            var fallback = _sfxPool[_sfxCursor];
            _sfxCursor = (_sfxCursor + 1) % SfxPoolSize;
            return fallback;
        }

        private void TriggerMusicDuck(float duckTarget, float holdSeconds)
        {
            _duckScale = Mathf.Min(_duckScale, Mathf.Clamp(duckTarget, 0.1f, 1f));
            _duckHoldTimer = Mathf.Max(_duckHoldTimer, holdSeconds);
            UpdateMusicVolumes();
        }

        private void UpdateMusicVolumes()
        {
            float baseVol = soundEnabled ? musicGain * MusicMasterScale * _pauseScale * _duckScale : 0f;
            var active = _usingSourceA ? _musicSourceA : _musicSourceB;
            var outgoing = _usingSourceA ? _musicSourceB : _musicSourceA;

            if (active != null)
            {
                float inW = Mathf.Sin(_crossfadeT * Mathf.PI * 0.5f);
                active.volume = baseVol * inW;
            }
            if (outgoing != null)
            {
                if (_crossfadeT >= 1f)
                {
                    outgoing.volume = 0f;
                    if (outgoing.isPlaying) outgoing.Stop();
                    CleanupRetiredMusicClips();
                }
                else
                {
                    float outW = Mathf.Cos(_crossfadeT * Mathf.PI * 0.5f);
                    outgoing.volume = baseVol * outW;
                }
            }
        }

        private void BuildMusicTracks()
        {
            switch (_currentStyle)
            {
                case MusicStyle.FestiveRhythm:
                    _musicClips[MusicTrack.Lobby] = GenerateFestiveLobbyTheme();
                    _musicClips[MusicTrack.Gameplay] = GenerateFestiveGameplayTheme();
                    break;
                case MusicStyle.VelvetLounge:
                    _musicClips[MusicTrack.Lobby] = GenerateLoungeLobbyTheme();
                    _musicClips[MusicTrack.Gameplay] = GenerateLoungeGameplayTheme();
                    break;
                default:
                    _musicClips[MusicTrack.Lobby] = GenerateRoyalFiestaLobbyTheme();
                    _musicClips[MusicTrack.Gameplay] = GenerateRoyalFiestaGameplayTheme();
                    break;
            }
        }

        private void BuildAllClips()
        {
            _clips[SfxId.Click]       = GenerateClick();
            _clips[SfxId.Dice]        = GenerateDiceRattle();
            _clips[SfxId.Step]        = GenerateStepHop();
            _clips[SfxId.Capture]     = GenerateCapture();
            _clips[SfxId.Safe]        = GenerateSafeChime();
            _clips[SfxId.Coin]        = GenerateCoinChime();
            _clips[SfxId.Ladder]      = GenerateLadderRun();
            _clips[SfxId.Snake]       = GenerateSnakeSlide();
            _clips[SfxId.Tick]        = GenerateDiceTick();
            _clips[SfxId.Win]         = GenerateWinFanfare();
            _clips[SfxId.Six]         = GenerateSixSparkle();
            _clips[SfxId.FinishToken] = GenerateFinishToken();
            _clips[SfxId.Invalid]     = GenerateInvalidKnock();
            _clips[SfxId.TurnStart]   = GenerateTurnStart();
            _clips[SfxId.TimerWarn]   = GenerateTimerWarn();
            _clips[SfxId.Forfeit]     = GenerateForfeit();
            _clips[SfxId.ModalOpen]   = GenerateModalPop(true);
            _clips[SfxId.ModalClose]  = GenerateModalPop(false);
            _clips[SfxId.Emoji]       = GenerateEmojiPop();
            _clips[SfxId.Equip]       = GenerateEquipSnap();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            foreach (var clip in _clips.Values)
            {
                if (clip != null) Destroy(clip);
            }
            _clips.Clear();
            foreach (var clip in _musicClips.Values)
            {
                if (clip != null) Destroy(clip);
            }
            _musicClips.Clear();
            foreach (var clip in _retiredMusicClips)
            {
                if (clip != null) Destroy(clip);
            }
            _retiredMusicClips.Clear();
        }

        // ==================== SYNTHESIS HELPERS ====================

        private static float MidiToFreq(int midi) => 440f * Mathf.Pow(2f, (midi - 69) / 12f);

        private static void ApplyFade(float[] data, float fadeSeconds = 0.005f)
        {
            int fadeSamples = Mathf.Min(data.Length / 2, Mathf.Max(1, Mathf.RoundToInt(fadeSeconds * SampleRate)));
            for (int i = 0; i < fadeSamples; i++)
            {
                float env = i / (float)fadeSamples;
                data[i] *= env;
                data[data.Length - 1 - i] *= env;
            }
        }

        private static void SoftLimitAndNormalize(float[] data, float targetPeak)
        {
            float peak = 0.0001f;
            for (int i = 0; i < data.Length; i++)
            {
                // Soft saturation keeps transients warm without harsh clipping
                float x = data[i];
                float soft = x / (1f + 0.35f * Mathf.Abs(x));
                data[i] = soft;
                float a = Mathf.Abs(soft);
                if (a > peak) peak = a;
            }
            float gain = Mathf.Min(1.5f, targetPeak / peak);
            for (int i = 0; i < data.Length; i++)
                data[i] = Mathf.Clamp(data[i] * gain, -0.96f, 0.96f);
        }

        private static AudioClip MakeClip(string name, float[] data, bool applyEdgeFade = true)
        {
            SoftLimitAndNormalize(data, 0.82f);
            if (applyEdgeFade) ApplyFade(data, 0.005f);
            var clip = AudioClip.Create(name, data.Length, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static void AddMarimbaNote(float[] data, float startSec, int midi, float durSec, float amp, bool wrapLoop)
        {
            float f = MidiToFreq(midi);
            int start = Mathf.RoundToInt(startSec * SampleRate);
            int len = Mathf.RoundToInt(durSec * SampleRate);
            int atk = Mathf.Max(1, Mathf.RoundToInt(0.004f * SampleRate));
            float p1 = 0f, p2 = 0f, p4 = 0f;

            for (int i = 0; i < len; i++)
            {
                int idx = wrapLoop ? ((start + i) % data.Length + data.Length) % data.Length : (start + i);
                if (!wrapLoop && (idx < 0 || idx >= data.Length)) continue;

                float t = i / (float)SampleRate;
                float env = (i < atk ? i / (float)atk : 1f) * Mathf.Exp(-t * (5.8f / Mathf.Max(0.12f, durSec)));
                float clickEnv = Mathf.Exp(-t * 36f);

                p1 += f / SampleRate;
                p2 += (f * 2f) / SampleRate;
                p4 += (f * 3.98f) / SampleRate;

                float sample = Mathf.Sin(p1 * Mathf.PI * 2f) * 0.78f
                             + Mathf.Sin(p2 * Mathf.PI * 2f) * 0.22f
                             + Mathf.Sin(p4 * Mathf.PI * 2f) * 0.16f * clickEnv;
                data[idx] += sample * amp * env;
            }
        }

        private static void AddPadChord(float[] data, float startSec, int[] midis, float durSec, float amp, bool wrapLoop)
        {
            int start = Mathf.RoundToInt(startSec * SampleRate);
            int len = Mathf.RoundToInt(durSec * SampleRate);
            int atk = Mathf.Max(1, Mathf.RoundToInt(0.08f * SampleRate));
            int rel = Mathf.Max(1, Mathf.RoundToInt(0.16f * SampleRate));

            float[] phases = new float[midis.Length];
            float[] freqs = new float[midis.Length];
            for (int n = 0; n < midis.Length; n++) freqs[n] = MidiToFreq(midis[n]);

            for (int i = 0; i < len; i++)
            {
                int idx = wrapLoop ? ((start + i) % data.Length + data.Length) % data.Length : (start + i);
                if (!wrapLoop && (idx < 0 || idx >= data.Length)) continue;

                float env = 1f;
                if (i < atk) env = i / (float)atk;
                else if (i > len - rel) env = Mathf.Max(0f, (len - i) / (float)rel);

                float sum = 0f;
                for (int n = 0; n < midis.Length; n++)
                {
                    phases[n] += freqs[n] / SampleRate;
                    sum += Mathf.Sin(phases[n] * Mathf.PI * 2f) * 0.72f
                         + Mathf.Sin(phases[n] * Mathf.PI * 4f) * 0.14f;
                }
                data[idx] += (sum / Mathf.Max(1, midis.Length)) * amp * env;
            }
        }

        private static void AddBassNote(float[] data, float startSec, int midi, float durSec, float amp, bool wrapLoop)
        {
            float f = MidiToFreq(midi);
            int start = Mathf.RoundToInt(startSec * SampleRate);
            int len = Mathf.RoundToInt(durSec * SampleRate);
            int atk = Mathf.Max(1, Mathf.RoundToInt(0.005f * SampleRate));
            float p1 = 0f, p2 = 0f;

            for (int i = 0; i < len; i++)
            {
                int idx = wrapLoop ? ((start + i) % data.Length + data.Length) % data.Length : (start + i);
                if (!wrapLoop && (idx < 0 || idx >= data.Length)) continue;

                float t = i / (float)SampleRate;
                float env = (i < atk ? i / (float)atk : 1f) * Mathf.Exp(-t * 4.5f) * Mathf.Clamp01((len - i) / (0.02f * SampleRate));
                p1 += f / SampleRate;
                p2 += (f * 2f) / SampleRate;
                float sample = Mathf.Sin(p1 * Mathf.PI * 2f) * 0.82f + Mathf.Sin(p2 * Mathf.PI * 2f) * 0.24f * Mathf.Exp(-t * 9f);
                data[idx] += sample * amp * env;
            }
        }

        private static void AddSoftKick(float[] data, float startSec, float amp, bool wrapLoop)
        {
            int start = Mathf.RoundToInt(startSec * SampleRate);
            int len = Mathf.RoundToInt(0.085f * SampleRate);
            float phase = 0f;
            for (int i = 0; i < len; i++)
            {
                int idx = wrapLoop ? ((start + i) % data.Length + data.Length) % data.Length : (start + i);
                if (!wrapLoop && (idx < 0 || idx >= data.Length)) continue;

                float u = i / (float)len;
                float freq = Mathf.Lerp(120f, 48f, Mathf.Pow(u, 0.45f));
                phase += freq / SampleRate;
                float env = Mathf.Sin(Mathf.Min(1f, i / (0.003f * SampleRate)) * Mathf.PI * 0.5f) * Mathf.Pow(1f - u, 1.7f);
                data[idx] += Mathf.Sin(phase * Mathf.PI * 2f) * amp * env;
            }
        }

        private static void AddSoftRim(float[] data, float startSec, float amp, bool wrapLoop)
        {
            int start = Mathf.RoundToInt(startSec * SampleRate);
            int len = Mathf.RoundToInt(0.032f * SampleRate);
            float p1 = 0f, p2 = 0f;
            for (int i = 0; i < len; i++)
            {
                int idx = wrapLoop ? ((start + i) % data.Length + data.Length) % data.Length : (start + i);
                if (!wrapLoop && (idx < 0 || idx >= data.Length)) continue;

                float u = i / (float)len;
                p1 += Mathf.Lerp(920f, 560f, u) / SampleRate;
                p2 += Mathf.Lerp(1480f, 940f, u) / SampleRate;
                float env = Mathf.Pow(1f - u, 2.2f);
                data[idx] += (Mathf.Sin(p1 * Mathf.PI * 2f) * 0.7f + Mathf.Sin(p2 * Mathf.PI * 2f) * 0.35f) * amp * env;
            }
        }

        private static void AddShaker(float[] data, float startSec, float amp, System.Random rng, bool wrapLoop)
        {
            int start = Mathf.RoundToInt(startSec * SampleRate);
            int len = Mathf.RoundToInt(0.026f * SampleRate);
            float prev = 0f;
            for (int i = 0; i < len; i++)
            {
                int idx = wrapLoop ? ((start + i) % data.Length + data.Length) % data.Length : (start + i);
                if (!wrapLoop && (idx < 0 || idx >= data.Length)) continue;

                float u = i / (float)len;
                float w = (float)(rng.NextDouble() * 2.0 - 1.0);
                float hp = (w - prev) * 0.5f; // Crisp bright high-passed brush
                prev = w;
                float env = Mathf.Sin(u * Mathf.PI) * Mathf.Pow(1f - u, 1.2f);
                data[idx] += hp * amp * env;
            }
        }

        // ==================== STEREO MUSIC SYNTHESIS VOICES ====================

        private static void AddStereoSample(float[] stereo, int frame, int totalFrames, float sample, float pan, bool wrapLoop)
        {
            int idx = wrapLoop ? ((frame % totalFrames) + totalFrames) % totalFrames : frame;
            if (!wrapLoop && (idx < 0 || idx >= totalFrames)) return;
            float angle = (Mathf.Clamp(pan, -1f, 1f) + 1f) * 0.25f * Mathf.PI;
            stereo[idx * 2]     += sample * Mathf.Cos(angle);
            stereo[idx * 2 + 1] += sample * Mathf.Sin(angle);
        }

        private static void AddStereoRhodesChord(float[] stereo, int totalFrames, float startSec, int[] midis, float durSec, float amp, float stereoSpread)
        {
            int start = Mathf.RoundToInt(startSec * SampleRate);
            int len = Mathf.RoundToInt(durSec * SampleRate);
            int atk = Mathf.Max(1, Mathf.RoundToInt(0.014f * SampleRate));
            int rel = Mathf.Max(1, Mathf.RoundToInt(0.18f * SampleRate));

            float[] phases = new float[midis.Length];
            float[] phasesDet = new float[midis.Length];
            float[] freqs = new float[midis.Length];
            float[] pans = new float[midis.Length];
            for (int n = 0; n < midis.Length; n++)
            {
                freqs[n] = MidiToFreq(midis[n]);
                float frac = midis.Length > 1 ? (n / (float)(midis.Length - 1)) * 2f - 1f : 0f;
                pans[n] = frac * stereoSpread;
            }

            float norm = 1f / Mathf.Max(1, midis.Length);
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)SampleRate;
                float env = 1f;
                if (i < atk) env = i / (float)atk;
                else if (i > len - rel) env = Mathf.Max(0f, (len - i) / (float)rel);
                float bodyDecay = 0.52f + 0.48f * Mathf.Exp(-t * 1.45f);
                float tineDecay = Mathf.Exp(-t * 15f);
                float trem = 0.92f + 0.08f * Mathf.Sin(t * 2f * Mathf.PI * 3.6f);

                for (int n = 0; n < midis.Length; n++)
                {
                    float f = freqs[n];
                    phases[n] += f / SampleRate;
                    phasesDet[n] += (f * 1.0022f) / SampleRate;
                    float fundamental = 0.62f * Mathf.Sin(phases[n] * 6.2831853f)
                                      + 0.24f * Mathf.Sin(phasesDet[n] * 6.2831853f)
                                      + 0.14f * Mathf.Sin(phases[n] * 12.5663706f) * Mathf.Exp(-t * 2.5f)
                                      + 0.12f * Mathf.Sin(phases[n] * 37.6991118f) * tineDecay;
                    AddStereoSample(stereo, start + i, totalFrames, fundamental * amp * norm * env * bodyDecay * trem, pans[n], true);
                }
            }
        }

        private static void AddStereoKalimbaPluck(float[] stereo, int totalFrames, float startSec, int midi, float durSec, float amp, float pan, float brightness = 0.24f)
        {
            float f = MidiToFreq(midi);
            int start = Mathf.RoundToInt(startSec * SampleRate);
            int len = Mathf.RoundToInt(durSec * SampleRate);
            int atk = Mathf.Max(1, Mathf.RoundToInt(0.003f * SampleRate));
            float p1 = 0f, p2 = 0f, p3 = 0f, p5 = 0f;
            float decayRate = 4.6f / Mathf.Max(0.14f, durSec);

            for (int i = 0; i < len; i++)
            {
                float t = i / (float)SampleRate;
                float env = (i < atk ? i / (float)atk : 1f) * Mathf.Exp(-t * decayRate);
                float knock = Mathf.Exp(-t * 42f);
                p1 += f / SampleRate;
                p2 += (f * 2f) / SampleRate;
                p3 += (f * 3f) / SampleRate;
                p5 += (f * 5.02f) / SampleRate;

                float sample = Mathf.Sin(p1 * 6.2831853f) * 0.72f
                             + Mathf.Sin(p2 * 6.2831853f) * brightness * Mathf.Exp(-t * 4.5f)
                             + Mathf.Sin(p3 * 6.2831853f) * (brightness * 0.55f) * Mathf.Exp(-t * 9f)
                             + Mathf.Sin(p5 * 6.2831853f) * 0.14f * knock;
                AddStereoSample(stereo, start + i, totalFrames, sample * amp * env, pan, true);
            }
        }

        private static void AddStereoBellSparkle(float[] stereo, int totalFrames, float startSec, int midi, float durSec, float amp, float pan)
        {
            float f = MidiToFreq(midi);
            int start = Mathf.RoundToInt(startSec * SampleRate);
            int len = Mathf.RoundToInt(durSec * SampleRate);
            int atk = Mathf.Max(1, Mathf.RoundToInt(0.002f * SampleRate));
            float p1 = 0f, p2 = 0f, p4 = 0f;

            for (int i = 0; i < len; i++)
            {
                float t = i / (float)SampleRate;
                float env = (i < atk ? i / (float)atk : 1f) * Mathf.Exp(-t * (5.2f / Mathf.Max(0.15f, durSec)));
                p1 += f / SampleRate;
                p2 += (f * 2.001f) / SampleRate;
                p4 += (f * 4.01f) / SampleRate;
                float s = Mathf.Sin(p1 * 6.2831853f) * 0.68f
                        + Mathf.Sin(p2 * 6.2831853f) * 0.24f * Mathf.Exp(-t * 7f)
                        + Mathf.Sin(p4 * 6.2831853f) * 0.12f * Mathf.Exp(-t * 16f);
                AddStereoSample(stereo, start + i, totalFrames, s * amp * env, pan, true);
            }
        }

        private static void AddStereoWarmBass(float[] stereo, int totalFrames, float startSec, int midi, float durSec, float amp)
        {
            float f = MidiToFreq(midi);
            int start = Mathf.RoundToInt(startSec * SampleRate);
            int len = Mathf.RoundToInt(durSec * SampleRate);
            int atk = Mathf.Max(1, Mathf.RoundToInt(0.006f * SampleRate));
            float p1 = 0f, p2 = 0f, p3 = 0f;

            for (int i = 0; i < len; i++)
            {
                float t = i / (float)SampleRate;
                float tail = Mathf.Clamp01((len - i) / (0.025f * SampleRate));
                float env = (i < atk ? i / (float)atk : 1f) * (0.45f + 0.55f * Mathf.Exp(-t * 4.2f)) * tail;
                p1 += f / SampleRate;
                p2 += (f * 2f) / SampleRate;
                p3 += (f * 3f) / SampleRate;
                float s = Mathf.Sin(p1 * 6.2831853f) * 0.78f
                        + Mathf.Sin(p2 * 6.2831853f) * 0.28f * Mathf.Exp(-t * 6.5f)
                        + Mathf.Sin(p3 * 6.2831853f) * 0.08f * Mathf.Exp(-t * 14f);
                AddStereoSample(stereo, start + i, totalFrames, s * amp * env, 0f, true);
            }
        }

        private static void AddStereoKick(float[] stereo, int totalFrames, float startSec, float amp)
        {
            int start = Mathf.RoundToInt(startSec * SampleRate);
            int len = Mathf.RoundToInt(0.11f * SampleRate);
            float phase = 0f;
            for (int i = 0; i < len; i++)
            {
                float u = i / (float)len;
                float freq = Mathf.Lerp(132f, 46f, Mathf.Pow(u, 0.42f));
                phase += freq / SampleRate;
                float env = Mathf.Sin(Mathf.Min(1f, i / (0.0025f * SampleRate)) * Mathf.PI * 0.5f) * Mathf.Pow(1f - u, 1.65f);
                AddStereoSample(stereo, start + i, totalFrames, Mathf.Sin(phase * 6.2831853f) * amp * env, 0f, true);
            }
        }

        private static void AddStereoHandDrum(float[] stereo, int totalFrames, float startSec, float startHz, float endHz, float amp, float pan)
        {
            int start = Mathf.RoundToInt(startSec * SampleRate);
            int len = Mathf.RoundToInt(0.125f * SampleRate);
            float p1 = 0f, p2 = 0f;
            for (int i = 0; i < len; i++)
            {
                float u = i / (float)len;
                float f = Mathf.Lerp(startHz, endHz, Mathf.Pow(u, 0.5f));
                p1 += f / SampleRate;
                p2 += (f * 1.58f) / SampleRate;
                float env = Mathf.Sin(Mathf.Min(1f, i / (0.003f * SampleRate)) * Mathf.PI * 0.5f) * Mathf.Pow(1f - u, 2.0f);
                float s = Mathf.Sin(p1 * 6.2831853f) * 0.74f + Mathf.Sin(p2 * 6.2831853f) * 0.28f * Mathf.Exp(-u * 6f);
                AddStereoSample(stereo, start + i, totalFrames, s * amp * env, pan, true);
            }
        }

        private static void AddStereoClave(float[] stereo, int totalFrames, float startSec, float amp, float pan)
        {
            int start = Mathf.RoundToInt(startSec * SampleRate);
            int len = Mathf.RoundToInt(0.036f * SampleRate);
            float p1 = 0f, p2 = 0f;
            for (int i = 0; i < len; i++)
            {
                float u = i / (float)len;
                p1 += Mathf.Lerp(1180f, 760f, u) / SampleRate;
                p2 += Mathf.Lerp(2120f, 1480f, u) / SampleRate;
                float env = Mathf.Pow(1f - u, 2.4f);
                float s = Mathf.Sin(p1 * 6.2831853f) * 0.68f + Mathf.Sin(p2 * 6.2831853f) * 0.32f;
                AddStereoSample(stereo, start + i, totalFrames, s * amp * env, pan, true);
            }
        }

        private static void AddStereoShaker(float[] stereo, int totalFrames, float startSec, float amp, float pan, System.Random rng)
        {
            int start = Mathf.RoundToInt(startSec * SampleRate);
            int len = Mathf.RoundToInt(0.028f * SampleRate);
            float prev = 0f;
            for (int i = 0; i < len; i++)
            {
                float u = i / (float)len;
                float w = (float)(rng.NextDouble() * 2.0 - 1.0);
                float hp = (w - prev) * 0.5f;
                prev = w;
                float env = Mathf.Sin(u * Mathf.PI) * Mathf.Pow(1f - u, 1.3f);
                AddStereoSample(stereo, start + i, totalFrames, hp * amp * env, pan, true);
            }
        }

        private static void ApplyWrapStereoDelay(float[] stereo, int totalFrames, float delaySecL, float delaySecR, float wetMix)
        {
            int dL = Mathf.Max(1, Mathf.RoundToInt(delaySecL * SampleRate)) % totalFrames;
            int dR = Mathf.Max(1, Mathf.RoundToInt(delaySecR * SampleRate)) % totalFrames;
            var dry = new float[stereo.Length];
            Array.Copy(stereo, dry, stereo.Length);

            // Warm damped echo taps wrapped seamlessly around the loop boundary (zero clicks!)
            float lpL = 0f, lpR = 0f;
            for (int i = 0; i < totalFrames; i++)
            {
                int srcL = (i - dL + totalFrames) % totalFrames;
                int srcR = (i - dR + totalFrames) % totalFrames;
                lpL = lpL * 0.65f + dry[srcL * 2 + 1] * 0.35f; // cross-feed R -> L
                lpR = lpR * 0.65f + dry[srcR * 2] * 0.35f;     // cross-feed L -> R
                stereo[i * 2]     += lpL * wetMix;
                stereo[i * 2 + 1] += lpR * wetMix;
            }
        }

        private static AudioClip FinalizeStereoMusicClip(string name, float[] stereo, int totalFrames, float targetPeak)
        {
            float peak = 0.0001f;
            for (int i = 0; i < stereo.Length; i++)
            {
                float x = stereo[i];
                float soft = x / (1f + 0.30f * Mathf.Abs(x));
                stereo[i] = soft;
                float a = Mathf.Abs(soft);
                if (a > peak) peak = a;
            }
            float gain = Mathf.Min(1.5f, targetPeak / peak);
            for (int i = 0; i < stereo.Length; i++)
                stereo[i] = Mathf.Clamp(stereo[i] * gain, -0.94f, 0.94f);

            // Seamless 5ms stereo loop-edge splice guard
            int splice = Mathf.Min(totalFrames / 8, Mathf.RoundToInt(0.005f * SampleRate));
            for (int i = 0; i < splice; i++)
            {
                float w = i / (float)splice;
                int tail = totalFrames - 1 - i;
                for (int ch = 0; ch < 2; ch++)
                {
                    float a = stereo[i * 2 + ch];
                    float b = stereo[tail * 2 + ch];
                    float avg = 0.5f * (a + b);
                    stereo[i * 2 + ch] = Mathf.Lerp(avg, a, w);
                    stereo[tail * 2 + ch] = Mathf.Lerp(avg, b, w);
                }
            }

            var clip = AudioClip.Create(name, totalFrames, 2, SampleRate, false);
            clip.SetData(stereo, 0);
            return clip;
        }

        // ==================== NEW STEREO MUSIC COMPOSITIONS ====================

        /// <summary>
        /// Style 1 (Default): Royal Fiesta — Lobby (108 BPM, F Major, 8-bar stereo groove, 17.78s).
        /// Warm Rhodes chords + cheerful kalimba hook + sparkling Section-B celesta + hand-drum groove.
        /// </summary>
        private static AudioClip GenerateRoyalFiestaLobbyTheme()
        {
            const float bpm = 108f;
            float eighth = 60f / bpm * 0.5f;
            float bar = eighth * 8f;
            int totalFrames = Mathf.RoundToInt(bar * 8f * SampleRate);
            var stereo = new float[totalFrames * 2];
            var rng = new System.Random(1081);

            int[][] chords =
            {
                new[] { 53, 57, 60, 64 }, // Fmaj7
                new[] { 50, 57, 60, 65 }, // Dm7
                new[] { 46, 53, 57, 62 }, // Bbmaj7
                new[] { 48, 53, 55, 62 }, // C9sus4
                new[] { 55, 58, 62, 65 }, // Gm7
                new[] { 57, 60, 64, 67 }, // Am7
                new[] { 46, 53, 58, 62 }, // Bbmaj7
                new[] { 48, 55, 58, 64 }  // C7add9
            };
            int[] bassRoots  = { 41, 38, 46, 48, 43, 45, 46, 48 };
            int[] bassFifths = { 48, 45, 41, 43, 50, 40, 41, 43 };

            for (int b = 0; b < 8; b++)
            {
                float t0 = b * bar;
                AddStereoRhodesChord(stereo, totalFrames, t0, chords[b], bar * 0.96f, 0.21f, 0.52f);

                // Warm syncopated royal bassline
                AddStereoWarmBass(stereo, totalFrames, t0 + eighth * 0f, bassRoots[b], eighth * 1.9f, 0.28f);
                AddStereoWarmBass(stereo, totalFrames, t0 + eighth * 3f, bassFifths[b], eighth * 1.1f, 0.20f);
                AddStereoWarmBass(stereo, totalFrames, t0 + eighth * 4f, bassRoots[b], eighth * 1.5f, 0.24f);
                AddStereoWarmBass(stereo, totalFrames, t0 + eighth * 6.5f, bassFifths[b], eighth * 1.2f, 0.19f);

                // Hand-drum & shaker groove (livelier in bars 4..7)
                AddStereoKick(stereo, totalFrames, t0 + eighth * 0f, 0.22f);
                AddStereoKick(stereo, totalFrames, t0 + eighth * 4f, 0.19f);
                AddStereoHandDrum(stereo, totalFrames, t0 + eighth * 2f, 250f, 165f, 0.14f, -0.35f);
                AddStereoHandDrum(stereo, totalFrames, t0 + eighth * 5f, 340f, 235f, 0.12f, 0.35f);
                AddStereoClave(stereo, totalFrames, t0 + eighth * 6f, 0.09f, 0.28f);
                if (b >= 4)
                    AddStereoHandDrum(stereo, totalFrames, t0 + eighth * 7f, 390f, 270f, 0.10f, -0.25f);

                for (int e = 0; e < 8; e++)
                    AddStereoShaker(stereo, totalFrames, t0 + eighth * e, (e % 2 == 1) ? 0.055f : 0.025f, (e % 2 == 0) ? -0.4f : 0.4f, rng);
            }

            // Catchy 8-bar kalimba lead melody (64 eighth-note steps)
            int[] melody =
            {
                77, 0, 81, 84,  81, 0, 79, 77,   // Bar 1 (Fmaj7): F5 - A5 C6 A5 - G5 F5
                74, 0, 77, 81,  79, 0, 77, 0,    // Bar 2 (Dm7)
                74, 0, 77, 79,  81, 0, 79, 77,   // Bar 3 (Bbmaj7)
                79, 0, 81, 79,  76, 0, 72, 0,    // Bar 4 (C9sus4)
                79, 0, 82, 86,  84, 0, 82, 81,   // Bar 5 (Gm7) — Section B lift!
                81, 0, 84, 88,  84, 0, 81, 79,   // Bar 6 (Am7)
                77, 79, 81, 82, 84, 0, 81, 77,   // Bar 7 (Bbmaj7)
                79, 0, 84, 81,  79, 0, 76, 0     // Bar 8 (C7 turnaround)
            };
            for (int s = 0; s < melody.Length; s++)
            {
                if (melody[s] <= 0) continue;
                float pan = (s % 4 < 2) ? -0.22f : 0.22f;
                AddStereoKalimbaPluck(stereo, totalFrames, s * eighth, melody[s], eighth * 2.1f, 0.24f, pan, 0.28f);
                // Add celesta harmony shimmer in Section B
                if (s >= 32 && (s % 4 == 0 || s % 4 == 2))
                    AddStereoBellSparkle(stereo, totalFrames, s * eighth, melody[s] + 12, eighth * 2.4f, 0.085f, -pan * 1.4f);
            }

            ApplyWrapStereoDelay(stereo, totalFrames, eighth * 1.5f, eighth * 1.0f, 0.16f);
            return FinalizeStereoMusicClip("Music_RoyalFiesta_Lobby_108BPM", stereo, totalFrames, 0.64f);
        }

        /// <summary>
        /// Style 1 (Default): Royal Fiesta — Gameplay (116 BPM, D Major, 8-bar stereo groove, 16.55s).
        /// </summary>
        private static AudioClip GenerateRoyalFiestaGameplayTheme()
        {
            const float bpm = 116f;
            float eighth = 60f / bpm * 0.5f;
            float bar = eighth * 8f;
            int totalFrames = Mathf.RoundToInt(bar * 8f * SampleRate);
            var stereo = new float[totalFrames * 2];
            var rng = new System.Random(1162);

            int[][] chords =
            {
                new[] { 50, 54, 57, 61 }, // Dmaj7
                new[] { 49, 57, 61, 64 }, // A/C#
                new[] { 47, 54, 57, 62 }, // Bm7
                new[] { 43, 50, 54, 59 }, // Gmaj7
                new[] { 52, 55, 59, 62 }, // Em7
                new[] { 54, 57, 61, 64 }, // F#m7
                new[] { 43, 50, 55, 59 }, // Gmaj7
                new[] { 45, 52, 55, 61 }  // A9sus4
            };
            int[] bassRoots  = { 38, 45, 47, 43, 40, 42, 43, 45 };
            int[] bassFifths = { 45, 40, 42, 50, 47, 49, 50, 40 };

            int[][] arpBars =
            {
                new[] { 74, 78, 81, 86, 81, 78, 81, 74 }, // D
                new[] { 73, 76, 81, 85, 81, 76, 81, 73 }, // A
                new[] { 71, 74, 78, 83, 78, 74, 78, 71 }, // Bm
                new[] { 67, 71, 74, 79, 74, 71, 74, 78 }, // G
                new[] { 76, 79, 83, 86, 83, 79, 83, 76 }, // Em
                new[] { 73, 78, 81, 85, 81, 78, 81, 73 }, // F#m
                new[] { 71, 74, 79, 83, 79, 74, 79, 78 }, // G
                new[] { 73, 76, 79, 85, 81, 76, 79, 76 }  // A7
            };

            for (int b = 0; b < 8; b++)
            {
                float t0 = b * bar;
                AddStereoRhodesChord(stereo, totalFrames, t0, chords[b], bar * 0.94f, 0.16f, 0.56f);

                for (int e = 0; e < 8; e++)
                {
                    float vel = (e == 0 || e == 3 || e == 6) ? 0.20f : 0.13f;
                    float pan = (e % 2 == 0) ? -0.32f : 0.32f;
                    AddStereoKalimbaPluck(stereo, totalFrames, t0 + e * eighth, arpBars[b][e], eighth * 1.65f, vel, pan, 0.30f);
                    AddStereoShaker(stereo, totalFrames, t0 + e * eighth, (e % 2 == 1) ? 0.055f : 0.025f, -pan, rng);
                }

                // Bright playable melody accent notes in bars 4..7
                if (b >= 4)
                {
                    AddStereoBellSparkle(stereo, totalFrames, t0 + eighth * 0f, arpBars[b][3], eighth * 2.1f, 0.11f, 0.25f);
                    AddStereoBellSparkle(stereo, totalFrames, t0 + eighth * 4f, arpBars[b][2], eighth * 1.8f, 0.09f, -0.25f);
                }

                AddStereoWarmBass(stereo, totalFrames, t0 + eighth * 0f, bassRoots[b], eighth * 1.6f, 0.26f);
                AddStereoWarmBass(stereo, totalFrames, t0 + eighth * 2.5f, bassRoots[b] + 12, eighth * 0.9f, 0.15f);
                AddStereoWarmBass(stereo, totalFrames, t0 + eighth * 4f, bassFifths[b], eighth * 1.5f, 0.22f);
                AddStereoWarmBass(stereo, totalFrames, t0 + eighth * 6f, bassRoots[b], eighth * 1.2f, 0.20f);

                AddStereoKick(stereo, totalFrames, t0 + eighth * 0f, 0.24f);
                AddStereoClave(stereo, totalFrames, t0 + eighth * 2f, 0.11f, -0.3f);
                AddStereoKick(stereo, totalFrames, t0 + eighth * 4f, 0.22f);
                AddStereoHandDrum(stereo, totalFrames, t0 + eighth * 5.5f, 320f, 210f, 0.11f, 0.35f);
                AddStereoClave(stereo, totalFrames, t0 + eighth * 6f, 0.11f, 0.3f);
            }

            ApplyWrapStereoDelay(stereo, totalFrames, eighth * 1.5f, eighth * 1.0f, 0.14f);
            return FinalizeStereoMusicClip("Music_RoyalFiesta_Gameplay_116BPM", stereo, totalFrames, 0.62f);
        }

        /// <summary>
        /// Style 2: Festive Rhythm — Lobby (104 BPM, G Major / Mixolydian, 8-bar stereo festive groove, 18.46s).
        /// </summary>
        private static AudioClip GenerateFestiveLobbyTheme()
        {
            const float bpm = 104f;
            float eighth = 60f / bpm * 0.5f;
            float bar = eighth * 8f;
            int totalFrames = Mathf.RoundToInt(bar * 8f * SampleRate);
            var stereo = new float[totalFrames * 2];
            var rng = new System.Random(2041);

            int[][] chords =
            {
                new[] { 55, 59, 62, 67 }, // G
                new[] { 55, 60, 62, 67 }, // Gsus4
                new[] { 53, 57, 60, 65 }, // F
                new[] { 55, 59, 62, 67 }, // G
                new[] { 52, 55, 59, 64 }, // Em
                new[] { 50, 55, 57, 62 }, // Dsus4
                new[] { 53, 57, 60, 65 }, // F
                new[] { 50, 54, 57, 62 }  // D
            };
            int[] bassRoots = { 43, 43, 41, 43, 40, 38, 41, 38 };

            for (int b = 0; b < 8; b++)
            {
                float t0 = b * bar;
                AddStereoRhodesChord(stereo, totalFrames, t0, chords[b], bar * 0.96f, 0.18f, 0.60f);
                AddStereoWarmBass(stereo, totalFrames, t0 + eighth * 0f, bassRoots[b], eighth * 2.5f, 0.26f);
                AddStereoWarmBass(stereo, totalFrames, t0 + eighth * 4f, bassRoots[b] + 7, eighth * 1.8f, 0.21f);

                // Bouncy dholak-inspired hand drum groove
                AddStereoHandDrum(stereo, totalFrames, t0 + eighth * 0f, 155f, 82f, 0.24f, -0.15f);
                AddStereoHandDrum(stereo, totalFrames, t0 + eighth * 1.5f, 360f, 250f, 0.14f, 0.35f);
                AddStereoHandDrum(stereo, totalFrames, t0 + eighth * 3f, 165f, 88f, 0.21f, -0.15f);
                AddStereoHandDrum(stereo, totalFrames, t0 + eighth * 4f, 410f, 290f, 0.16f, 0.32f);
                AddStereoHandDrum(stereo, totalFrames, t0 + eighth * 6f, 155f, 82f, 0.22f, -0.15f);
                AddStereoHandDrum(stereo, totalFrames, t0 + eighth * 7f, 380f, 265f, 0.13f, 0.38f);

                for (int e = 0; e < 8; e++)
                    AddStereoShaker(stereo, totalFrames, t0 + eighth * e, 0.042f, (e % 2 == 0) ? -0.45f : 0.45f, rng);
            }

            // Bright festive santoor/kalimba melody
            int[] melody =
            {
                79, 81, 83, 0,  86, 83, 81, 79,
                79, 81, 84, 83, 81, 0,  79, 0,
                77, 79, 81, 0,  84, 81, 79, 77,
                79, 0,  83, 81, 79, 0,  74, 0,
                83, 86, 88, 0,  86, 83, 81, 79,
                81, 83, 86, 0,  83, 81, 79, 0,
                81, 84, 86, 84, 81, 79, 77, 79,
                81, 0,  86, 83, 81, 0,  79, 0
            };
            for (int s = 0; s < melody.Length; s++)
            {
                if (melody[s] <= 0) continue;
                float pan = (s % 2 == 0) ? -0.25f : 0.25f;
                AddStereoKalimbaPluck(stereo, totalFrames, s * eighth, melody[s], eighth * 1.9f, 0.23f, pan, 0.36f);
                if (s % 4 == 0)
                    AddStereoBellSparkle(stereo, totalFrames, s * eighth, melody[s] + 12, eighth * 2.0f, 0.08f, -pan);
            }

            ApplyWrapStereoDelay(stereo, totalFrames, eighth * 1.5f, eighth * 0.75f, 0.18f);
            return FinalizeStereoMusicClip("Music_FestiveRhythm_Lobby_104BPM", stereo, totalFrames, 0.64f);
        }

        /// <summary>
        /// Style 2: Festive Rhythm — Gameplay (118 BPM, G Major energetic groove, 8 bars, 16.27s).
        /// </summary>
        private static AudioClip GenerateFestiveGameplayTheme()
        {
            const float bpm = 118f;
            float eighth = 60f / bpm * 0.5f;
            float bar = eighth * 8f;
            int totalFrames = Mathf.RoundToInt(bar * 8f * SampleRate);
            var stereo = new float[totalFrames * 2];
            var rng = new System.Random(2182);

            int[][] chords =
            {
                new[] { 55, 59, 62 },
                new[] { 53, 57, 60 },
                new[] { 52, 55, 59 },
                new[] { 50, 54, 57 },
                new[] { 55, 59, 62 },
                new[] { 57, 60, 64 },
                new[] { 53, 57, 60 },
                new[] { 50, 54, 57 }
            };
            int[] roots = { 43, 41, 40, 38, 43, 45, 41, 38 };
            int[][] arps =
            {
                new[] { 79, 83, 86, 83, 79, 81, 83, 79 },
                new[] { 77, 81, 84, 81, 77, 79, 81, 77 },
                new[] { 76, 79, 83, 79, 76, 79, 81, 79 },
                new[] { 74, 78, 81, 78, 74, 76, 78, 81 },
                new[] { 79, 83, 86, 91, 86, 83, 81, 79 },
                new[] { 81, 84, 88, 84, 81, 79, 81, 84 },
                new[] { 77, 81, 84, 89, 84, 81, 79, 77 },
                new[] { 74, 78, 81, 86, 81, 78, 76, 74 }
            };

            for (int b = 0; b < 8; b++)
            {
                float t0 = b * bar;
                AddStereoRhodesChord(stereo, totalFrames, t0, chords[b], bar * 0.92f, 0.14f, 0.50f);
                AddStereoWarmBass(stereo, totalFrames, t0 + eighth * 0f, roots[b], eighth * 1.5f, 0.25f);
                AddStereoWarmBass(stereo, totalFrames, t0 + eighth * 3f, roots[b] + 7, eighth * 1.1f, 0.20f);
                AddStereoWarmBass(stereo, totalFrames, t0 + eighth * 5f, roots[b], eighth * 1.4f, 0.22f);

                for (int e = 0; e < 8; e++)
                {
                    AddStereoKalimbaPluck(stereo, totalFrames, t0 + e * eighth, arps[b][e], eighth * 1.5f, (e % 3 == 0) ? 0.21f : 0.14f, (e % 2 == 0) ? -0.35f : 0.35f, 0.35f);
                    AddStereoShaker(stereo, totalFrames, t0 + e * eighth, (e % 2 == 1) ? 0.055f : 0.025f, (e % 2 == 0) ? 0.4f : -0.4f, rng);
                }

                AddStereoKick(stereo, totalFrames, t0 + eighth * 0f, 0.23f);
                AddStereoHandDrum(stereo, totalFrames, t0 + eighth * 2f, 350f, 240f, 0.15f, -0.32f);
                AddStereoKick(stereo, totalFrames, t0 + eighth * 3.5f, 0.17f);
                AddStereoHandDrum(stereo, totalFrames, t0 + eighth * 5f, 410f, 285f, 0.15f, 0.32f);
                AddStereoClave(stereo, totalFrames, t0 + eighth * 6f, 0.12f, 0.25f);
            }

            ApplyWrapStereoDelay(stereo, totalFrames, eighth * 1.5f, eighth * 1.0f, 0.15f);
            return FinalizeStereoMusicClip("Music_FestiveRhythm_Gameplay_118BPM", stereo, totalFrames, 0.62f);
        }

        /// <summary>
        /// Style 3: Velvet Lounge — Lobby (92 BPM, Eb Major chill smooth groove, 8 bars, 20.87s).
        /// </summary>
        private static AudioClip GenerateLoungeLobbyTheme()
        {
            const float bpm = 92f;
            float eighth = 60f / bpm * 0.5f;
            float bar = eighth * 8f;
            int totalFrames = Mathf.RoundToInt(bar * 8f * SampleRate);
            var stereo = new float[totalFrames * 2];
            var rng = new System.Random(3092);

            int[][] chords =
            {
                new[] { 51, 55, 58, 62 }, // Ebmaj7
                new[] { 48, 55, 58, 62 }, // Cm9
                new[] { 53, 56, 60, 63 }, // Fm7
                new[] { 46, 53, 56, 60 }, // Bb9sus4
                new[] { 51, 55, 58, 65 }, // Ebadd9
                new[] { 55, 58, 62, 65 }, // Gm7
                new[] { 56, 60, 63, 67 }, // Abmaj7
                new[] { 46, 53, 58, 62 }  // Bb6
            };
            int[] roots = { 39, 36, 41, 46, 39, 43, 44, 46 };

            for (int b = 0; b < 8; b++)
            {
                float t0 = b * bar;
                AddStereoRhodesChord(stereo, totalFrames, t0, chords[b], bar * 0.98f, 0.25f, 0.68f);
                AddStereoWarmBass(stereo, totalFrames, t0 + eighth * 0f, roots[b], eighth * 3.2f, 0.26f);
                AddStereoWarmBass(stereo, totalFrames, t0 + eighth * 4.5f, roots[b] + 7, eighth * 2.2f, 0.19f);

                AddStereoKick(stereo, totalFrames, t0 + eighth * 0f, 0.18f);
                AddStereoClave(stereo, totalFrames, t0 + eighth * 2f, 0.08f, -0.35f);
                AddStereoKick(stereo, totalFrames, t0 + eighth * 5f, 0.15f);
                AddStereoClave(stereo, totalFrames, t0 + eighth * 6f, 0.08f, 0.35f);
                for (int e = 0; e < 8; e++)
                    AddStereoShaker(stereo, totalFrames, t0 + eighth * e, (e % 2 == 1) ? 0.040f : 0.018f, (e % 2 == 0) ? -0.35f : 0.35f, rng);
            }

            int[] melody =
            {
                79, 0, 77, 75,  74, 0, 0, 0,
                72, 0, 74, 75,  79, 0, 0, 0,
                77, 0, 75, 74,  72, 0, 70, 0,
                74, 0, 75, 77,  75, 0, 0, 0,
                82, 0, 79, 77,  75, 0, 74, 0,
                77, 0, 79, 82,  79, 0, 0, 0,
                80, 0, 79, 77,  75, 0, 74, 72,
                74, 0, 77, 75,  74, 0, 0, 0
            };
            for (int s = 0; s < melody.Length; s++)
            {
                if (melody[s] <= 0) continue;
                AddStereoBellSparkle(stereo, totalFrames, s * eighth, melody[s], eighth * 3.0f, 0.18f, (s % 4 < 2) ? -0.25f : 0.25f);
            }

            ApplyWrapStereoDelay(stereo, totalFrames, eighth * 1.5f, eighth * 1.0f, 0.20f);
            return FinalizeStereoMusicClip("Music_VelvetLounge_Lobby_92BPM", stereo, totalFrames, 0.60f);
        }

        /// <summary>
        /// Style 3: Velvet Lounge — Gameplay (102 BPM, C Major warm focused groove, 8 bars, 18.82s).
        /// </summary>
        private static AudioClip GenerateLoungeGameplayTheme()
        {
            const float bpm = 102f;
            float eighth = 60f / bpm * 0.5f;
            float bar = eighth * 8f;
            int totalFrames = Mathf.RoundToInt(bar * 8f * SampleRate);
            var stereo = new float[totalFrames * 2];
            var rng = new System.Random(3102);

            int[][] chords =
            {
                new[] { 48, 55, 59, 64 }, // Cmaj7
                new[] { 45, 52, 55, 60 }, // Am7
                new[] { 50, 53, 57, 60 }, // Dm7
                new[] { 43, 50, 53, 59 }, // G7
                new[] { 52, 55, 59, 62 }, // Em7
                new[] { 45, 52, 57, 60 }, // Am7
                new[] { 53, 57, 60, 64 }, // Fmaj7
                new[] { 43, 50, 55, 59 }  // G6
            };
            int[] roots = { 36, 45, 38, 43, 40, 45, 41, 43 };
            int[][] motifs =
            {
                new[] { 72, 76, 79, 83, 79, 76, 79, 72 },
                new[] { 72, 76, 79, 81, 79, 76, 72, 76 },
                new[] { 74, 77, 81, 84, 81, 77, 74, 77 },
                new[] { 71, 74, 79, 83, 79, 74, 77, 74 },
                new[] { 76, 79, 83, 86, 83, 79, 76, 79 },
                new[] { 72, 76, 81, 84, 81, 76, 72, 76 },
                new[] { 72, 77, 81, 84, 81, 77, 76, 72 },
                new[] { 74, 79, 83, 86, 83, 79, 74, 79 }
            };

            for (int b = 0; b < 8; b++)
            {
                float t0 = b * bar;
                AddStereoRhodesChord(stereo, totalFrames, t0, chords[b], bar * 0.96f, 0.20f, 0.62f);
                AddStereoWarmBass(stereo, totalFrames, t0 + eighth * 0f, roots[b], eighth * 2.5f, 0.25f);
                AddStereoWarmBass(stereo, totalFrames, t0 + eighth * 4f, roots[b] + 7, eighth * 2.0f, 0.20f);

                for (int e = 0; e < 8; e++)
                {
                    if (e % 2 == 0 || e == 3 || e == 7)
                        AddStereoKalimbaPluck(stereo, totalFrames, t0 + e * eighth, motifs[b][e], eighth * 2.0f, 0.16f, (e % 2 == 0) ? -0.3f : 0.3f, 0.22f);
                    AddStereoShaker(stereo, totalFrames, t0 + e * eighth, (e % 2 == 1) ? 0.042f : 0.02f, (e % 2 == 0) ? -0.35f : 0.35f, rng);
                }

                AddStereoKick(stereo, totalFrames, t0 + eighth * 0f, 0.20f);
                AddStereoClave(stereo, totalFrames, t0 + eighth * 2f, 0.09f, -0.3f);
                AddStereoKick(stereo, totalFrames, t0 + eighth * 4f, 0.18f);
                AddStereoClave(stereo, totalFrames, t0 + eighth * 6f, 0.09f, 0.3f);
            }

            ApplyWrapStereoDelay(stereo, totalFrames, eighth * 1.5f, eighth * 1.0f, 0.18f);
            return FinalizeStereoMusicClip("Music_VelvetLounge_Gameplay_102BPM", stereo, totalFrames, 0.58f);
        }

        // ==================== LAYERED SFX SYNTHESIZER ====================

        private static AudioClip GenerateClick()
        {
            int len = Mathf.RoundToInt(0.044f * SampleRate);
            var data = new float[len];
            float phase = 0f;
            var rng = new System.Random(42);
            for (int i = 0; i < len; i++)
            {
                float u = i / (float)len;
                float freq = Mathf.Lerp(960f, 440f, Mathf.Pow(u, 0.45f));
                phase += freq / SampleRate;
                float wood = Mathf.Sin(phase * Mathf.PI * 2f) * 0.48f + Mathf.Sin(phase * Mathf.PI * 4f) * 0.12f;
                float snap = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.18f * Mathf.Exp(-u * 14f);
                data[i] = (wood + snap) * Mathf.Pow(1f - u, 1.35f);
            }
            return MakeClip("SFX_Click", data);
        }

        private static AudioClip GenerateDiceTick()
        {
            int len = Mathf.RoundToInt(0.024f * SampleRate);
            var data = new float[len];
            float p = 0f;
            for (int i = 0; i < len; i++)
            {
                float u = i / (float)len;
                p += Mathf.Lerp(1380f, 820f, u) / SampleRate;
                data[i] = (Mathf.Sin(p * Mathf.PI * 2f) * 0.5f + Mathf.Sin(p * Mathf.PI * 6f) * 0.16f) * Mathf.Pow(1f - u, 1.8f);
            }
            return MakeClip("SFX_DiceTick", data, applyEdgeFade: false);
        }

        private static AudioClip GenerateDiceRattle()
        {
            int len = Mathf.RoundToInt(0.32f * SampleRate);
            var data = new float[len];
            float[] hitTimes = { 0.000f, 0.052f, 0.098f, 0.155f, 0.220f };
            float[] hitFreqs = { 760f, 1080f, 890f, 1240f, 680f };
            var rng = new System.Random(17);

            for (int h = 0; h < hitTimes.Length; h++)
            {
                int start = Mathf.RoundToInt(hitTimes[h] * SampleRate);
                int hitLen = Mathf.RoundToInt(0.042f * SampleRate);
                float p1 = 0f, p2 = 0f;
                float amp = (h == hitTimes.Length - 1) ? 0.34f : 0.28f;
                for (int i = 0; i < hitLen && start + i < len; i++)
                {
                    float u = i / (float)hitLen;
                    float f = Mathf.Lerp(hitFreqs[h], hitFreqs[h] * 0.68f, u);
                    p1 += f / SampleRate;
                    p2 += (f * 2.4f) / SampleRate;
                    float wood = Mathf.Sin(p1 * Mathf.PI * 2f) * 0.7f + Mathf.Sin(p2 * Mathf.PI * 2f) * 0.3f;
                    float grit = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.22f * Mathf.Exp(-u * 10f);
                    data[start + i] += (wood + grit) * amp * Mathf.Pow(1f - u, 1.6f);
                }
            }
            return MakeClip("SFX_Dice", data);
        }

        private static AudioClip GenerateStepHop()
        {
            int len = Mathf.RoundToInt(0.072f * SampleRate);
            var data = new float[len];
            float p1 = 0f, p2 = 0f;
            for (int i = 0; i < len; i++)
            {
                float u = i / (float)len;
                float f = Mathf.Lerp(500f, 740f, Mathf.Sin(u * Mathf.PI * 0.5f));
                p1 += f / SampleRate;
                p2 += (f * 2f) / SampleRate;
                float env = Mathf.Sin(Mathf.Min(1f, i / (0.004f * SampleRate)) * Mathf.PI * 0.5f) * Mathf.Pow(1f - u, 1.35f);
                data[i] = (Mathf.Sin(p1 * Mathf.PI * 2f) * 0.72f + Mathf.Sin(p2 * Mathf.PI * 2f) * 0.25f) * 0.42f * env;
            }
            return MakeClip("SFX_Step", data);
        }

        private static AudioClip GenerateCapture()
        {
            int len = Mathf.RoundToInt(0.32f * SampleRate);
            var data = new float[len];
            float pPunch = 0f, pSlide = 0f;
            for (int i = 0; i < len; i++)
            {
                float sec = i / (float)SampleRate;
                if (sec < 0.14f)
                {
                    float u = sec / 0.14f;
                    pPunch += Mathf.Lerp(210f, 52f, Mathf.Pow(u, 0.55f)) / SampleRate;
                    data[i] += Mathf.Sin(pPunch * Mathf.PI * 2f) * 0.55f * Mathf.Pow(1f - u, 1.4f);
                }
                if (sec >= 0.03f && sec < 0.20f)
                {
                    float u = (sec - 0.03f) / 0.17f;
                    pSlide += Mathf.Lerp(740f, 290f, u) / SampleRate;
                    data[i] += Mathf.Sin(pSlide * Mathf.PI * 2f) * 0.28f * (1f - u);
                }
            }
            AddMarimbaNote(data, 0.11f, 81, 0.18f, 0.35f, false); // Crisp A5 pop reward
            AddMarimbaNote(data, 0.15f, 88, 0.17f, 0.32f, false); // E6 sparkle
            return MakeClip("SFX_Capture", data);
        }

        private static AudioClip GenerateSafeChime()
        {
            var data = new float[Mathf.RoundToInt(0.28f * SampleRate)];
            AddMarimbaNote(data, 0.00f, 79, 0.22f, 0.32f, false); // G5
            AddMarimbaNote(data, 0.05f, 83, 0.23f, 0.34f, false); // B5
            AddMarimbaNote(data, 0.09f, 86, 0.19f, 0.28f, false); // D6
            return MakeClip("SFX_Safe", data);
        }

        private static AudioClip GenerateCoinChime()
        {
            var data = new float[Mathf.RoundToInt(0.26f * SampleRate)];
            AddCoinNote(data, 0.00f, 987.77f, 0.12f, 0.34f);  // B5
            AddCoinNote(data, 0.06f, 1318.51f, 0.20f, 0.38f); // E6
            return MakeClip("SFX_Coin", data);
        }

        private static void AddCoinNote(float[] data, float startSec, float freq, float durSec, float amp)
        {
            int start = Mathf.RoundToInt(startSec * SampleRate);
            int len = Mathf.RoundToInt(durSec * SampleRate);
            float p1 = 0f, p2 = 0f, p3 = 0f;
            for (int i = 0; i < len && start + i < data.Length; i++)
            {
                float t = i / (float)SampleRate;
                float env = Mathf.Clamp01(i / (0.002f * SampleRate)) * Mathf.Exp(-t * 14f);
                p1 += freq / SampleRate;
                p2 += (freq * 2f) / SampleRate;
                p3 += (freq * 3.01f) / SampleRate;
                data[start + i] += (Mathf.Sin(p1 * Mathf.PI * 2f) * 0.68f
                                  + Mathf.Sin(p2 * Mathf.PI * 2f) * 0.26f
                                  + Mathf.Sin(p3 * Mathf.PI * 2f) * 0.14f) * amp * env;
            }
        }

        private static AudioClip GenerateLadderRun()
        {
            int[] notes = { 72, 74, 76, 79, 81, 84 }; // C5 D5 E5 G5 A5 C6
            var data = new float[Mathf.RoundToInt(0.50f * SampleRate)];
            for (int i = 0; i < notes.Length; i++)
                AddMarimbaNote(data, i * 0.062f, notes[i], 0.18f, 0.32f, false);
            return MakeClip("SFX_Ladder", data);
        }

        private static AudioClip GenerateSnakeSlide()
        {
            int len = Mathf.RoundToInt(0.44f * SampleRate);
            var data = new float[len];
            float phase = 0f;
            for (int i = 0; i < len; i++)
            {
                float u = i / (float)len;
                float sec = i / (float)SampleRate;
                float vibrato = 1f + Mathf.Sin(sec * 34f) * 0.035f;
                float freq = Mathf.Lerp(960f, 200f, Mathf.Pow(u, 0.72f)) * vibrato;
                phase += freq / SampleRate;
                float env = Mathf.Sin(Mathf.Min(1f, i / (0.015f * SampleRate)) * Mathf.PI * 0.5f) * Mathf.Pow(1f - u, 0.85f);
                data[i] = (Mathf.Sin(phase * Mathf.PI * 2f) * 0.75f + Mathf.Sin(phase * Mathf.PI * 4f) * 0.20f) * 0.38f * env;
            }
            return MakeClip("SFX_Snake", data);
        }

        private static AudioClip GenerateSixSparkle()
        {
            int[] notes = { 72, 76, 79, 84 }; // C5 E5 G5 C6
            var data = new float[Mathf.RoundToInt(0.36f * SampleRate)];
            for (int i = 0; i < notes.Length; i++)
                AddMarimbaNote(data, i * 0.052f, notes[i], 0.18f, 0.34f, false);
            return MakeClip("SFX_Six", data);
        }

        private static AudioClip GenerateFinishToken()
        {
            int[] notes = { 79, 83, 86, 91 }; // G5 B5 D6 G6
            var data = new float[Mathf.RoundToInt(0.42f * SampleRate)];
            for (int i = 0; i < notes.Length; i++)
                AddMarimbaNote(data, i * 0.065f, notes[i], 0.22f, 0.36f, false);
            return MakeClip("SFX_FinishToken", data);
        }

        private static AudioClip GenerateWinFanfare()
        {
            var data = new float[Mathf.RoundToInt(0.95f * SampleRate)];
            // Punchy victory fanfare: C5 -> E5 -> G5 -> G5 -> C6 chord!
            AddMarimbaNote(data, 0.00f, 72, 0.16f, 0.36f, false);
            AddMarimbaNote(data, 0.10f, 76, 0.16f, 0.36f, false);
            AddMarimbaNote(data, 0.20f, 79, 0.14f, 0.36f, false);
            AddMarimbaNote(data, 0.30f, 79, 0.14f, 0.34f, false);
            AddPadChord(data,    0.42f, new[] { 60, 64, 67, 72 }, 0.52f, 0.30f, false);
            AddMarimbaNote(data, 0.42f, 84, 0.50f, 0.42f, false);
            AddCoinNote(data,    0.46f, 1567.98f, 0.42f, 0.24f); // G6 shimmer
            return MakeClip("SFX_Win", data);
        }

        private static AudioClip GenerateInvalidKnock()
        {
            var data = new float[Mathf.RoundToInt(0.15f * SampleRate)];
            AddMarimbaNote(data, 0.00f, 55, 0.08f, 0.34f, false); // G3 dull knock
            AddMarimbaNote(data, 0.06f, 51, 0.09f, 0.36f, false); // Eb3 lower knock
            return MakeClip("SFX_Invalid", data);
        }

        private static AudioClip GenerateTurnStart()
        {
            var data = new float[Mathf.RoundToInt(0.19f * SampleRate)];
            AddMarimbaNote(data, 0.00f, 76, 0.10f, 0.28f, false); // E5
            AddMarimbaNote(data, 0.055f, 79, 0.13f, 0.30f, false); // G5
            return MakeClip("SFX_TurnStart", data);
        }

        private static AudioClip GenerateTimerWarn()
        {
            int len = Mathf.RoundToInt(0.048f * SampleRate);
            var data = new float[len];
            float p = 0f;
            for (int i = 0; i < len; i++)
            {
                float u = i / (float)len;
                p += 1160f / SampleRate;
                float env = Mathf.Sin(Mathf.Min(1f, i / (0.002f * SampleRate)) * Mathf.PI * 0.5f) * Mathf.Pow(1f - u, 1.9f);
                data[i] = (Mathf.Sin(p * Mathf.PI * 2f) * 0.72f + Mathf.Sin(p * Mathf.PI * 4f) * 0.24f) * 0.36f * env;
            }
            return MakeClip("SFX_TimerWarn", data);
        }

        private static AudioClip GenerateForfeit()
        {
            var data = new float[Mathf.RoundToInt(0.36f * SampleRate)];
            AddMarimbaNote(data, 0.00f, 67, 0.12f, 0.32f, false); // G4
            AddMarimbaNote(data, 0.075f, 66, 0.12f, 0.32f, false); // F#4
            AddMarimbaNote(data, 0.15f, 65, 0.12f, 0.32f, false); // F4
            AddMarimbaNote(data, 0.225f, 62, 0.14f, 0.34f, false); // D4
            return MakeClip("SFX_Forfeit", data);
        }

        private static AudioClip GenerateModalPop(bool opening)
        {
            float dur = opening ? 0.105f : 0.085f;
            int len = Mathf.RoundToInt(dur * SampleRate);
            var data = new float[len];
            float fStart = opening ? 390f : 640f;
            float fEnd = opening ? 740f : 340f;
            float p = 0f;
            for (int i = 0; i < len; i++)
            {
                float u = i / (float)len;
                p += Mathf.Lerp(fStart, fEnd, Mathf.Sin(u * Mathf.PI * 0.5f)) / SampleRate;
                float env = Mathf.Sin(u * Mathf.PI) * 0.32f;
                data[i] = Mathf.Sin(p * Mathf.PI * 2f) * env;
            }
            return MakeClip(opening ? "SFX_ModalOpen" : "SFX_ModalClose", data);
        }

        private static AudioClip GenerateEmojiPop()
        {
            int len = Mathf.RoundToInt(0.095f * SampleRate);
            var data = new float[len];
            float p = 0f;
            for (int i = 0; i < len; i++)
            {
                float u = i / (float)len;
                p += Mathf.Lerp(470f, 990f, u * u) / SampleRate;
                float env = Mathf.Sin(u * Mathf.PI) * 0.36f;
                data[i] = Mathf.Sin(p * Mathf.PI * 2f) * env;
            }
            return MakeClip("SFX_Emoji", data);
        }

        private static AudioClip GenerateEquipSnap()
        {
            var data = new float[Mathf.RoundToInt(0.17f * SampleRate)];
            AddMarimbaNote(data, 0.00f, 69, 0.09f, 0.32f, false); // A4
            AddMarimbaNote(data, 0.045f, 81, 0.12f, 0.34f, false); // A5
            return MakeClip("SFX_Equip", data);
        }
    }
}
