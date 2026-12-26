using UnityEngine;

/// <summary>
/// Lightweight procedural audio so the mobile prototype has background music and
/// distinct player/enemy shot effects without requiring downloaded audio assets.
/// </summary>
public sealed class RuntimeGameAudio : MonoBehaviour
{
    private static RuntimeGameAudio instance;
    private const int SampleRate = 22050;
    private AudioSource musicSource;
    private AudioSource effectsSource;
    private AudioClip playerShot;
    private AudioClip pistolShot;
    private AudioClip rifleShot;
    private AudioClip heavyShot;
    private AudioClip enemyShot;
    private AudioClip explosionClip;

    public static RuntimeGameAudio EnsureInstance()
    {
        if (instance != null) return instance;
        GameObject audioObject = new GameObject("PersiaWarRuntimeAudio");
        DontDestroyOnLoad(audioObject);
        instance = audioObject.AddComponent<RuntimeGameAudio>();
        return instance;
    }

    public static void PlayPlayerShot()
    {
        RuntimeGameAudio audio = EnsureInstance();
        if (audio.effectsSource != null && audio.playerShot != null)
            audio.effectsSource.PlayOneShot(audio.playerShot, 0.75f);
    }

    public static void PlayWeaponShot(int weaponKind)
    {
        RuntimeGameAudio audio = EnsureInstance();
        if (audio.effectsSource == null) return;
        AudioClip clip = weaponKind == 0 ? audio.pistolShot
            : (weaponKind == 2 ? audio.heavyShot : audio.rifleShot);
        if (clip != null)
            audio.effectsSource.PlayOneShot(clip, weaponKind == 2 ? 0.9f : 0.76f);
    }

    public static void PlayEnemyShot()
    {
        RuntimeGameAudio audio = EnsureInstance();
        if (audio.effectsSource != null && audio.enemyShot != null)
            audio.effectsSource.PlayOneShot(audio.enemyShot, 0.55f);
    }

    public static void PlayExplosion(float size)
    {
        RuntimeGameAudio audio = EnsureInstance();
        if (audio.effectsSource == null || audio.explosionClip == null) return;
        float volume = Mathf.Clamp(0.25f + Mathf.Clamp(size, 0f, 60f) / 60f * 0.62f, 0.25f, 0.9f);
        audio.effectsSource.PlayOneShot(audio.explosionClip, volume);
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        DontDestroyOnLoad(gameObject);

#if UNITY_ANDROID && !UNITY_EDITOR
        // Android can otherwise route hardware volume keys to the ring/alarm stream
        // instead of the active game's audio. STREAM_MUSIC is value 3.
        try
        {
            using (AndroidJavaClass unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (AndroidJavaObject activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
            {
                if (activity != null)
                    activity.Call("setVolumeControlStream", 3);
            }
        }
        catch (System.Exception exception)
        {
            Debug.LogWarning("Persia War could not select the Android media volume stream: " + exception.Message);
        }
#endif

        musicSource = gameObject.AddComponent<AudioSource>();
        musicSource.playOnAwake = false;
        musicSource.loop = true;
        musicSource.spatialBlend = 0f;
        musicSource.volume = 0.48f;

        effectsSource = gameObject.AddComponent<AudioSource>();
        effectsSource.playOnAwake = false;
        effectsSource.loop = false;
        effectsSource.spatialBlend = 0f;
        effectsSource.volume = 0.70f;

        playerShot = BuildShotClip("PersiaWar_PlayerShot", 145f, 1250f, 0.13f);
        pistolShot = BuildShotClip("PersiaWar_PistolShot", 235f, 1850f, 0.085f);
        rifleShot = BuildShotClip("PersiaWar_RifleShot", 145f, 1250f, 0.13f);
        heavyShot = BuildShotClip("PersiaWar_HeavyShot", 72f, 540f, 0.22f);
        enemyShot = BuildShotClip("PersiaWar_EnemyShot", 95f, 760f, 0.16f);
        explosionClip = BuildExplosionClip();
        musicSource.clip = BuildMusicLoop();
        musicSource.Play();
    }

    private void OnDestroy()
    {
        if (instance == this) instance = null;
    }

    private static AudioClip BuildMusicLoop()
    {
        // 16-bar, 112 BPM hybrid-orchestral loop with a D-centred Persian Phrygian/Hijaz colour.
        const float bpm = 112f;
        const float beat = 60f / bpm;
        const float barLength = beat * 4f;
        const int bars = 16;
        const float duration = barLength * bars;
        int count = Mathf.RoundToInt(SampleRate * duration);
        float[] data = new float[count];
        uint noise = 0x4A31B27Du;
        float[] roots = { 73.416f, 58.270f, 65.406f, 55.000f };
        float[] leadNotes = { 293.665f, 349.228f, 415.305f, 440.000f, 523.251f,
                              440.000f, 415.305f, 349.228f, 293.665f, 261.626f,
                              293.665f, 349.228f, 415.305f, 523.251f, 587.330f,
                              523.251f, 440.000f, 415.305f, 349.228f, 293.665f };
        for (int i = 0; i < count; i++)
        {
            float t = i / (float)SampleRate;
            float beatPosition = t / beat;
            int beatIndex = Mathf.FloorToInt(beatPosition);
            float beatPhase = beatPosition - beatIndex;
            int bar = Mathf.FloorToInt(t / barLength);
            int chord = bar % 4;
            float root = roots[chord];
            float phase = 2f * Mathf.PI * t;

            float bassEnvelope = Mathf.Exp(-beatPhase * 5.8f);
            float bass = Mathf.Sin(phase * root) * (0.25f + 0.18f * bassEnvelope);
            float sub = Mathf.Sin(phase * (root * 0.5f)) * 0.22f;
            float pad = Mathf.Sin(phase * root * 2f) * 0.075f
                      + Mathf.Sin(phase * root * 2.4f) * 0.045f
                      + Mathf.Sin(phase * root * 3f) * 0.035f;
            float fifth = Mathf.Sin(phase * root * 1.5f) * 0.065f;

            int eighth = Mathf.FloorToInt(beatPosition * 2f);
            float ostPhase = (beatPosition * 2f) - eighth;
            float ostFreq = (eighth % 4 == 0 || eighth % 4 == 2) ? root * 4f : root * 6f;
            float ostEnv = Mathf.Clamp01(Mathf.Min(ostPhase * 18f, (1f - ostPhase) * 5f));
            float strings = (Mathf.Sin(phase * ostFreq) + 0.28f * Mathf.Sin(phase * ostFreq * 2.01f)) * ostEnv * 0.105f;

            int phraseStep = Mathf.Clamp(Mathf.FloorToInt((t % (barLength * 2f)) / (barLength * 2f / 20f)), 0, 19);
            int noteIndex = (phraseStep + (bar / 2) * 3) % leadNotes.Length;
            float notePhase = (t % (barLength * 2f / 20f)) / (barLength * 2f / 20f);
            float leadEnv = Mathf.Clamp01(Mathf.Min(notePhase * 13f, (1f - notePhase) * 4f));
            float leadFreq = leadNotes[noteIndex] * (chord == 1 ? 0.9439f : 1f);
            float santur = (Mathf.Sin(phase * leadFreq) + 0.35f * Mathf.Sin(phase * leadFreq * 2.01f)
                           + 0.12f * Mathf.Sin(phase * leadFreq * 3.97f)) * leadEnv * 0.115f;

            float brassEnv = Mathf.Clamp01(1f - beatPhase * 1.5f);
            float brass = (Mathf.Sin(phase * root * 2f) + 0.5f * Mathf.Sin(phase * root * 3.01f))
                          * brassEnv * ((beatIndex % 4 == 0) ? 0.12f : 0.025f);

            float kickEnv = Mathf.Exp(-beatPhase * 18f);
            float kickFreq = 48f + 38f * kickEnv;
            float kick = Mathf.Sin(phase * kickFreq) * kickEnv * ((beatIndex % 4 == 0 || beatIndex % 4 == 2) ? 0.34f : 0f);
            noise ^= noise << 13;
            noise ^= noise >> 17;
            noise ^= noise << 5;
            float white = ((noise & 0xFFFFu) / 32767.5f) - 1f;
            float snare = white * Mathf.Exp(-beatPhase * 13f) * ((beatIndex % 4 == 1 || beatIndex % 4 == 3) ? 0.12f : 0f);
            float hat = white * Mathf.Exp(-beatPhase * 34f) * ((eighth % 2 == 1) ? 0.035f : 0.018f);

            float edge = Mathf.Min(Mathf.Clamp01(t / 0.20f), Mathf.Clamp01((duration - t) / 0.20f));
            float mix = bass + sub + pad + fifth + strings + santur + brass + kick + snare + hat;
            data[i] = Mathf.Clamp(mix * edge * 0.78f, -0.92f, 0.92f);
        }

        AudioClip clip = AudioClip.Create("PersiaWar_EpicPersianBattleLoop", count, 1, SampleRate, false);
        clip.SetData(data, 0);
        return clip;
    }

    private static AudioClip BuildExplosionClip()
    {
        const float duration = 1.15f;
        int count = Mathf.RoundToInt(SampleRate * duration);
        float[] data = new float[count];
        uint noise = 0x72A14C3Du;
        float phase = 0f;
        for (int i = 0; i < count; i++)
        {
            float t = i / (float)SampleRate;
            float progress = t / duration;
            noise ^= noise << 13;
            noise ^= noise >> 17;
            noise ^= noise << 5;
            float white = ((noise & 0xFFFFu) / 32767.5f) - 1f;
            float envelope = Mathf.Exp(-progress * 4.3f);
            float lowFrequency = Mathf.Lerp(54f, 31f, progress);
            phase += 2f * Mathf.PI * lowFrequency / SampleRate;
            float lowRumble = Mathf.Sin(phase) * 0.68f + Mathf.Sin(phase * 0.53f) * 0.24f;
            float attack = Mathf.Exp(-progress * 24f);
            float crack = white * (0.32f * attack + 0.12f);
            data[i] = Mathf.Clamp((lowRumble + crack) * envelope, -0.96f, 0.96f);
        }
        AudioClip clip = AudioClip.Create("PersiaWar_ProceduralExplosion", count, 1, SampleRate, false);
        clip.SetData(data, 0);
        return clip;
    }

    private static AudioClip BuildShotClip(string clipName, float lowFrequency, float highFrequency, float duration)
    {
        int count = Mathf.RoundToInt(SampleRate * duration);
        float[] data = new float[count];
        uint noise = clipName.GetHashCode() == 0 ? 0x1234567u : (uint)clipName.GetHashCode();

        for (int i = 0; i < count; i++)
        {
            float t = i / (float)SampleRate;
            float progress = t / duration;
            float envelope = Mathf.Exp(-progress * 8.5f);
            noise ^= noise << 13;
            noise ^= noise >> 17;
            noise ^= noise << 5;
            float white = ((noise & 0xFFFFu) / 32767.5f) - 1f;
            float low = Mathf.Sin(2f * Mathf.PI * lowFrequency * t) * 0.52f;
            float crack = Mathf.Sin(2f * Mathf.PI * highFrequency * t) * Mathf.Exp(-progress * 24f) * 0.28f;
            data[i] = Mathf.Clamp((white * 0.24f + low + crack) * envelope, -0.95f, 0.95f);
        }

        AudioClip clip = AudioClip.Create(clipName, count, 1, SampleRate, false);
        clip.SetData(data, 0);
        return clip;
    }
}
