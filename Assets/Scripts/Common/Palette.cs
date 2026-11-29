using System;
using System.Collections;
using UnityEngine;

/// <summary>
/// Art Bible — PolyRaid (Tactical LowPoly Daylight Arena):
/// Crisp geometric low-poly silhouettes under bright daylight skies, paired with a dark slate tactical HUD
/// punctuated by electric cyan team/info accents, combat amber highlights, emerald health, and crimson alerts.
/// </summary>
public static class Palette
{
    public static readonly Color SlateDark = new Color(0.086f, 0.106f, 0.133f, 0.92f);     // #161B22
    public static readonly Color SurfacePanel = new Color(0.118f, 0.149f, 0.200f, 0.88f);  // #1E2633
    public static readonly Color AccentCyan = new Color(0.173f, 0.898f, 1.000f, 1.00f);    // #2CE5FF
    public static readonly Color CombatAmber = new Color(1.000f, 0.690f, 0.125f, 1.00f);   // #FFB020
    public static readonly Color DangerCrimson = new Color(0.922f, 0.231f, 0.353f, 1.00f); // #EB3B5A
    public static readonly Color HealthEmerald = new Color(0.149f, 0.871f, 0.506f, 1.00f); // #26DE81
    public static readonly Color NeutralLight = new Color(0.945f, 0.961f, 0.976f, 1.00f);  // #F1F5F9
    public static readonly Color MutedText = new Color(0.620f, 0.675f, 0.745f, 1.00f);     // #9EACBE
    public static readonly Color ShadowBackdrop = new Color(0.051f, 0.067f, 0.090f, 0.78f);// #0D1117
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
