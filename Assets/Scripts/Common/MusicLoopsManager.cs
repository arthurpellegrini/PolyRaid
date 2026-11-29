using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class MusicLoopsManager : Singleton<MusicLoopsManager>
{
    [Header("MusicLoopsManager")]
    [SerializeField] List<AudioClip> m_Clips = new List<AudioClip>();

    int m_CurrClipIndex = 0;
    AudioSource[] m_AudioSources;

    [SerializeField] float m_FadeDuration = 1f;
    [SerializeField] bool m_ShowGui;

    int m_IndexFadeIn = 0;
    readonly float[] m_MaxVolumes = new float[2];
    public float MusicVolumeMultiplier { get; private set; } = 1f;

    protected override void Awake()
    {
        base.Awake();
        m_IndexFadeIn = 0;
        m_AudioSources = GetComponents<AudioSource>();
        if (m_AudioSources == null || m_AudioSources.Length < 2) return;

        for (int i = 0; i < 2; i++)
        {
            m_MaxVolumes[i] = m_AudioSources[i].volume;
            if (m_Clips != null && i < m_Clips.Count)
                m_AudioSources[i].clip = m_Clips[i];
        }
    }

    public void SetMusicVolume(float normalized)
    {
        MusicVolumeMultiplier = Mathf.Clamp01(normalized);
        if (m_AudioSources == null || m_AudioSources.Length < 2) return;
        if (m_AudioSources[m_IndexFadeIn].isPlaying)
        {
            m_AudioSources[m_IndexFadeIn].volume = m_MaxVolumes[m_IndexFadeIn] * MusicVolumeMultiplier;
        }
    }

    IEnumerator FadeOutAndStopAll(float delay)
    {
        yield return new WaitForSecondsRealtime(delay + 0.1f);
        float duration = Mathf.Max(0.05f, m_FadeDuration);
        float elapsedTime = 0f;

        while (elapsedTime < duration)
        {
            float k = elapsedTime / duration;
            m_AudioSources[m_IndexFadeIn].volume = Mathf.Lerp(0f, m_MaxVolumes[m_IndexFadeIn] * MusicVolumeMultiplier, 1f - k);
            m_AudioSources[1 - m_IndexFadeIn].volume = Mathf.Lerp(0f, m_MaxVolumes[1 - m_IndexFadeIn] * MusicVolumeMultiplier, 1f - k);
            elapsedTime += Time.unscaledDeltaTime;
            yield return null;
        }

        m_AudioSources[m_IndexFadeIn].volume = 0f;
        m_AudioSources[m_IndexFadeIn].Stop();
        m_AudioSources[1 - m_IndexFadeIn].volume = 0f;
        m_AudioSources[1 - m_IndexFadeIn].Stop();
    }

    IEnumerator FadeCoroutine()
    {
        float duration = Mathf.Max(0.05f, m_FadeDuration);
        float elapsedTime = 0f;
        while (elapsedTime < duration)
        {
            float k = elapsedTime / duration;
            m_AudioSources[m_IndexFadeIn].volume = Mathf.Lerp(0f, m_MaxVolumes[m_IndexFadeIn] * MusicVolumeMultiplier, k);
            m_AudioSources[1 - m_IndexFadeIn].volume = Mathf.Lerp(0f, m_MaxVolumes[1 - m_IndexFadeIn] * MusicVolumeMultiplier, 1f - k);
            elapsedTime += Time.unscaledDeltaTime;
            yield return null;
        }

        m_AudioSources[m_IndexFadeIn].volume = m_MaxVolumes[m_IndexFadeIn] * MusicVolumeMultiplier;
        m_AudioSources[1 - m_IndexFadeIn].volume = 0f;
        m_AudioSources[1 - m_IndexFadeIn].Stop();
    }

    public void PlayMusic(int index, bool fade = true)
    {
        if (m_Clips == null || m_Clips.Count == 0 || m_AudioSources == null || m_AudioSources.Length < 2) return;
        m_CurrClipIndex = Mathf.Abs(index) % m_Clips.Count;
        if (m_Clips[m_CurrClipIndex] == null) return;

        StopAllCoroutines();
        if (fade)
        {
            m_AudioSources[1 - m_IndexFadeIn].clip = m_Clips[m_CurrClipIndex];
            m_IndexFadeIn = 1 - m_IndexFadeIn;
            m_AudioSources[m_IndexFadeIn].Play();
            StartCoroutine(FadeCoroutine());
        }
        else
        {
            m_AudioSources[1 - m_IndexFadeIn].Stop();
            m_AudioSources[m_IndexFadeIn].clip = m_Clips[m_CurrClipIndex];
            m_AudioSources[m_IndexFadeIn].volume = m_MaxVolumes[m_IndexFadeIn] * MusicVolumeMultiplier;
            m_AudioSources[m_IndexFadeIn].Play();
        }
    }

    public void PlayCurrentMusic()
    {
        if (!FlagsManager.Instance || FlagsManager.Instance.GetFlag("SETTINGS_MUSIC", true))
            PlayMusic(m_CurrClipIndex);
    }

    public void PlayNextMusic()
    {
        if (!FlagsManager.Instance || FlagsManager.Instance.GetFlag("SETTINGS_MUSIC", true))
            PlayMusic(m_CurrClipIndex + 1);
    }

    public void StopAll(float delay)
    {
        if (m_AudioSources == null || m_AudioSources.Length < 2) return;
        StartCoroutine(FadeOutAndStopAll(delay));
    }

    public void StopAllRightAway()
    {
        if (m_AudioSources == null || m_AudioSources.Length < 2) return;
        StopAllCoroutines();
        m_AudioSources[m_IndexFadeIn].volume = 0f;
        m_AudioSources[1 - m_IndexFadeIn].volume = 0f;
        m_AudioSources[1 - m_IndexFadeIn].Stop();
        m_AudioSources[m_IndexFadeIn].Stop();
    }
}
