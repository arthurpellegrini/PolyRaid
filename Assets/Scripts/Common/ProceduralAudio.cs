using UnityEngine;

/// <summary>
/// Synthesizes zero-dependency procedural combat & UI AudioClips at runtime with 5ms anti-click envelopes.
/// </summary>
public static class ProceduralAudio
{
    private const int SampleRate = 44100;
    public static float MasterSfxVolume = 0.85f;

    private static AudioClip _rifleShot;
    private static AudioClip _pistolShot;
    private static AudioClip _dryFire;
    private static AudioClip _reload;
    private static AudioClip _hitmarker;
    private static AudioClip _killSting;
    private static AudioClip _grenadeBeep;
    private static AudioClip _grenadeBoom;
    private static AudioClip _hurtThud;
    private static AudioClip _uiClick;
    private static AudioClip _streakReadyChime;
    private static AudioClip _radarPing;
    private static AudioClip _turretBeep;
    private static AudioClip _jetFlyby;

    public static AudioClip RifleShot => _rifleShot != null ? _rifleShot : (_rifleShot = BuildGunshot("RifleShot", 0.14f, 165f, 48f, 0.85f));
    public static AudioClip PistolShot => _pistolShot != null ? _pistolShot : (_pistolShot = BuildGunshot("PistolShot", 0.11f, 240f, 70f, 0.70f));
    public static AudioClip DryFire => _dryFire != null ? _dryFire : (_dryFire = BuildClick("DryFire", 0.03f, 1100f));
    public static AudioClip UiClick => _uiClick != null ? _uiClick : (_uiClick = BuildClick("UiClick", 0.025f, 1480f));
    public static AudioClip Reload => _reload != null ? _reload : (_reload = BuildReload("Reload"));
    public static AudioClip Hitmarker => _hitmarker != null ? _hitmarker : (_hitmarker = BuildHitmarker("Hitmarker"));
    public static AudioClip KillSting => _killSting != null ? _killSting : (_killSting = BuildKillSting("KillSting"));
    public static AudioClip GrenadeBeep => _grenadeBeep != null ? _grenadeBeep : (_grenadeBeep = BuildTone("GrenadeBeep", 0.065f, 1320f, 1560f));
    public static AudioClip GrenadeBoom => _grenadeBoom != null ? _grenadeBoom : (_grenadeBoom = BuildExplosion("GrenadeBoom", 0.55f));
    public static AudioClip HurtThud => _hurtThud != null ? _hurtThud : (_hurtThud = BuildGunshot("HurtThud", 0.10f, 110f, 38f, 0.35f));
    public static AudioClip StreakReadyChime => _streakReadyChime != null ? _streakReadyChime : (_streakReadyChime = BuildStreakChime("StreakReadyChime"));
    public static AudioClip RadarPing => _radarPing != null ? _radarPing : (_radarPing = BuildTone("RadarPing", 0.18f, 1680f, 1180f));
    public static AudioClip TurretBeep => _turretBeep != null ? _turretBeep : (_turretBeep = BuildTone("TurretBeep", 0.085f, 980f, 1740f));
    public static AudioClip JetFlyby => _jetFlyby != null ? _jetFlyby : (_jetFlyby = BuildJetFlyby("JetFlyby", 1.65f));

    public static void Play2D(AudioClip clip, float volume = 0.7f, float pitchJitter = 0.05f)
    {
        if (clip == null) return;
        if (FlagsManager.Instance && !FlagsManager.Instance.GetFlag("SETTINGS_SFX", true)) return;

        Camera cam = Camera.main;
        Vector3 pos = cam != null ? cam.transform.position : Vector3.zero;
        SpawnOneShot(clip, pos, volume * MasterSfxVolume, 0f, pitchJitter);
    }

    public static void Play3D(AudioClip clip, Vector3 position, float volume = 0.85f, float pitchJitter = 0.06f, float maxDist = 45f)
    {
        if (clip == null) return;
        if (FlagsManager.Instance && !FlagsManager.Instance.GetFlag("SETTINGS_SFX", true)) return;

        SpawnOneShot(clip, position, volume * MasterSfxVolume, 1f, pitchJitter, maxDist);
    }

    private static void SpawnOneShot(AudioClip clip, Vector3 pos, float volume, float spatialBlend, float pitchJitter, float maxDist = 45f)
    {
        GameObject go = new GameObject("TempProceduralSFX");
        go.transform.position = pos;
        AudioSource src = go.AddComponent<AudioSource>();
        src.clip = clip;
        src.volume = Mathf.Clamp01(volume);
        src.spatialBlend = spatialBlend;
        src.minDistance = 2.5f;
        src.maxDistance = maxDist;
        src.rolloffMode = AudioRolloffMode.Linear;
        src.pitch = 1f + Random.Range(-pitchJitter, pitchJitter);
        src.playOnAwake = false;
        src.Play();
        Object.Destroy(go, clip.length / Mathf.Max(0.5f, src.pitch) + 0.08f);
    }

    private static void ApplyEnvelope(float[] samples)
    {
        int fadeSamples = Mathf.Min(samples.Length / 2, Mathf.RoundToInt(SampleRate * 0.005f));
        for (int i = 0; i < fadeSamples; i++)
        {
            float w = (float)i / fadeSamples;
            samples[i] *= w;
            samples[samples.Length - 1 - i] *= w;
        }
    }

    private static AudioClip CreateClip(string name, float[] samples)
    {
        ApplyEnvelope(samples);
        AudioClip clip = AudioClip.Create(name, samples.Length, 1, SampleRate, false);
        clip.SetData(samples, 0);
        return clip;
    }

    private static AudioClip BuildGunshot(string name, float duration, float startFreq, float endFreq, float noiseMix)
    {
        int count = Mathf.RoundToInt(SampleRate * duration);
        float[] samples = new float[count];
        System.Random rng = new System.Random(name.GetHashCode());
        float phase = 0f;
        float lp = 0f;

        for (int i = 0; i < count; i++)
        {
            float t = (float)i / count;
            float env = Mathf.Pow(1f - t, 2.4f);
            float freq = Mathf.Lerp(startFreq, endFreq, Mathf.Sqrt(t));
            phase += 2f * Mathf.PI * freq / SampleRate;
            float punch = Mathf.Sin(phase);
            float white = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp = Mathf.Lerp(lp, white, 0.42f);
            samples[i] = Mathf.Clamp((punch * (1f - noiseMix * 0.45f) + lp * noiseMix) * env * 0.95f, -1f, 1f);
        }

        return CreateClip(name, samples);
    }

    private static AudioClip BuildClick(string name, float duration, float freq)
    {
        int count = Mathf.RoundToInt(SampleRate * duration);
        float[] samples = new float[count];
        System.Random rng = new System.Random(42);
        for (int i = 0; i < count; i++)
        {
            float t = (float)i / count;
            float env = Mathf.Pow(1f - t, 3f);
            float n = (float)(rng.NextDouble() * 2.0 - 1.0);
            samples[i] = (Mathf.Sin(2f * Mathf.PI * freq * i / SampleRate) * 0.6f + n * 0.4f) * env * 0.7f;
        }
        return CreateClip(name, samples);
    }

    private static AudioClip BuildReload(string name)
    {
        int count = Mathf.RoundToInt(SampleRate * 0.24f);
        float[] samples = new float[count];
        System.Random rng = new System.Random(99);
        for (int i = 0; i < count; i++)
        {
            float sec = (float)i / SampleRate;
            float v = 0f;
            if (sec < 0.05f)
            {
                float e = 1f - sec / 0.05f;
                v = (Mathf.Sin(2f * Mathf.PI * 620f * sec) * 0.5f + (float)(rng.NextDouble() * 2 - 1) * 0.5f) * e * e;
            }
            else if (sec > 0.14f && sec < 0.21f)
            {
                float e = 1f - (sec - 0.14f) / 0.07f;
                v = (Mathf.Sin(2f * Mathf.PI * 980f * sec) * 0.6f + (float)(rng.NextDouble() * 2 - 1) * 0.4f) * e * e;
            }
            samples[i] = v * 0.75f;
        }
        return CreateClip(name, samples);
    }

    private static AudioClip BuildHitmarker(string name)
    {
        int count = Mathf.RoundToInt(SampleRate * 0.055f);
        float[] samples = new float[count];
        System.Random rng = new System.Random(777);
        for (int i = 0; i < count; i++)
        {
            float t = (float)i / count;
            float env = Mathf.Pow(1f - t, 2.8f);
            float tone = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(2200f, 1500f, t) * i / SampleRate);
            float snap = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.35f;
            samples[i] = (tone * 0.65f + snap) * env * 0.8f;
        }
        return CreateClip(name, samples);
    }

    private static AudioClip BuildKillSting(string name)
    {
        float[] notes = { 587.33f, 739.99f, 880f };
        int count = Mathf.RoundToInt(SampleRate * 0.32f);
        float[] samples = new float[count];
        for (int i = 0; i < count; i++)
        {
            float sec = (float)i / SampleRate;
            float sum = 0f;
            for (int n = 0; n < notes.Length; n++)
            {
                float start = n * 0.075f;
                if (sec >= start && sec < start + 0.15f)
                {
                    float localT = (sec - start) / 0.15f;
                    float env = Mathf.Pow(1f - localT, 1.8f);
                    sum += Mathf.Sin(2f * Mathf.PI * notes[n] * sec) * env * 0.42f;
                }
            }
            samples[i] = Mathf.Clamp(sum, -1f, 1f);
        }
        return CreateClip(name, samples);
    }

    private static AudioClip BuildTone(string name, float duration, float f0, float f1)
    {
        int count = Mathf.RoundToInt(SampleRate * duration);
        float[] samples = new float[count];
        float phase = 0f;
        for (int i = 0; i < count; i++)
        {
            float t = (float)i / count;
            float env = Mathf.Pow(1f - t, 1.4f);
            phase += 2f * Mathf.PI * Mathf.Lerp(f0, f1, t) / SampleRate;
            samples[i] = Mathf.Sin(phase) * env * 0.65f;
        }
        return CreateClip(name, samples);
    }

    private static AudioClip BuildExplosion(string name, float duration)
    {
        int count = Mathf.RoundToInt(SampleRate * duration);
        float[] samples = new float[count];
        System.Random rng = new System.Random(2026);
        float brown = 0f;
        float phase = 0f;
        for (int i = 0; i < count; i++)
        {
            float t = (float)i / count;
            float env = Mathf.Pow(1f - t, 1.7f);
            float white = (float)(rng.NextDouble() * 2.0 - 1.0);
            brown = Mathf.Clamp(brown + white * 0.18f, -1f, 1f) * 0.96f;
            phase += 2f * Mathf.PI * Mathf.Lerp(95f, 28f, t) / SampleRate;
            samples[i] = Mathf.Clamp((brown * 0.75f + Mathf.Sin(phase) * 0.55f) * env, -1f, 1f);
        }
        return CreateClip(name, samples);
    }

    private static AudioClip BuildStreakChime(string name)
    {
        float[] notes = { 523.25f, 659.25f, 783.99f, 1046.50f };
        int count = Mathf.RoundToInt(SampleRate * 0.48f);
        float[] samples = new float[count];
        for (int i = 0; i < count; i++)
        {
            float sec = (float)i / SampleRate;
            float sum = 0f;
            for (int n = 0; n < notes.Length; n++)
            {
                float start = n * 0.08f;
                if (sec >= start && sec < start + 0.22f)
                {
                    float lt = (sec - start) / 0.22f;
                    float env = Mathf.Sin(Mathf.Min(1f, lt * 12f) * Mathf.PI * 0.5f) * Mathf.Pow(1f - lt, 1.5f);
                    sum += (Mathf.Sin(2f * Mathf.PI * notes[n] * sec) * 0.36f +
                            Mathf.Sin(4f * Mathf.PI * notes[n] * sec) * 0.12f) * env;
                }
            }
            samples[i] = Mathf.Clamp(sum, -1f, 1f);
        }
        return CreateClip(name, samples);
    }

    private static AudioClip BuildJetFlyby(string name, float duration)
    {
        int count = Mathf.RoundToInt(SampleRate * duration);
        float[] samples = new float[count];
        System.Random rng = new System.Random(4096);
        float brown = 0f;
        float phase = 0f;
        for (int i = 0; i < count; i++)
        {
            float t = (float)i / count;
            // Swells to supersonic peak at t = 0.42 then Doppler-fades out
            float swell = Mathf.Sin(Mathf.Pow(t, 0.85f) * Mathf.PI);
            float white = (float)(rng.NextDouble() * 2.0 - 1.0);
            brown = Mathf.Clamp(brown + white * 0.24f, -1f, 1f) * 0.94f;
            float dopplerFreq = Mathf.Lerp(260f, 72f, t);
            phase += 2f * Mathf.PI * dopplerFreq / SampleRate;
            samples[i] = Mathf.Clamp((brown * 0.70f + Mathf.Sin(phase) * 0.35f) * swell * 0.85f, -1f, 1f);
        }
        return CreateClip(name, samples);
    }
}
