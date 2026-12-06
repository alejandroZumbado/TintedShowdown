// Applies the "Salpicón" UI theme (see SalpiconTheme) to the lobby canvas, the Arena HUD
// (Canvas.prefab + its scene instance) and the Player prefab's world-space labels.
//
// Called from TintedShowdownSetup (Setup All). Restyles what already exists, found by
// name, instead of rebuilding — same idempotent "Ensure" idea as the rest of the setup:
// every run re-applies the same values, so it's safe to re-run, and any button wiring /
// serialized LobbyUIManager references are left untouched.

using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.UI;

public static class SalpiconThemeSetup
{
    private const string SpriteFolder  = "Assets/Resources/" + SalpiconTheme.ResourcesFolder;
    private const string FontAssetPath = SpriteFolder + "/" + SalpiconTheme.FontAssetName + ".asset";
    // Outside Resources on purpose: the font asset references it, so it's still included
    // in builds, but it isn't shipped twice. OFL license (Google Fonts), free to bundle.
    private const string FontTtfPath   = "Assets/UI/Fonts/LilitaOne-Regular.ttf";

    // 9-slice borders (left, bottom, right, top) in px of the 128x128 source PNGs.
    // btn has the hard shadow on the right/bottom, hence the bigger right/bottom borders.
    private static readonly Dictionary<string, Vector4> SpriteBorders = new()
    {
        { SalpiconTheme.ButtonSprite, new Vector4(34, 40, 40, 34) },
        { SalpiconTheme.FieldSprite,  new Vector4(32, 32, 32, 32) },
    };

    private static readonly string[] LobbyPanelNames =
        { "MenuPanel", "CreatePanel", "WaitPanel", "WinPanel", "NamePanel", "HistoryPanel" };

    // Button fill per GameObject name. Anything not listed gets the neutral white look.
    // Blue = main/online action, yellow = solo, green = join (the 4 game colors as accents).
    private static readonly Dictionary<string, Color32> ButtonColors = new()
    {
        { "BtnShowCreate",  SalpiconTheme.Blue },
        { "BtnCreate",      SalpiconTheme.Blue },
        { "BtnConfirmName", SalpiconTheme.Blue },
        { "BtnPlayAgain",   SalpiconTheme.Blue },
        { "BtnPlaySolo",    SalpiconTheme.Yellow },
        { "BtnJoinConfirm", SalpiconTheme.Green },
    };

    // ─── Assets ───────────────────────────────────────────────────────────────

    /// <summary>
    /// Imports the theme PNGs as UI sprites (with 9-slice borders) and creates the TMP
    /// font asset. Must run before any Apply* so the sprites/font can be loaded.
    /// </summary>
    public static void EnsureAssets()
    {
        AssetDatabase.Refresh(); // the PNGs/TTF may have been added while the Editor was closed
        EnsureSpriteImports();
        EnsureFontAsset();
    }

    private static void EnsureSpriteImports()
    {
        foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { SpriteFolder }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (AssetImporter.GetAtPath(path) is not TextureImporter importer) continue;

            string name = System.IO.Path.GetFileNameWithoutExtension(path);
            Vector4 border = SpriteBorders.TryGetValue(name, out var b) ? b : Vector4.zero;

            bool alreadyOk = importer.textureType == TextureImporterType.Sprite
                             && importer.spriteImportMode == SpriteImportMode.Single
                             && !importer.mipmapEnabled
                             && importer.alphaIsTransparency
                             && importer.spriteBorder == border;
            if (alreadyOk) continue;

            importer.textureType         = TextureImporterType.Sprite;
            importer.spriteImportMode    = SpriteImportMode.Single;
            importer.mipmapEnabled       = false; // screen-space UI, always drawn ~1:1
            importer.alphaIsTransparency = true;  // avoids dark fringes on the anti-aliased edges
            importer.spriteBorder        = border;
            importer.SaveAndReimport();
            Debug.Log($"[Theme] Sprite import configured: {path}");
        }
    }

    private static void EnsureFontAsset()
    {
        if (AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontAssetPath) != null) return;

        var font = AssetDatabase.LoadAssetAtPath<Font>(FontTtfPath);
        if (font == null)
        {
            // Not fatal: every Style* call keeps TMP's default font when this is missing.
            Debug.LogWarning($"[Theme] {FontTtfPath} missing — UI keeps the default TMP font. " +
                             "Add LilitaOne-Regular.ttf (Google Fonts, OFL) and re-run Setup All.");
            return;
        }

        // Dynamic atlas: glyphs (ñ, á, ¿, ¡...) get added on demand, no fixed character set to maintain.
        var asset = TMP_FontAsset.CreateFontAsset(font, 90, 9, GlyphRenderMode.SDFAA, 1024, 1024,
                                                  AtlasPopulationMode.Dynamic);
        if (asset == null)
        {
            Debug.LogError($"[Theme] TMP could not create a font asset from {FontTtfPath}");
            return;
        }
        asset.name = SalpiconTheme.FontAssetName;
        AssetDatabase.CreateAsset(asset, FontAssetPath);

        // Atlas texture + material are created in memory only: they must be stored as
        // sub-assets, otherwise the saved font asset loses them on the next domain reload.
        asset.atlasTextures[0].name = SalpiconTheme.FontAssetName + " Atlas";
        asset.material.name         = SalpiconTheme.FontAssetName + " Material";
        AssetDatabase.AddObjectToAsset(asset.atlasTextures[0], asset);
        AssetDatabase.AddObjectToAsset(asset.material, asset);
        AssetDatabase.SaveAssets();
        Debug.Log($"[Theme] Font asset created: {FontAssetPath}");
    }

    // ─── Lobby (GameMenu.unity) ───────────────────────────────────────────────

    /// <summary>Restyles every panel, button, input and text under LobbyCanvas.</summary>
    public static void ApplyToLobbyCanvas(GameObject canvasGO)
    {
        if (canvasGO == null) return;

        foreach (string panelName in LobbyPanelNames)
        {
            var panel = canvasGO.transform.Find(panelName);
            if (panel != null) EnsureBackdrop(panel);
        }

        var menuPanel = canvasGO.transform.Find("MenuPanel");
        if (menuPanel != null) EnsureMenuLayout(menuPanel);

        // Before the button pass below: button label size is derived from the final height.
        var winPanel = canvasGO.transform.Find("WinPanel");
        if (winPanel != null) EnsureWinScreen(winPanel, canvasGO.GetComponent<LobbyUIManager>());

        foreach (var button in canvasGO.GetComponentsInChildren<Button>(true))
            StyleLobbyButton(button);

        foreach (var input in canvasGO.GetComponentsInChildren<TMP_InputField>(true))
            StyleInput(input);

        foreach (var text in canvasGO.GetComponentsInChildren<TMP_Text>(true))
            if (IsPlainLabel(text)) SalpiconTheme.StyleText(text, SalpiconTheme.Ink, Mathf.Max(text.fontSize, 30));

        StyleErrorToast(canvasGO.transform.Find("ErrorToast"));

        StyleWinTexts(winPanel);

        Debug.Log("[Theme] LobbyCanvas styled (Salpicón)");
    }

    // Panel Image is turned off and replaced by a "Backdrop" child: the panel itself stays
    // inside the safe area (content clear of the notch) while the backdrop bleeds to the
    // screen edges (SafeAreaBleed) — fixes the strip of sky seen on the phone.
    private static void EnsureBackdrop(Transform panel)
    {
        var panelImage = panel.GetComponent<Image>();
        if (panelImage != null) panelImage.enabled = false;

        var backdrop = FindOrCreateChild(panel, "Backdrop");
        backdrop.SetSiblingIndex(0); // drawn behind all panel content
        var image = backdrop.gameObject.EnsureComponent<Image>();
        image.sprite        = null;
        image.color         = SalpiconTheme.Paper;
        image.raycastTarget = true; // keeps blocking taps on whatever is behind the panel, like the old panel Image
        backdrop.gameObject.EnsureComponent<SafeAreaBleed>();
        Stretch((RectTransform)backdrop);

        // One splat per corner, pushed ~30% off-screen so they frame the content without covering it.
        var corners = new[] { new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, 0), new Vector2(1, 0) };
        for (int i = 0; i < 4; i++)
        {
            var splat = FindOrCreateChild(backdrop, $"Splat{i}");
            var splatImage = splat.gameObject.EnsureComponent<Image>();
            splatImage.sprite         = SalpiconTheme.LoadSprite(SalpiconTheme.SplatSpritePrefix + i);
            splatImage.color          = SalpiconTheme.GameColors[i];
            splatImage.raycastTarget  = false;
            splatImage.preserveAspect = true;

            var rt = (RectTransform)splat;
            rt.anchorMin = rt.anchorMax = rt.pivot = corners[i];
            rt.sizeDelta = new Vector2(560, 500);
            rt.anchoredPosition = new Vector2(corners[i].x > 0 ? 160 : -160, corners[i].y > 0 ? 140 : -140);
        }
    }

    // Mockup layout: logo, then [Crear sala | Jugar solo], then [código | Entrar | Historial].
    // Existing buttons are re-parented into rows (their OnClick wiring travels with them).
    private static void EnsureMenuLayout(Transform menuPanel)
    {
        var content = menuPanel.Find("MenuContent");
        if (content == null)
        {
            Debug.LogWarning("[Theme] MenuPanel/MenuContent not found — menu layout left as-is");
            return;
        }

        var contentRt = (RectTransform)content;
        contentRt.sizeDelta = new Vector2(1080, contentRt.sizeDelta.y);
        var vlg = content.GetComponent<VerticalLayoutGroup>();
        if (vlg != null) vlg.spacing = 28;

        content.Find("Title")?.gameObject.SetActive(false);   // replaced by the logo image
        content.Find("Divider")?.gameObject.SetActive(false); // the rows already separate online/solo

        var logo = FindOrCreateChild(content, "Logo");
        logo.SetSiblingIndex(0);
        var logoImage = logo.gameObject.EnsureComponent<Image>();
        logoImage.sprite         = SalpiconTheme.LoadSprite(SalpiconTheme.LogoSprite);
        logoImage.color          = Color.white;
        logoImage.preserveAspect = true;
        logoImage.raycastTarget  = false;
        ((RectTransform)logo).sizeDelta = new Vector2(1000, 310);

        var rowMain = EnsureRow(content, "RowMain", 1, new Vector2(1040, 112));
        MoveInto(menuPanel, "BtnShowCreate", rowMain, new Vector2(500, 112));
        MoveInto(menuPanel, "BtnPlaySolo",   rowMain, new Vector2(500, 112));

        var rowJoin = EnsureRow(content, "RowJoin", 2, new Vector2(1040, 96));
        MoveInto(menuPanel, "JoinCodeInput",  rowJoin, new Vector2(440, 96));
        MoveInto(menuPanel, "BtnJoinConfirm", rowJoin, new Vector2(260, 96));
        MoveInto(menuPanel, "BtnHistory",     rowJoin, new Vector2(280, 96));

        // "Historial de Partidas" doesn't fit the shorter button; the panel title keeps the full name.
        var historyLabel = rowJoin.Find("BtnHistory")?.GetComponentInChildren<TMP_Text>(true);
        if (historyLabel != null) historyLabel.text = "Historial";
    }

    // ─── Win screen ──────────────────────────────────────────────────────────
    // Layout (ref 1920x1080): big splat in the winner's color (tinted at runtime by
    // WinScreenFx) behind a white "¡Ganaste!" headline with an ink hard shadow; the
    // server's "¡X ganó!" message on a white pill; buttons side by side underneath.
    private static readonly Vector2 WinHeadlinePos = new(0, 250);
    private static readonly Vector2 WinMessagePos  = new(0, 50);
    private static readonly Vector2 WinLeftSlot    = new(-270, -210);
    private static readonly Vector2 WinRightSlot   = new(270, -210);
    private static readonly Vector2 WinButtonSize  = new(480, 112);

    private static void EnsureWinScreen(Transform winPanel, LobbyUIManager lobbyUI)
    {
        // Corner splats compete with the big central one on this screen.
        var backdrop = winPanel.Find("Backdrop");
        if (backdrop != null)
            for (int i = 0; i < 4; i++) backdrop.Find($"Splat{i}")?.gameObject.SetActive(false);

        var splat = FindOrCreateChild(winPanel, "WinSplat");
        splat.SetSiblingIndex(1); // right after Backdrop, behind everything else
        var splatImage = splat.gameObject.EnsureComponent<Image>();
        splatImage.sprite         = SalpiconTheme.LoadSprite(SalpiconTheme.SplatSpritePrefix + "0");
        splatImage.color          = SalpiconTheme.Blue; // placeholder; WinScreenFx sets the winner's color
        splatImage.preserveAspect = true;
        splatImage.raycastTarget  = false;
        PlaceCentered(splat, new Vector2(0, 120), new Vector2(900, 810));

        var headline = FindOrCreateChild(winPanel, "Headline");
        headline.SetSiblingIndex(2);
        PlaceCentered(headline, WinHeadlinePos, new Vector2(1400, 190));
        var shadow = MakeHeadlineText(headline, "Shadow", SalpiconTheme.Ink, new Vector2(9, -10));
        var front  = MakeHeadlineText(headline, "Text",   SalpiconTheme.White, Vector2.zero);

        var pill = FindOrCreateChild(winPanel, "WinnerPill");
        pill.SetSiblingIndex(3);
        var pillImage = pill.gameObject.EnsureComponent<Image>();
        pillImage.sprite        = SalpiconTheme.LoadSprite(SalpiconTheme.ButtonSprite);
        pillImage.type          = Image.Type.Sliced;
        pillImage.color         = SalpiconTheme.White;
        pillImage.raycastTarget = false;
        PlaceCentered(pill, WinMessagePos, new Vector2(1060, 140));

        Place(winPanel, "WinnerText",    WinMessagePos, new Vector2(1000, 120));
        // Host sees "Jugar de nuevo" on the left; guests see the "waiting for host" text there instead.
        Place(winPanel, "BtnPlayAgain",  WinLeftSlot,  WinButtonSize);
        Place(winPanel, "WaitHostText",  WinLeftSlot,  WinButtonSize);
        Place(winPanel, "BtnBackToMenu", WinRightSlot, WinButtonSize);

        var fx = winPanel.gameObject.EnsureComponent<WinScreenFx>();
        var fxSo = new SerializedObject(fx);
        fxSo.FindProperty("splat").objectReferenceValue          = splatImage;
        fxSo.FindProperty("headline").objectReferenceValue       = front;
        fxSo.FindProperty("headlineShadow").objectReferenceValue = shadow;
        fxSo.ApplyModifiedProperties();

        if (lobbyUI != null)
        {
            var uiSo = new SerializedObject(lobbyUI);
            uiSo.FindProperty("winScreenFx").objectReferenceValue = fx;
            uiSo.ApplyModifiedProperties();
        }
    }

    private static TMP_Text MakeHeadlineText(Transform parent, string name, Color32 color, Vector2 offset)
    {
        var text = FindOrCreateChild(parent, name).gameObject.EnsureComponent<TextMeshProUGUI>();
        text.text          = "¡Ganaste!"; // editor preview; WinScreenFx sets the real title
        text.alignment     = TextAlignmentOptions.Center;
        text.raycastTarget = false;
        SalpiconTheme.StyleText(text, color, 150);
        Stretch(text.rectTransform);
        text.rectTransform.anchoredPosition = offset;
        return text;
    }

    // Runs after the generic "plain label" pass, which would otherwise repaint these ink.
    private static void StyleWinTexts(Transform winPanel)
    {
        if (winPanel == null) return;
        // Explicit null checks, not ?.: a missing component is a Unity "fake null" in the Editor.
        var shadow = winPanel.Find("Headline/Shadow");
        if (shadow != null && shadow.TryGetComponent(out TMP_Text shadowText))
            SalpiconTheme.StyleText(shadowText, SalpiconTheme.Ink, 150);
        var front = winPanel.Find("Headline/Text");
        if (front != null && front.TryGetComponent(out TMP_Text frontText))
            SalpiconTheme.StyleText(frontText, SalpiconTheme.White, 150);

        var winnerTf = winPanel.Find("WinnerText");
        if (winnerTf != null && winnerTf.TryGetComponent(out TMP_Text winner))
        {
            // Can list several winners: auto-size inside the pill.
            SalpiconTheme.StyleText(winner, SalpiconTheme.Ink, 52);
            winner.enableAutoSizing = true;
            winner.fontSizeMin = 26;
            winner.fontSizeMax = 52;
        }
        var waitTf = winPanel.Find("WaitHostText");
        if (waitTf != null && waitTf.TryGetComponent(out TMP_Text wait))
        {
            SalpiconTheme.StyleText(wait, SalpiconTheme.Muted, 30);
            wait.enableAutoSizing = true;
            wait.fontSizeMin = 20;
            wait.fontSizeMax = 30;
        }
    }

    private static void Place(Transform panel, string childName, Vector2 pos, Vector2 size)
    {
        var child = panel.Find(childName);
        if (child == null) { Debug.LogWarning($"[Theme] {panel.name}/{childName} not found — skipped"); return; }
        PlaceCentered(child, pos, size);
    }

    private static void PlaceCentered(Transform t, Vector2 pos, Vector2 size)
    {
        var rt = (RectTransform)t;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
    }

    private static Transform EnsureRow(Transform parent, string name, int siblingIndex, Vector2 size)
    {
        var row = FindOrCreateChild(parent, name);
        row.SetSiblingIndex(siblingIndex);
        ((RectTransform)row).sizeDelta = size;
        var hlg = row.gameObject.EnsureComponent<HorizontalLayoutGroup>();
        hlg.spacing                = 22;
        hlg.childAlignment         = TextAnchor.MiddleCenter;
        hlg.childControlWidth      = false; // children keep the sizes set in MoveInto
        hlg.childControlHeight     = false;
        hlg.childForceExpandWidth  = false;
        hlg.childForceExpandHeight = false;
        return row;
    }

    // Deep search: the element may still sit directly in MenuContent (first run) or
    // already be in the row (re-run) — both end up in the same place, in call order.
    private static void MoveInto(Transform searchRoot, string name, Transform row, Vector2 size)
    {
        var target = searchRoot.GetComponentsInChildren<RectTransform>(true).FirstOrDefault(t => t.name == name);
        if (target == null)
        {
            Debug.LogWarning($"[Theme] {name} not found under {searchRoot.name} — skipped");
            return;
        }
        target.SetParent(row, false);
        target.SetAsLastSibling();
        target.sizeDelta = size;
    }

    private static void StyleLobbyButton(Button button)
    {
        var fill  = ButtonColors.TryGetValue(button.name, out var c) ? c : SalpiconTheme.White;
        var image = button.GetComponent<Image>();
        var label = button.GetComponentInChildren<TMP_Text>(true);
        float height = ((RectTransform)button.transform).rect.height;
        // Label size follows button height so the short 76 px buttons and the big 112 px ones both read well.
        SalpiconTheme.StyleButton(image, fill, label, Mathf.Clamp(height * 0.36f, 26, 42));
    }

    private static void StyleInput(TMP_InputField input)
    {
        var image = input.GetComponent<Image>();
        if (image != null)
        {
            image.sprite = SalpiconTheme.LoadSprite(SalpiconTheme.FieldSprite);
            image.type   = Image.Type.Sliced;
            image.color  = SalpiconTheme.White;
        }
        if (input.textViewport != null)
        {
            // Inner padding clears the 6 px ink border of the field sprite.
            input.textViewport.offsetMin = new Vector2(22, 8);
            input.textViewport.offsetMax = new Vector2(-22, -8);
        }
        if (input.textComponent != null)
        {
            SalpiconTheme.StyleText(input.textComponent, SalpiconTheme.Ink, 32);
            input.textComponent.alignment = TextAlignmentOptions.Left;
            input.textComponent.verticalAlignment = VerticalAlignmentOptions.Middle;
        }
        if (input.placeholder is TMP_Text placeholder)
        {
            SalpiconTheme.StyleText(placeholder, SalpiconTheme.Muted, 30);
            placeholder.alignment = TextAlignmentOptions.Left;
            placeholder.verticalAlignment = VerticalAlignmentOptions.Middle;
        }
    }

    private static void StyleErrorToast(Transform toast)
    {
        if (toast == null) return;
        var image = toast.GetComponent<Image>();
        if (image != null)
        {
            image.sprite = SalpiconTheme.LoadSprite(SalpiconTheme.ButtonSprite);
            image.type   = Image.Type.Sliced;
            image.color  = SalpiconTheme.Red;
        }
        var label = toast.Find("Label")?.GetComponent<TMP_Text>();
        if (label != null) SalpiconTheme.StyleText(label, SalpiconTheme.White, 28);
    }

    // Texts not owned by a button/input/toast (those get their own colors above).
    private static bool IsPlainLabel(TMP_Text text)
        => text.GetComponentInParent<Button>(true) == null
           && text.GetComponentInParent<TMP_InputField>(true) == null
           && !HasAncestor(text.transform, "ErrorToast");

    // ─── Arena HUD (Canvas.prefab and its Arena.unity instance) ──────────────

    /// <summary>
    /// Styles the 8 color buttons (chunky colored tiles with a body/weapon icon), adds the
    /// "Tu cuerpo"/"Tu arma" headers and restyles the round timer.
    /// </summary>
    public static void ApplyToHudCanvas(GameObject root)
    {
        if (root == null) return;
        StyleColorGroup(root.transform, "UIChangeColor", SalpiconTheme.BodyIconSprite,   "Tu cuerpo", anchorRight: false);
        StyleColorGroup(root.transform, "UIAttackColor", SalpiconTheme.WeaponIconSprite, "Tu arma",   anchorRight: true);
        StyleTimer(root.transform);

        // On a scene prefab instance, script edits are NOT saved unless recorded as
        // overrides: the scene kept stale ones (200 px cells) and the HUD overflowed the
        // screen on the phone (2026-12-05). Recording writes the themed values instead.
        if (PrefabUtility.IsPartOfPrefabInstance(root))
            foreach (var component in root.GetComponentsInChildren<Component>(true))
                if (component != null) PrefabUtility.RecordPrefabInstancePropertyModifications(component);

        Debug.Log($"[Theme] HUD styled under '{root.name}'");
    }

    private const float HudCell    = 150f; // ~100 px on a 720p-tall phone: comfortable thumb target
    private const float HudSpacing = 18f;
    private const float HudMargin  = 36f;

    private static void StyleColorGroup(Transform root, string groupName, string iconSprite, string header, bool anchorRight)
    {
        var group = root.Find(groupName) as RectTransform;
        if (group == null)
        {
            Debug.LogWarning($"[Theme] {groupName} not found under {root.name} — skipped");
            return;
        }

        // Theme owns the HUD layout now, so this overrides ApplyCornerLayout's 70 px grid.
        float x = anchorRight ? 1f : 0f;
        group.anchorMin = group.anchorMax = group.pivot = new Vector2(x, 0f);
        group.anchoredPosition = new Vector2(anchorRight ? -HudMargin : HudMargin, HudMargin);
        var grid = group.GetComponent<GridLayoutGroup>();
        if (grid != null)
        {
            grid.cellSize = new Vector2(HudCell, HudCell);
            grid.spacing  = new Vector2(HudSpacing, HudSpacing);
        }
        group.sizeDelta = new Vector2(HudCell * 2 + HudSpacing, HudCell * 2 + HudSpacing);

        var colorIndex = new Dictionary<string, int> { { "Red", 0 }, { "Blue", 1 }, { "Green", 2 }, { "Yellow", 3 } };
        foreach (var button in group.GetComponentsInChildren<Button>(true))
        {
            if (!colorIndex.TryGetValue(button.name, out int idx)) continue;
            Color32 fill = SalpiconTheme.GameColors[idx];

            // Color name stays (small, at the bottom) next to the icon: it's what lets
            // color-blind players tell the 4 buttons apart.
            var label = button.GetComponentInChildren<TMP_Text>(true);
            SalpiconTheme.StyleButton(button.GetComponent<Image>(), fill, label, 26);
            if (label != null)
            {
                var lrt = label.rectTransform;
                lrt.anchorMin = new Vector2(0, 0.08f);
                lrt.anchorMax = new Vector2(1, 0.36f);
                lrt.offsetMin = lrt.offsetMax = Vector2.zero;
                label.alignment = TextAlignmentOptions.Center;
                label.raycastTarget = false;
            }

            var icon = FindOrCreateChild(button.transform, "Icon");
            var iconImage = icon.gameObject.EnsureComponent<Image>();
            iconImage.sprite         = SalpiconTheme.LoadSprite(iconSprite);
            iconImage.color          = SalpiconTheme.TextOn(fill);
            iconImage.preserveAspect = true;
            iconImage.raycastTarget  = false;
            var irt = (RectTransform)icon;
            irt.anchorMin = irt.anchorMax = new Vector2(0.5f, 0.64f);
            irt.pivot     = new Vector2(0.5f, 0.5f);
            irt.sizeDelta = new Vector2(70, 70);
            irt.anchoredPosition = Vector2.zero;
        }

        // Header pill above the grid. Sibling of the group (not a child): a child would be
        // laid out as a 5th grid cell.
        var headerTf = FindOrCreateChild(root, groupName + "Header");
        var headerRt = (RectTransform)headerTf;
        headerRt.anchorMin = headerRt.anchorMax = headerRt.pivot = new Vector2(x, 0f);
        headerRt.sizeDelta = new Vector2(240, 62);
        headerRt.anchoredPosition = new Vector2(anchorRight ? -HudMargin : HudMargin,
                                                HudMargin + group.sizeDelta.y + 16);
        var headerImage = headerTf.gameObject.EnsureComponent<Image>();
        headerImage.sprite        = SalpiconTheme.LoadSprite(SalpiconTheme.ButtonSprite);
        headerImage.type          = Image.Type.Sliced;
        headerImage.color         = SalpiconTheme.Paper;
        headerImage.raycastTarget = false;

        var headerText = FindOrCreateChild(headerTf, "Text").gameObject.EnsureComponent<TextMeshProUGUI>();
        headerText.text          = header;
        headerText.alignment     = TextAlignmentOptions.Center;
        headerText.raycastTarget = false;
        SalpiconTheme.StyleText(headerText, SalpiconTheme.Ink, 32);
        Stretch(headerText.rectTransform);
        headerText.rectTransform.offsetMax = new Vector2(-6, -2); // leave room for the shadow
    }

    // Timer = yellow radial fill on top of a paper disc with an ink ring ("TimerBack").
    private static void StyleTimer(Transform root)
    {
        var timer = root.Find("TimerImage")?.GetComponent<Image>();
        if (timer == null) return; // SetupTimerUI creates it in the Arena pass

        timer.sprite = SalpiconTheme.LoadSprite(SalpiconTheme.DiscSprite);
        timer.type   = Image.Type.Filled; // GameManager drives fillAmount — must stay Filled
        timer.color  = SalpiconTheme.Yellow;
        var trt = timer.rectTransform;
        trt.anchorMin = trt.anchorMax = new Vector2(0.5f, 1f);
        trt.pivot = new Vector2(0.5f, 0.5f);
        trt.sizeDelta = new Vector2(116, 116);
        trt.anchoredPosition = new Vector2(0, -90);

        var back = FindOrCreateChild(root, "TimerBack");
        // Right behind the fill. Only move it when it's in front: SetSiblingIndex(timerIndex)
        // on a back that's already behind would land it one slot AFTER the timer.
        if (back.GetSiblingIndex() > timer.transform.GetSiblingIndex())
            back.SetSiblingIndex(timer.transform.GetSiblingIndex());
        var backImage = back.gameObject.EnsureComponent<Image>();
        backImage.sprite        = SalpiconTheme.LoadSprite(SalpiconTheme.RingSprite);
        backImage.color         = SalpiconTheme.Paper;
        backImage.raycastTarget = false;
        var brt = (RectTransform)back;
        brt.anchorMin = brt.anchorMax = new Vector2(0.5f, 1f);
        brt.pivot = new Vector2(0.5f, 0.5f);
        brt.sizeDelta = new Vector2(144, 144);
        brt.anchoredPosition = new Vector2(0, -90);
    }

    // ─── Player prefab (world-space score / name labels) ─────────────────────

    /// <summary>Switches the 3D labels over players to the display font, when it exists.</summary>
    public static void ApplyToPlayerLabels(GameObject playerRoot)
    {
        var font = SalpiconTheme.LoadFont();
        if (playerRoot == null || font == null) return;
        foreach (var label in playerRoot.GetComponentsInChildren<TextMeshPro>(true))
        {
            label.font      = font;
            label.fontStyle = FontStyles.Normal;
        }
    }

    // ─── Helpers ──────────────────────────────────────────────────────────────

    private static Transform FindOrCreateChild(Transform parent, string name)
    {
        var child = parent.Find(name);
        if (child != null) return child;
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return go.transform;
    }

    private static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
    }

    private static bool HasAncestor(Transform t, string name)
    {
        for (var p = t; p != null; p = p.parent)
            if (p.name == name) return true;
        return false;
    }

    private static T EnsureComponent<T>(this GameObject go) where T : Component
    {
        var existing = go.GetComponent<T>();
        return existing == null ? go.AddComponent<T>() : existing; // explicit == : Unity fake-null
    }
}
