using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Small builders for overlays made by code (privacy dialog, invite panel), themed like the
/// lobby (SalpiconTheme). Built by code instead of wired in GameMenu.unity so they need no
/// Setup All step and only exist where they're used.
/// </summary>
public static class RuntimeUi
{
    /// <summary>Screen-space canvas scaled like LobbyCanvas (TintedShowdownSetup.ApplyLandscapeScaler).</summary>
    public static GameObject CreateOverlayCanvas(string name, int sortingOrder)
    {
        var go = new GameObject(name);
        var canvas = go.AddComponent<Canvas>();
        canvas.renderMode   = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = sortingOrder;

        var scaler = go.AddComponent<CanvasScaler>();
        scaler.uiScaleMode         = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight  = 1f;
        go.AddComponent<GraphicRaycaster>();
        return go;
    }

    /// <remarks>Height >= 76 px: the 9-slice button sprite has 74 px of top+bottom border.</remarks>
    public static Button MakeButton(Transform parent, string label, Vector2 position, Vector2 size, float fontSize,
                                    Color32 color, Action onClick)
    {
        var image = new GameObject(label).AddComponent<Image>();
        image.transform.SetParent(parent, false);
        image.rectTransform.sizeDelta        = size;
        image.rectTransform.anchoredPosition = position;

        TextMeshProUGUI text = MakeText(image.transform, label, Vector2.zero, size, fontSize);
        SalpiconTheme.StyleButton(image, color, text, fontSize);

        var button = image.gameObject.AddComponent<Button>();
        button.onClick.AddListener(() => onClick());
        return button;
    }

    public static TextMeshProUGUI MakeText(Transform parent, string content, Vector2 position, Vector2 size, float fontSize)
    {
        var text = new GameObject("Text").AddComponent<TextMeshProUGUI>();
        text.transform.SetParent(parent, false);
        text.text          = content;
        text.fontSize      = fontSize;
        text.color         = SalpiconTheme.Ink;
        text.alignment     = TextAlignmentOptions.Center;
        text.raycastTarget = false;
        text.rectTransform.sizeDelta        = size;
        text.rectTransform.anchoredPosition = position;
        return text;
    }

    public static void Stretch(RectTransform rect, Transform parent)
    {
        rect.SetParent(parent, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }
}
