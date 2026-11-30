using System;
using System.Collections;
using TMPro;
using UnityEngine;

/// <summary>
/// Art Bible — PolyRaid (Nocturne Sunset-Neon Tactical DA):
/// Inspired directly by the PolyRaid key-art illustration: deep smoky petrol-charcoal silhouettes (#12191E),
/// matte gunmetal blocks (#242B30), signature fiery Sunset-Neon Orange (#FF5E2B), horizontal solar-amber
/// lens flares (#FFA02E), crimson rim-alerts (#EB343B), and subtle cool night-teal contrast (#3CCBE0).
/// </summary>
public static class Palette
{
    // Core Surfaces (Nocturnal Petrol & Gunmetal)
    public static readonly Color SlateDark = new Color(0.071f, 0.098f, 0.118f, 0.94f);       // #12191E
    public static readonly Color SurfacePanel = new Color(0.141f, 0.169f, 0.188f, 0.92f);    // #242B30
    public static readonly Color SurfaceElevated = new Color(0.196f, 0.227f, 0.255f, 0.95f); // #323A41
    public static readonly Color ShadowBackdrop = new Color(0.039f, 0.055f, 0.067f, 0.84f);  // #0A0E11

    // Signature PolyRaid Sunset-Neon Accents
    public static readonly Color NeonOrange = new Color(1.000f, 0.369f, 0.169f, 1.00f);      // #FF5E2B (Logo & Rim Primary)
    public static readonly Color CombatAmber = new Color(1.000f, 0.627f, 0.180f, 1.00f);     // #FFA02E (Lens-Flare Gold)
    public static readonly Color DangerCrimson = new Color(0.922f, 0.204f, 0.231f, 1.00f);   // #EB343B (Rim Red / Critical)
    public static readonly Color AccentCyan = new Color(0.235f, 0.796f, 0.878f, 1.00f);      // #3CCBE0 (Cool Teal Contrast)
    public static readonly Color HealthEmerald = new Color(0.212f, 0.851f, 0.494f, 1.00f);   // #36D97E

    // Typography
    public static readonly Color NeutralLight = new Color(0.957f, 0.965f, 0.973f, 1.00f);    // #F4F6F8
    public static readonly Color MutedText = new Color(0.596f, 0.647f, 0.690f, 1.00f);       // #98A5B0

    private static TMP_FontAsset _cachedDisplayFont;
    private static TMP_FontAsset _cachedBodyFont;

    /// <summary>Condensed bold PolyRaid display font (Impact SDF), matching the Main Menu buttons.</summary>
    public static TMP_FontAsset DisplayFont
    {
        get
        {
            if (_cachedDisplayFont == null)
            {
                _cachedDisplayFont = Resources.Load<TMP_FontAsset>("Fonts & Materials/Impact SDF");
                if (_cachedDisplayFont == null) _cachedDisplayFont = BodyFont;
            }
            return _cachedDisplayFont;
        }
    }

    /// <summary>Clean technical sans-serif font (LiberationSans SDF) for small labels and keybinds.</summary>
    public static TMP_FontAsset BodyFont
    {
        get
        {
            if (_cachedBodyFont == null)
            {
                _cachedBodyFont = Resources.Load<TMP_FontAsset>("Fonts & Materials/LiberationSans SDF");
                if (_cachedBodyFont == null) _cachedBodyFont = TMP_Settings.defaultFontAsset;
            }
            return _cachedBodyFont;
        }
    }
}

public static class Ease
{
    public static float OutCubic(float t)
    {
        float inv = 1f - Mathf.Clamp01(t);
        return 1f - inv * inv * inv;
    }

    public static float OutBack(float t)
    {
        t = Mathf.Clamp01(t);
        const float c1 = 1.70158f;
        const float c3 = c1 + 1f;
        float tm1 = t - 1f;
        return 1f + c3 * tm1 * tm1 * tm1 + c1 * tm1 * tm1;
    }

    public static IEnumerator Tween(float duration, Action<float> apply, Func<float, float> ease, bool unscaled = true)
    {
        if (duration <= 0.0001f)
        {
            apply?.Invoke(1f);
            yield break;
        }

        Func<float, float> fn = ease ?? OutCubic;
        for (float t = 0f; t < 1f; t += (unscaled ? Time.unscaledDeltaTime : Time.deltaTime) / duration)
        {
            apply?.Invoke(fn(t));
            yield return null;
        }

        apply?.Invoke(1f);
    }
}
