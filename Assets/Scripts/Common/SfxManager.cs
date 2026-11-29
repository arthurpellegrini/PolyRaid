using System.Collections.Generic;
using System.Globalization;
using System.Xml;
using UnityEngine;

[System.Serializable]
public class MyAudioClip
{
    public MyAudioClip(AudioClip clip, float volume)
    {
        this.clip = clip;
        this.volume = volume;
    }

    public AudioClip clip;
    public float volume;
}

public class SfxManager : Singleton<SfxManager>
{
    [Header("SfxManager")]
    [SerializeField] TextAsset m_SfxXmlSetup;
    [SerializeField] string m_ResourcesFolderName;

    [SerializeField] int m_NAudioSources = 8;
    [SerializeField] GameObject m_AudioSourceModel;

    [SerializeField] bool m_ShowGui;

    readonly List<AudioSource> m_AudioSources = new List<AudioSource>();
    readonly Dictionary<string, MyAudioClip> m_DicoAudioClips = new Dictionary<string, MyAudioClip>();

    AudioSource AddAudioSource()
    {
        GameObject newGO = m_AudioSourceModel != null
            ? Instantiate(m_AudioSourceModel, transform, true)
            : new GameObject("AudioSource");
        newGO.transform.SetParent(transform, false);
        newGO.name = "AudioSource";

        AudioSource audioSource = newGO.GetComponent<AudioSource>();
        if (audioSource == null) audioSource = newGO.AddComponent<AudioSource>();
        m_AudioSources.Add(audioSource);

        audioSource.loop = false;
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 1f;

        return audioSource;
    }

    void Start()
    {
        if (m_SfxXmlSetup != null && !string.IsNullOrEmpty(m_SfxXmlSetup.text))
        {
            XmlDocument xmlDoc = new XmlDocument();
            xmlDoc.LoadXml(m_SfxXmlSetup.text);

            foreach (XmlNode node in xmlDoc.GetElementsByTagName("SFX"))
            {
                if (node.NodeType == XmlNodeType.Comment || node.Attributes == null) continue;
                string clipName = node.Attributes["name"]?.Value;
                string volStr = node.Attributes["volume"]?.Value;
                if (string.IsNullOrEmpty(clipName)) continue;

                float volume = 1f;
                if (!string.IsNullOrEmpty(volStr))
                {
                    float.TryParse(volStr, NumberStyles.Float, CultureInfo.InvariantCulture, out volume);
                }

                AudioClip loaded = Resources.Load<AudioClip>(m_ResourcesFolderName + "/" + clipName);
                if (loaded != null && !m_DicoAudioClips.ContainsKey(clipName))
                {
                    m_DicoAudioClips.Add(clipName, new MyAudioClip(loaded, volume));
                }
            }
        }

        if (m_AudioSourceModel != null)
        {
            AudioSource baseSrc = m_AudioSourceModel.GetComponent<AudioSource>();
            if (baseSrc != null) m_AudioSources.Add(baseSrc);
        }

        int targetCount = Mathf.Max(8, m_NAudioSources);
        while (m_AudioSources.Count < targetCount)
        {
            AddAudioSource();
        }
    }

    public void PlaySfx3D(string sfxName, Vector3 pos)
    {
        PlaySfx(sfxName, pos);
    }

    public void PlaySfx2D(string sfxName)
    {
        Camera cam = Camera.main;
        PlaySfx3D(sfxName, cam != null ? cam.transform.position : Vector3.zero);
    }

    void PlaySfx(string sfxName, Vector3 pos)
    {
        if (FlagsManager.Instance && !FlagsManager.Instance.GetFlag("SETTINGS_SFX", true))
            return;

        if (!m_DicoAudioClips.TryGetValue(sfxName, out MyAudioClip audioClip) || audioClip.clip == null)
            return;

        AudioSource audioSource = m_AudioSources.Find(item => item != null && !item.isPlaying);
        if (audioSource == null) audioSource = AddAudioSource();

        if (audioSource != null)
        {
            audioSource.transform.position = pos;
            audioSource.PlayOneShot(audioClip.clip, audioClip.volume * ProceduralAudio.MasterSfxVolume);
        }
    }
}
