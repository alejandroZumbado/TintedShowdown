using UnityEditor;
using UnityEditor.Android;
using UnityEditor.Build;
using UnityEngine;

/// <summary>
/// Asigna el icono de la app (variante G "mira neón", elegida por Alejandro 2026-12-16)
/// en Player Settings: icono por defecto + Android legacy, round y adaptive.
/// Fuentes y generador: docs/store/graphics (make_icon.py). Idempotente: se puede re-correr.
/// Headless: -executeMethod AppIconSetup.ApplyHeadless
/// </summary>
public static class AppIconSetup
{
    const string Dir = "Assets/UI/AppIcon/";
    const string Legacy = Dir + "icon_legacy.png";
    const string Round = Dir + "icon_round.png";
    const string AdaptiveBg = Dir + "icon_adaptive_bg.png";
    const string AdaptiveFg = Dir + "icon_adaptive_fg.png";

    [MenuItem("Tinted Showdown/Apply App Icon")]
    public static void Apply()
    {
        var legacy = Load(Legacy);
        var round = Load(Round);
        var bg = Load(AdaptiveBg);
        var fg = Load(AdaptiveFg);

        // Icono por defecto (PC/WebGL y respaldo de cualquier plataforma sin icono propio).
        PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { legacy }, IconKind.Any);

        // Legacy/Round están marcados obsoletos en Unity 6.3, pero minSdk es 25 y Android < 8 (API 26)
        // no usa adaptive: se siguen llenando para esos teléfonos. Quitar si minSdk sube a 26+.
#pragma warning disable CS0618
        SetAll(AndroidPlatformIconKind.Legacy, legacy);
        SetAll(AndroidPlatformIconKind.Round, round);
#pragma warning restore CS0618
        SetAll(AndroidPlatformIconKind.Adaptive, bg, fg); // orden de capas en Unity: background, foreground

        AssetDatabase.SaveAssets();
        Debug.Log("[AppIconSetup] Iconos aplicados (default + Android legacy/round/adaptive).");
    }

    /// <summary>Versión para -batchmode: sale con código 1 si algo falla (no falla en silencio).</summary>
    public static void ApplyHeadless()
    {
        try
        {
            Apply();
        }
        catch (System.Exception e)
        {
            Debug.LogError("[AppIconSetup] " + e);
            EditorApplication.Exit(1);
        }
    }

    /// <summary>Unity pide una textura por densidad (mdpi…xxxhdpi); se usa la misma y Unity la escala.</summary>
    static void SetAll(PlatformIconKind kind, params Texture2D[] layers)
    {
        var icons = PlayerSettings.GetPlatformIcons(NamedBuildTarget.Android, kind);
        foreach (var icon in icons)
            icon.SetTextures(layers);
        PlayerSettings.SetPlatformIcons(NamedBuildTarget.Android, kind, icons);
    }

    static Texture2D Load(string path)
    {
        AssetDatabase.ImportAsset(path);
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        if (tex == null)
            throw new System.IO.FileNotFoundException("Falta la textura del icono", path);
        return tex;
    }
}
