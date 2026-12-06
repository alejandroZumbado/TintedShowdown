using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// "Salpicón" UI theme (chosen by Alejandro 2026-12-05): light paper background with
/// paint splats, thick ink outlines + hard ink shadow, the 4 game colors as accents,
/// Lilita One for display text.
///
/// Single source of truth for colors, sprites and the font, shared by the editor setup
/// (SalpiconThemeSetup, which restyles the scene/prefab UI) and by UI built at runtime
/// (PrivacyConsentDialog). Assets live under Resources/UI/Salpicon so runtime code can
/// load them without scene references.
/// </summary>
public static class SalpiconTheme
{
    public const string ResourcesFolder = "UI/Salpicon";

    // ── Palette ── (keep in sync with the mockup: side-session notes, A_salpicon.png)
    public static readonly Color32 Ink    = new Color32(27, 26, 51, 255);   // outlines, dark text
    public static readonly Color32 Paper  = new Color32(238, 241, 246, 255); // panel background
    public static readonly Color32 Muted  = new Color32(107, 108, 133, 255); // secondary text
    public static readonly Color32 White  = new Color32(255, 255, 255, 255);

    public static readonly Color32 Red    = new Color32(232, 65, 60, 255);
    public static readonly Color32 Blue   = new Color32(47, 125, 246, 255);
    public static readonly Color32 Green  = new Color32(34, 184, 100, 255);
    public static readonly Color32 Yellow = new Color32(255, 198, 41, 255);

    /// <summary>Game colors indexed by the color enum (Red=0, Blue=1, Green=2, Yellow=3).</summary>
    public static readonly Color32[] GameColors = { Red, Blue, Green, Yellow };

    // ── Sprite names inside ResourcesFolder ──
    public const string ButtonSprite     = "btn";        // 9-slice, white fill + ink border + shadow
    public const string FieldSprite      = "field";      // 9-slice, white fill + ink border, no shadow
    public const string LogoSprite       = "logo";
    public const string BodyIconSprite   = "icon_body";
    public const string WeaponIconSprite = "icon_weapon";
    public const string DiscSprite       = "disc";       // plain white circle (timer fill)
    public const string RingSprite       = "ring";       // white circle with ink border (timer back)
    public const string SplatSpritePrefix = "splat";     // splat0..splat3, white (tinted per corner)

    public const string FontAssetName = "LilitaOne SDF";

    /// <summary>Loads a theme sprite; logs and returns null if it's missing (UI still works, just unstyled).</summary>
    public static Sprite LoadSprite(string name)
    {
        var sprite = Resources.Load<Sprite>($"{ResourcesFolder}/{name}");
        if (sprite == null) Debug.LogWarning($"[SalpiconTheme] Sprite '{name}' not found in Resources/{ResourcesFolder}");
        return sprite;
    }

    /// <summary>
    /// Display font, or null when the font asset wasn't generated yet (needs the TTF,
    /// see SalpiconThemeSetup.EnsureFontAsset) — callers then keep TMP's default font.
    /// </summary>
    public static TMP_FontAsset LoadFont() => Resources.Load<TMP_FontAsset>($"{ResourcesFolder}/{FontAssetName}");

    /// <summary>Text color readable on top of <paramref name="background"/>: ink on light (yellow/white), white on the rest.</summary>
    public static Color32 TextOn(Color32 background)
    {
        // Perceived luminance; yellow (~0.78) and white/paper land above the cut, red/blue/green below.
        float lum = (0.299f * background.r + 0.587f * background.g + 0.114f * background.b) / 255f;
        return lum > 0.65f ? Ink : White;
    }

    /// <summary>Applies the chunky outlined-button look to an existing Image (+ optional label).</summary>
    public static void StyleButton(Image image, Color32 fill, TMP_Text label, float fontSize)
    {
        if (image != null)
        {
            image.sprite = LoadSprite(ButtonSprite);
            image.type   = Image.Type.Sliced;
            image.color  = fill;
        }
        if (label != null) StyleText(label, TextOn(fill), fontSize);
    }

    /// <summary>Applies the display font (if available) and color to a text.</summary>
    public static void StyleText(TMP_Text text, Color32 color, float fontSize)
    {
        if (text == null) return;
        var font = LoadFont();
        if (font != null) text.font = font;
        text.color     = color;
        text.fontSize  = fontSize;
        // Lilita is already heavy (faux-bold just smears it); the fallback font needs Bold.
        text.fontStyle = font != null ? FontStyles.Normal : FontStyles.Bold;
    }
}
