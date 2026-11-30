using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

/// <summary>
/// Centralized persistent player settings: mouse sensitivity, ADS sensitivity, Y-inversion, FOV,
/// audio volume, arena neon lighting mode, and customizable keyboard bindings (AZERTY/QWERTY aware).
/// </summary>
public static class GameSettings
{
    private const string PrefPlayerName = "POLYRAID_PLAYER_NAME";
    private const string PrefMouseSens = "POLYRAID_SENS_MULT";
    private const string PrefAdsSens = "POLYRAID_ADS_SENS_MULT";
    private const string PrefInvertY = "POLYRAID_INVERT_Y";
    private const string PrefFov = "POLYRAID_BASE_FOV";
    private const string PrefCrouchToggle = "POLYRAID_CROUCH_TOGGLE";
    private const string PrefMasterVol = "POLYRAID_MASTER_VOL";
    private const string PrefLightingMode = "POLYRAID_LIGHTING_MODE";
    private const string PrefKeyPrefix = "POLYRAID_KEYBIND_";

    public static readonly int ActionCount = Enum.GetValues(typeof(BindableAction)).Length;

    private static readonly Key[] DefaultBindings =
    {
        Key.W,          // MoveForward  (physical Z on AZERTY, W on QWERTY)
        Key.S,          // MoveBackward (S)
        Key.A,          // MoveLeft     (physical Q on AZERTY, A on QWERTY)
        Key.D,          // MoveRight    (D)
        Key.Space,      // Jump
        Key.LeftShift,  // Sprint
        Key.C,          // Crouch       (LeftCtrl also supported as hold fallback)
        Key.R,          // Reload
        Key.G,          // Grenade
        Key.Digit1,     // Weapon1
        Key.Digit2,     // Weapon2
        Key.Tab,        // Scoreboard
        Key.V           // ActivateKillstreak (3/4/5 also supported as secondary shortcuts)
    };

    private static readonly string[] ActionFrenchLabels =
    {
        "AVANCER",
        "RECULER",
        "ALLER À GAUCHE",
        "ALLER À DROITE",
        "SAUTER",
        "SPRINTER",
        "S'ACCROUPIR",
        "RECHARGER",
        "GRENADE FRAG",
        "ARME 1 (M4A1)",
        "ARME 2 (M19)",
        "TABLEAU DES SCORES",
        "LANCER KILLSTREAK"
    };

    private static readonly Key[] ActiveBindings = new Key[ActionCount];
    private static bool _loaded;

    public static event Action OnSettingsChanged;

    public static string PlayerDisplayName { get; private set; } = "Agent";
    public static float SensitivityMultiplier { get; private set; } = 1.00f;
    public static float AdsSensitivityMultiplier { get; private set; } = 0.65f;
    public static float MouseSensitivity => 0.15f * SensitivityMultiplier;
    public static bool InvertMouseY { get; private set; } = false;
    public static float BaseFov { get; private set; } = 80f;
    public static bool CrouchToggleMode { get; private set; } = true;
    public static float MasterVolume { get; private set; } = 0.85f;
    public static ArenaLightingMode LightingMode { get; private set; } = ArenaLightingMode.NeonSunset;

    public static void EnsureLoaded()
    {
        if (_loaded) return;
        _loaded = true;

        string fallbackName = $"Agent_{UnityEngine.Random.Range(10, 99)}";
        PlayerDisplayName = PlayerPrefs.GetString(PrefPlayerName, fallbackName);
        if (string.IsNullOrWhiteSpace(PlayerDisplayName)) PlayerDisplayName = fallbackName;

        SensitivityMultiplier = Mathf.Clamp(PlayerPrefs.GetFloat(PrefMouseSens, 1.00f), 0.15f, 3.00f);
        AdsSensitivityMultiplier = Mathf.Clamp(PlayerPrefs.GetFloat(PrefAdsSens, 0.65f), 0.25f, 1.00f);
        InvertMouseY = PlayerPrefs.GetInt(PrefInvertY, 0) == 1;
        BaseFov = Mathf.Clamp(PlayerPrefs.GetFloat(PrefFov, 80f), 70f, 110f);
        CrouchToggleMode = PlayerPrefs.GetInt(PrefCrouchToggle, 1) == 1;
        MasterVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefMasterVol, 0.85f));
        LightingMode = (ArenaLightingMode)Mathf.Clamp(PlayerPrefs.GetInt(PrefLightingMode, (int)ArenaLightingMode.NeonSunset), 0, 2);

        for (int i = 0; i < ActionCount; i++)
        {
            int saved = PlayerPrefs.GetInt(PrefKeyPrefix + i, (int)DefaultBindings[i]);
            ActiveBindings[i] = Enum.IsDefined(typeof(Key), saved) && (Key)saved != Key.None
                ? (Key)saved
                : DefaultBindings[i];
        }

        ApplyAudioVolume();
    }

    public static void SetPlayerName(string name)
    {
        EnsureLoaded();
        string trimmed = string.IsNullOrWhiteSpace(name) ? "Agent" : name.Trim();
        PlayerDisplayName = trimmed.Length > 16 ? trimmed.Substring(0, 16) : trimmed;
        PlayerPrefs.SetString(PrefPlayerName, PlayerDisplayName);
        NotifyChanged();
    }

    public static void SetSensitivityMultiplier(float value)
    {
        EnsureLoaded();
        SensitivityMultiplier = Mathf.Clamp(Mathf.Round(value * 20f) / 20f, 0.15f, 3.00f);
        PlayerPrefs.SetFloat(PrefMouseSens, SensitivityMultiplier);
        NotifyChanged();
    }

    public static void SetAdsSensitivityMultiplier(float value)
    {
        EnsureLoaded();
        AdsSensitivityMultiplier = Mathf.Clamp(Mathf.Round(value * 20f) / 20f, 0.25f, 1.00f);
        PlayerPrefs.SetFloat(PrefAdsSens, AdsSensitivityMultiplier);
        NotifyChanged();
    }

    public static void SetInvertMouseY(bool invert)
    {
        EnsureLoaded();
        InvertMouseY = invert;
        PlayerPrefs.SetInt(PrefInvertY, InvertMouseY ? 1 : 0);
        NotifyChanged();
    }

    public static void SetBaseFov(float fov)
    {
        EnsureLoaded();
        BaseFov = Mathf.Clamp(Mathf.Round(fov), 70f, 110f);
        PlayerPrefs.SetFloat(PrefFov, BaseFov);
        NotifyChanged();
    }

    public static void SetCrouchToggleMode(bool toggleMode)
    {
        EnsureLoaded();
        CrouchToggleMode = toggleMode;
        PlayerPrefs.SetInt(PrefCrouchToggle, CrouchToggleMode ? 1 : 0);
        NotifyChanged();
    }

    public static void SetMasterVolume(float volume)
    {
        EnsureLoaded();
        MasterVolume = Mathf.Clamp01(Mathf.Round(volume * 20f) / 20f);
        PlayerPrefs.SetFloat(PrefMasterVol, MasterVolume);
        ApplyAudioVolume();
        NotifyChanged();
    }

    public static void SetLightingMode(ArenaLightingMode mode)
    {
        EnsureLoaded();
        LightingMode = mode;
        PlayerPrefs.SetInt(PrefLightingMode, (int)LightingMode);
        NotifyChanged();
    }

    public static void CycleLightingMode()
    {
        EnsureLoaded();
        int next = ((int)LightingMode + 1) % 3;
        SetLightingMode((ArenaLightingMode)next);
    }

    public static string GetLightingModeLabel(ArenaLightingMode mode)
    {
        switch (mode)
        {
            case ArenaLightingMode.NeonNight: return "NÉON NUIT INTENSE";
            case ArenaLightingMode.TacticalDay: return "JOUR TACTIQUE CLAIR";
            default: return "NÉON CRÉPUSCULE (DA)";
        }
    }

    public static Key GetKey(BindableAction action)
    {
        EnsureLoaded();
        int idx = (int)action;
        if (idx < 0 || idx >= ActionCount) return Key.None;
        return ActiveBindings[idx];
    }

    public static void SetKey(BindableAction action, Key newKey)
    {
        EnsureLoaded();
        if (newKey == Key.None || newKey == Key.Escape) return;

        int targetIdx = (int)action;
        if (targetIdx < 0 || targetIdx >= ActionCount) return;

        Key previousKey = ActiveBindings[targetIdx];

        // Swap if another action already uses newKey so bindings never collide
        for (int i = 0; i < ActionCount; i++)
        {
            if (i != targetIdx && ActiveBindings[i] == newKey)
            {
                ActiveBindings[i] = previousKey;
                PlayerPrefs.SetInt(PrefKeyPrefix + i, (int)previousKey);
            }
        }

        ActiveBindings[targetIdx] = newKey;
        PlayerPrefs.SetInt(PrefKeyPrefix + targetIdx, (int)newKey);
        PlayerPrefs.Save();
        NotifyChanged();
    }

    public static void ResetDefaultKeys()
    {
        EnsureLoaded();
        for (int i = 0; i < ActionCount; i++)
        {
            ActiveBindings[i] = DefaultBindings[i];
            PlayerPrefs.SetInt(PrefKeyPrefix + i, (int)DefaultBindings[i]);
        }
        PlayerPrefs.Save();
        NotifyChanged();
    }

    public static string GetActionLabel(BindableAction action)
    {
        int idx = (int)action;
        return idx >= 0 && idx < ActionFrenchLabels.Length ? ActionFrenchLabels[idx] : action.ToString().ToUpperInvariant();
    }

    public static string GetKeyDisplayLabel(BindableAction action)
    {
        return FormatKeyName(GetKey(action));
    }

    public static string FormatKeyName(Key key)
    {
        if (key == Key.None) return "---";

        switch (key)
        {
            case Key.Space: return "ESPACE";
            case Key.LeftShift: return "MAJ G";
            case Key.RightShift: return "MAJ D";
            case Key.LeftCtrl: return "CTRL G";
            case Key.RightCtrl: return "CTRL D";
            case Key.LeftAlt: return "ALT G";
            case Key.RightAlt: return "ALT D";
            case Key.Tab: return "TAB";
            case Key.CapsLock: return "VERR MAJ";
            case Key.Enter: return "ENTRÉE";
            case Key.Backspace: return "RETOUR";
            case Key.UpArrow: return "FLÈCHE HAUT";
            case Key.DownArrow: return "FLÈCHE BAS";
            case Key.LeftArrow: return "FLÈCHE GAUCHE";
            case Key.RightArrow: return "FLÈCHE DROITE";
            case Key.Digit1: return "1";
            case Key.Digit2: return "2";
            case Key.Digit3: return "3";
            case Key.Digit4: return "4";
        }

        Keyboard kb = Keyboard.current;
        if (kb != null)
        {
            KeyControl ctrl = kb[key];
            if (ctrl != null && !string.IsNullOrWhiteSpace(ctrl.displayName))
            {
                return ctrl.displayName.Trim().ToUpperInvariant();
            }
        }

        return key.ToString().ToUpperInvariant();
    }

    public static bool IsActionHeld(Keyboard kb, BindableAction action)
    {
        if (kb == null) return false;
        Key key = GetKey(action);
        if (key == Key.None) return false;
        KeyControl ctrl = kb[key];
        return ctrl != null && ctrl.isPressed;
    }

    public static bool WasActionPressedThisFrame(Keyboard kb, BindableAction action)
    {
        if (kb == null) return false;
        Key key = GetKey(action);
        if (key == Key.None) return false;
        KeyControl ctrl = kb[key];
        return ctrl != null && ctrl.wasPressedThisFrame;
    }

    public static void ApplyAudioVolume()
    {
        ProceduralAudio.MasterSfxVolume = MasterVolume;
        if (MusicLoopsManager.Instance != null)
        {
            MusicLoopsManager.Instance.SetMusicVolume(MasterVolume);
        }
    }

    private static void NotifyChanged()
    {
        OnSettingsChanged?.Invoke();
    }
}
