// Builds and lays out the online screens of LobbyCanvas: room list (RoomsPanel), room options
// (CreatePanel) and waiting room (WaitPanel).
//
// Called from TintedShowdownSetup (Setup All), in two steps around the theme pass:
//   EnsureCreated - adds whatever is missing and wires it; existing objects are kept.
//   ApplyLayout   - re-applies position, size and text style on every run.
// Same idempotent "Ensure" idea as the rest of the setup: safe to re-run.
//
// Sizes are in the canvas reference (1920x1080, matched by height). On a phone 48 dp, the
// minimum comfortable touch target, is about 140 of these units: keep the main buttons there.

using System.Linq;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

public static class RoomsScreenSetup
{
    private const int MaxSeats = 4;
    private const int KickButtonCount = MaxSeats - 2; // neither the host nor the guest who fills the room
    private static readonly Vector2 CardSize = new(1240, 148);

    // ─── Creation ─────────────────────────────────────────────────────────────

    public static void EnsureCreated(GameObject canvasGO, LobbyUIManager lobbyUI)
    {
        var menu   = canvasGO.transform.Find("MenuPanel");
        var create = canvasGO.transform.Find("CreatePanel");
        var wait   = canvasGO.transform.Find("WaitPanel");
        if (menu == null || create == null || wait == null)
        {
            Debug.LogError("[Setup] MenuPanel/CreatePanel/WaitPanel missing — online screens not created");
            return;
        }

        EnsureMenuEntry(menu, lobbyUI);
        EnsureRoomsPanel(canvasGO, lobbyUI);
        EnsureCreateOptions(create, lobbyUI);
        EnsureSeats(wait, "Seats");
        EnsureKickRow(wait, lobbyUI);
        WireLobbyUI(canvasGO, lobbyUI);
    }

    private static void EnsureMenuEntry(Transform menu, LobbyUIManager lobbyUI)
    {
        var content = menu.Find("MenuContent");
        EnsureButton(content != null ? content : menu, menu, "BtnOnline", "Jugar online", lobbyUI,
                     nameof(LobbyUIManager.ShowRoomsPanel));
    }

    private static void EnsureRoomsPanel(GameObject canvasGO, LobbyUIManager lobbyUI)
    {
        var panel = canvasGO.transform.Find("RoomsPanel");
        if (panel == null)
        {
            panel = TintedShowdownSetup.MakePanel(canvasGO, "RoomsPanel", TintedShowdownSetup.PanelBackgroundColor).transform;
            // Right after MenuPanel: ErrorToast has to stay last so it draws over every panel.
            panel.SetSiblingIndex(canvasGO.transform.Find("MenuPanel").GetSiblingIndex() + 1);
            panel.gameObject.SetActive(false);
        }

        EnsureText(panel, "Title", "Salas abiertas");
        EnsureText(panel, "StateText", "Buscando salas...");
        EnsureText(panel, "CodeLabel", "¿Tenés un código?");
        EnsureButton(panel, panel, "BtnBackRooms", "Volver", lobbyUI, nameof(LobbyUIManager.ShowMenuPanel));
        EnsureButton(panel, panel, "BtnQuickPlay", "¡Jugar ya!", lobbyUI, nameof(LobbyUIManager.OnQuickPlayButton));
        // No persistent listener: RoomBrowserUI hooks this one at runtime.
        if (panel.Find("BtnRefresh") == null)
            TintedShowdownSetup.MakeButton(panel.gameObject, "BtnRefresh", "Actualizar", Vector2.zero);

        // These already existed in MenuPanel; moving them keeps their wiring.
        foreach (string moved in new[] { "BtnShowCreate", "JoinCodeInput", "BtnJoinConfirm" })
        {
            var control = FindDeep(canvasGO.transform, moved);
            if (control != null) control.SetParent(panel, false);
            else Debug.LogWarning($"[Setup] {moved} not found — skipped");
        }

        EnsureRoomList(panel);
    }

    // ScrollRect > Viewport (mask) > Content (one card per room) > CardTemplate (inactive).
    private static void EnsureRoomList(Transform panel)
    {
        var list     = SalpiconThemeSetup.FindOrCreateChild(panel, "RoomList");
        var viewport = SalpiconThemeSetup.FindOrCreateChild(list, "Viewport");
        var content  = SalpiconThemeSetup.FindOrCreateChild(viewport, "Content");

        // Invisible, but needed: without a Graphic, dragging between cards wouldn't scroll.
        viewport.gameObject.EnsureComponent<Image>().color = Color.clear;
        viewport.gameObject.EnsureComponent<RectMask2D>();
        SalpiconThemeSetup.Stretch((RectTransform)viewport);

        var contentRt = (RectTransform)content;
        contentRt.anchorMin = new Vector2(0, 1);
        contentRt.anchorMax = new Vector2(1, 1);
        contentRt.pivot     = new Vector2(0.5f, 1);
        contentRt.sizeDelta = new Vector2(0, contentRt.sizeDelta.y);

        var group = content.gameObject.EnsureComponent<VerticalLayoutGroup>();
        group.spacing                = 14;
        group.childAlignment         = TextAnchor.UpperCenter;
        group.childControlWidth      = group.childControlHeight     = false;
        group.childForceExpandWidth  = group.childForceExpandHeight = false;
        content.gameObject.EnsureComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        var scroll = list.gameObject.EnsureComponent<ScrollRect>();
        scroll.viewport          = (RectTransform)viewport;
        scroll.content           = contentRt;
        scroll.horizontal        = false;
        scroll.vertical          = true;
        scroll.movementType      = ScrollRect.MovementType.Elastic;
        scroll.scrollSensitivity = 40;

        EnsureCardTemplate(content);
    }

    private static void EnsureCardTemplate(Transform content)
    {
        var card = content.Find("CardTemplate");
        if (card == null)
        {
            // MakeButton's "Label" becomes the host name.
            card = TintedShowdownSetup.MakeButton(content.gameObject, "CardTemplate", "Anfitrión", Vector2.zero).transform;
            card.gameObject.SetActive(false);
        }
        EnsureText(card, "Count", "1/2");
        EnsureSeats(card, "Seats");
        var pill = SalpiconThemeSetup.FindOrCreateChild(card, "EnterPill");
        pill.gameObject.EnsureComponent<Image>().raycastTarget = false; // looks like a button; the card gets the tap
        EnsureText(pill, "Text", "Entrar");

        var so = new SerializedObject(card.gameObject.EnsureComponent<RoomCard>());
        so.FindProperty("button").objectReferenceValue      = card.GetComponent<Button>();
        so.FindProperty("hostName").objectReferenceValue    = card.Find("Label").GetComponent<TMP_Text>();
        so.FindProperty("playerCount").objectReferenceValue = card.Find("Count").GetComponent<TMP_Text>();
        so.FindProperty("seats").objectReferenceValue       = card.Find("Seats").GetComponent<PaintSeats>();
        so.ApplyModifiedProperties();
    }

    private static void EnsureCreateOptions(Transform create, LobbyUIManager lobbyUI)
    {
        EnsureVisibilityButton(create, "BtnPublic", "Pública", lobbyUI, 1);
        EnsureVisibilityButton(create, "BtnPrivate", "Privada", lobbyUI, 0);
        EnsureText(create, "VisibilityHint", "Aparece en la lista y entra cualquiera");

        // Direct children, so a layout group added by hand can't fight the positions below.
        for (int players = 2; players <= MaxSeats; players++)
        {
            var option = FindDeep(create, $"Btn{players}P");
            if (option == null) { Debug.LogWarning($"[Setup] Btn{players}P not found — skipped"); continue; }
            option.SetParent(create, false);
            EnsureSeats(option, "Seats");
        }

        var back = FindDeep(create, "BtnBackCreate");
        if (back != null)
            TintedShowdownSetup.WireVoidButton(back.GetComponent<Button>(), lobbyUI, nameof(LobbyUIManager.ShowRoomsPanel));
    }

    private static void EnsureVisibilityButton(Transform create, string name, string label, LobbyUIManager lobbyUI, int isPublic)
    {
        var existing = create.Find(name);
        var go = existing != null ? existing.gameObject
                                  : TintedShowdownSetup.MakeButton(create.gameObject, name, label, Vector2.zero);
        TintedShowdownSetup.WireIntButton(go.GetComponent<Button>(), lobbyUI, nameof(LobbyUIManager.SelectRoomVisibility), isPublic);
    }

    // In a layout group so a single button (always the case in a room for 3) stays centered.
    private static void EnsureKickRow(Transform wait, LobbyUIManager lobbyUI)
    {
        var row = SalpiconThemeSetup.FindOrCreateChild(wait, "KickRow");
        var group = row.gameObject.EnsureComponent<HorizontalLayoutGroup>();
        group.spacing                = 20;
        group.childAlignment         = TextAnchor.MiddleCenter;
        group.childControlWidth      = group.childControlHeight     = false;
        group.childForceExpandWidth  = group.childForceExpandHeight = false;

        for (int i = 0; i < KickButtonCount; i++)
        {
            string name = $"BtnKick{i}";
            var existing = FindDeep(wait, name);
            var go = existing != null ? existing.gameObject
                                      : TintedShowdownSetup.MakeButton(row.gameObject, name, "Sacar a Jugador", Vector2.zero);
            go.transform.SetParent(row, false);
            go.SetActive(false); // LobbyUIManager shows it when a guest arrives
            TintedShowdownSetup.WireIntButton(go.GetComponent<Button>(), lobbyUI, nameof(LobbyUIManager.OnKickGuestButton), i);
        }
    }

    private static PaintSeats EnsureSeats(Transform parent, string name)
    {
        var row = SalpiconThemeSetup.FindOrCreateChild(parent, name);
        var group = row.gameObject.EnsureComponent<HorizontalLayoutGroup>();
        group.childAlignment         = TextAnchor.MiddleCenter;
        group.childControlWidth      = group.childControlHeight     = false;
        group.childForceExpandWidth  = group.childForceExpandHeight = false;

        var seats = row.gameObject.EnsureComponent<PaintSeats>();
        var so    = new SerializedObject(seats);
        var array = so.FindProperty("seats");
        array.arraySize = MaxSeats;
        for (int i = 0; i < MaxSeats; i++)
        {
            var image = SalpiconThemeSetup.FindOrCreateChild(row, $"Seat{i}").gameObject.EnsureComponent<Image>();
            image.sprite        = SalpiconTheme.LoadSprite(SalpiconTheme.RingSprite); // white disc, ink border: takes any tint
            image.raycastTarget = false;
            array.GetArrayElementAtIndex(i).objectReferenceValue = image;
        }
        so.ApplyModifiedProperties();
        return seats;
    }

    private static void WireLobbyUI(GameObject canvasGO, LobbyUIManager lobbyUI)
    {
        var root   = canvasGO.transform;
        var rooms  = root.Find("RoomsPanel");
        var create = root.Find("CreatePanel");
        var wait   = root.Find("WaitPanel");

        var browser   = rooms.gameObject.EnsureComponent<RoomBrowserUI>();
        var browserSo = new SerializedObject(browser);
        browserSo.FindProperty("cardContainer").objectReferenceValue = rooms.Find("RoomList/Viewport/Content");
        browserSo.FindProperty("cardTemplate").objectReferenceValue  = rooms.Find("RoomList/Viewport/Content/CardTemplate").GetComponent<RoomCard>();
        browserSo.FindProperty("stateText").objectReferenceValue     = rooms.Find("StateText").GetComponent<TMP_Text>();
        browserSo.FindProperty("refreshButton").objectReferenceValue = rooms.Find("BtnRefresh").GetComponent<Button>();
        browserSo.ApplyModifiedProperties();

        var so = new SerializedObject(lobbyUI);
        so.FindProperty("roomsPanel").objectReferenceValue         = rooms.gameObject;
        so.FindProperty("roomBrowser").objectReferenceValue        = browser;
        so.FindProperty("quickPlayButton").objectReferenceValue    = rooms.Find("BtnQuickPlay").GetComponent<Button>();
        so.FindProperty("publicRoomButton").objectReferenceValue   = create.Find("BtnPublic").GetComponent<Button>();
        so.FindProperty("privateRoomButton").objectReferenceValue  = create.Find("BtnPrivate").GetComponent<Button>();
        so.FindProperty("roomVisibilityHint").objectReferenceValue = create.Find("VisibilityHint").GetComponent<TextMeshProUGUI>();
        so.FindProperty("waitSeats").objectReferenceValue          = wait.Find("Seats").GetComponent<PaintSeats>();
        var kick = so.FindProperty("kickButtons");
        kick.arraySize = KickButtonCount;
        for (int i = 0; i < KickButtonCount; i++)
            kick.GetArrayElementAtIndex(i).objectReferenceValue = wait.Find($"KickRow/BtnKick{i}").GetComponent<Button>();
        so.FindProperty("waitHintText").objectReferenceValue       = wait.Find("WaitHint")?.GetComponent<TextMeshProUGUI>();
        so.ApplyModifiedProperties();
    }

    // ─── Layout ───────────────────────────────────────────────────────────────

    public static void ApplyLayout(GameObject canvasGO, LobbyUIManager lobbyUI)
    {
        var rooms = canvasGO.transform.Find("RoomsPanel");
        if (rooms == null) return; // EnsureCreated already logged why

        LayoutRooms(rooms);
        LayoutCreate(canvasGO.transform.Find("CreatePanel"));
        LayoutWait(canvasGO.transform.Find("WaitPanel"));
        Debug.Log("[Setup] Online screens laid out");
    }

    private static void LayoutRooms(Transform panel)
    {
        Text(panel, "Title", new Vector2(0, 448), new Vector2(640, 100), 68, SalpiconTheme.Ink);
        Button(panel, "BtnBackRooms", new Vector2(-480, 448), new Vector2(280, 120), 38);
        Button(panel, "BtnRefresh",   new Vector2( 480, 448), new Vector2(280, 120), 38);

        SalpiconThemeSetup.PlaceCentered(panel.Find("RoomList"), new Vector2(0, 112), new Vector2(1280, 520));
        Text(panel, "StateText", new Vector2(0, 112), new Vector2(1000, 240), 48, SalpiconTheme.Muted);
        LayoutCard(panel.Find("RoomList/Viewport/Content/CardTemplate"));

        Button(panel, "BtnQuickPlay",  new Vector2(-318, -244), new Vector2(604, 144), 54);
        Button(panel, "BtnShowCreate", new Vector2( 318, -244), new Vector2(604, 144), 48);

        SetLabel(panel, "BtnShowCreate", "Crear sala");

        Text(panel, "CodeLabel", new Vector2(-420, -404), new Vector2(400, 80), 36, SalpiconTheme.Ink);
        SalpiconThemeSetup.PlaceCentered(panel.Find("JoinCodeInput"), new Vector2(20, -404), new Vector2(440, 116));
        Button(panel, "BtnJoinConfirm", new Vector2(400, -404), new Vector2(280, 116), 40);

        var input = panel.Find("JoinCodeInput").GetComponent<TMP_InputField>();
        if (input.placeholder is TMP_Text placeholder) placeholder.text = "Código de sala";
    }

    private static void LayoutCard(Transform card)
    {
        ((RectTransform)card).sizeDelta = CardSize;

        var host = Text(card, "Label", new Vector2(-300, 2), new Vector2(520, 90), 46, SalpiconTheme.Ink);
        host.alignment        = TextAlignmentOptions.Left;
        host.textWrappingMode = TextWrappingModes.NoWrap;
        host.overflowMode     = TextOverflowModes.Ellipsis;
        host.richText         = false; // written by a stranger: never interpret tags

        Seats(card, "Seats", new Vector2(98, 2), new Vector2(270, 64), 58, 8);
        Text(card, "Count", new Vector2(286, 2), new Vector2(110, 80), 42, SalpiconTheme.Muted);

        var pill = card.Find("EnterPill");
        SalpiconThemeSetup.PlaceCentered(pill, new Vector2(470, 2), new Vector2(240, 104));
        SalpiconTheme.StyleButton(pill.GetComponent<Image>(), SalpiconTheme.Green, null, 0);
        Text(pill, "Text", new Vector2(0, 2), new Vector2(220, 80), 40, SalpiconTheme.TextOn(SalpiconTheme.Green));
    }

    // Reported by Alejandro 2026-12-19 ("arreglar el ui de escoger los jugadores"): the three
    // buttons were 340 wide but only 280 apart, so they overlapped and the edges picked the
    // wrong option. Now big separate cards that show the seats.
    private static void LayoutCreate(Transform panel)
    {
        Text(panel, "Title", new Vector2(0, 448), new Vector2(1000, 100), 68, SalpiconTheme.Ink);

        for (int players = 2; players <= MaxSeats; players++)
        {
            var option = panel.Find($"Btn{players}P");
            if (option == null) continue;
            SalpiconThemeSetup.PlaceCentered(option, new Vector2((players - 3) * 410, 240), new Vector2(380, 250));
            var label = Text(option, "Label", new Vector2(0, -52), new Vector2(340, 70), 44, SalpiconTheme.Ink);
            label.text = $"{players} jugadores";
            Seats(option, "Seats", new Vector2(0, 46), new Vector2(340, 80), 70, 10);
            option.Find("Seats").GetComponent<PaintSeats>().Show(players, players);
        }

        Button(panel, "BtnPublic",  new Vector2(-205, 20), new Vector2(380, 130), 44);
        Button(panel, "BtnPrivate", new Vector2( 205, 20), new Vector2(380, 130), 44);
        Text(panel, "VisibilityHint", new Vector2(0, -88), new Vector2(1100, 60), 36, SalpiconTheme.Muted);

        Button(panel, "BtnBackCreate", new Vector2(-355, -240), new Vector2(380, 144), 44);
        Button(panel, "BtnCreate",     new Vector2( 205, -240), new Vector2(700, 144), 54);
        SetLabel(panel, "BtnBackCreate", "Volver");
        SetLabel(panel, "BtnCreate", "Crear sala");
    }

    private static void LayoutWait(Transform panel)
    {
        Seats(panel, "Seats", new Vector2(0, 260), new Vector2(900, 170), 160, 30);
        Text(panel, "WaitStatusText",  new Vector2(0, 104), new Vector2(1200, 90), 60, SalpiconTheme.Ink);
        Text(panel, "WaitHint",        new Vector2(0, 26),  new Vector2(1200, 60), 38, SalpiconTheme.Muted);
        Text(panel, "JoinCodeDisplay", new Vector2(-190, -110), new Vector2(620, 90), 54, SalpiconTheme.Ink);
        Button(panel, "BtnCopyCode",   new Vector2(300, -110),  new Vector2(300, 124), 42);
        Button(panel, "BtnCancelWait", new Vector2(0, -300),    new Vector2(420, 136), 44);
        SetLabel(panel, "BtnCancelWait", "Salir");

        var kickRow = panel.Find("KickRow");
        SalpiconThemeSetup.PlaceCentered(kickRow, new Vector2(0, 440), new Vector2(1200, 116));
        for (int i = 0; i < KickButtonCount; i++)
        {
            Button(kickRow, $"BtnKick{i}", Vector2.zero, new Vector2(590, 116), 38);
            var label = kickRow.Find($"BtnKick{i}/Label").GetComponent<TMP_Text>();
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.overflowMode     = TextOverflowModes.Ellipsis;
            label.richText         = false; // written by a stranger: never interpret tags
        }
    }

    // ─── Helpers ──────────────────────────────────────────────────────────────

    private static void EnsureButton(Transform parent, Transform searchRoot, string name, string label,
                                     LobbyUIManager lobbyUI, string method)
    {
        if (FindDeep(searchRoot, name) != null) return;
        var go = TintedShowdownSetup.MakeButton(parent.gameObject, name, label, Vector2.zero);
        TintedShowdownSetup.WireVoidButton(go.GetComponent<Button>(), lobbyUI, method);
    }

    private static void EnsureText(Transform parent, string name, string text)
    {
        if (parent.Find(name) == null)
            TintedShowdownSetup.MakeText(parent.gameObject, name, text, Vector2.zero, 40, SalpiconTheme.Ink).raycastTarget = false;
    }

    private static Transform FindDeep(Transform root, string name)
        => root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == name);

    private static void Button(Transform panel, string name, Vector2 position, Vector2 size, float fontSize)
    {
        var button = panel.Find(name);
        if (button == null) { Debug.LogWarning($"[Setup] {panel.name}/{name} not found — skipped"); return; }
        SalpiconThemeSetup.PlaceCentered(button, position, size);
        var label = button.GetComponentInChildren<TMP_Text>(true);
        if (label != null) label.fontSize = fontSize;
    }

    private static void SetLabel(Transform panel, string buttonName, string text)
    {
        var label = panel.Find($"{buttonName}/Label");
        if (label != null) label.GetComponent<TMP_Text>().text = text;
    }

    private static TMP_Text Text(Transform parent, string name, Vector2 position, Vector2 size, float fontSize, Color32 color)
    {
        var text = parent.Find(name).GetComponent<TMP_Text>();
        SalpiconThemeSetup.PlaceCentered(text.transform, position, size);
        SalpiconTheme.StyleText(text, color, fontSize);
        return text;
    }

    private static void Seats(Transform parent, string name, Vector2 position, Vector2 size, float seatSize, float spacing)
    {
        var row = parent.Find(name);
        SalpiconThemeSetup.PlaceCentered(row, position, size);
        row.GetComponent<HorizontalLayoutGroup>().spacing = spacing;
        foreach (RectTransform seat in row) seat.sizeDelta = new Vector2(seatSize, seatSize);
    }
}
