using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Keeps a screen-space Canvas's content inside <see cref="Screen.safeArea"/> so the
/// color buttons at the screen edges aren't hidden under a phone notch / rounded corners
/// (landscape: the notch sits on the left or right edge and flips when the phone rotates).
///
/// How: on first enable it moves all of the Canvas's children into a new full-stretch
/// child "SafeArea" and fits that child's anchors to the safe area. When there's no
/// notch (PC, WebGL, most tablets) safeArea == full screen, so layout is untouched.
///
/// Attached automatically to every root screen-space Canvas on each scene load (see
/// <see cref="AttachToSceneCanvases"/>) instead of being wired in scenes/prefabs, so it
/// can't be forgotten on a new canvas. Gotcha: full-screen panel backgrounds also end up
/// inside the safe area (a strip of 3D sky showed behind the notch on the test phone) —
/// backgrounds that must reach the screen edges carry <see cref="SafeAreaBleed"/>.
/// </summary>
[DisallowMultipleComponent]
public class SafeAreaRoot : MonoBehaviour
{
    private RectTransform _safeArea;
    private Rect _appliedArea;
    private Vector2Int _appliedScreen;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Init()
    {
        AttachToSceneCanvases(default, default);
        SceneManager.sceneLoaded += AttachToSceneCanvases;
    }

    private static void AttachToSceneCanvases(Scene _, LoadSceneMode __)
    {
        // Include inactive: Arena's Canvas starts disabled until LobbyUIManager.ShowGamePanel.
        foreach (Canvas canvas in FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            // World-space canvases (e.g. name labels over players) must not be touched.
            if (!canvas.isRootCanvas || canvas.renderMode == RenderMode.WorldSpace) continue;
            if (canvas.GetComponent<SafeAreaRoot>() == null) canvas.gameObject.AddComponent<SafeAreaRoot>();
        }
    }

    private void OnEnable()
    {
        if (_safeArea == null) WrapChildren();
        Apply();
    }

    // Safe area changes on rotation (landscape left <-> right) without any event to hook.
    private void Update()
    {
        if (Screen.safeArea != _appliedArea || Screen.width != _appliedScreen.x || Screen.height != _appliedScreen.y)
            Apply();
    }

    private void WrapChildren()
    {
        var go = new GameObject("SafeArea", typeof(RectTransform));
        _safeArea = (RectTransform)go.transform;
        _safeArea.SetParent(transform, false);
        _safeArea.anchorMin = Vector2.zero;
        _safeArea.anchorMax = Vector2.one;
        _safeArea.offsetMin = _safeArea.offsetMax = Vector2.zero;

        // Iterate backwards: reparenting shrinks childCount. SetParent(..., false) keeps
        // each child's anchors/offsets, which stay valid because "SafeArea" starts full-stretch.
        for (int i = transform.childCount - 1; i >= 0; i--)
        {
            Transform child = transform.GetChild(i);
            if (child == _safeArea) continue;
            child.SetParent(_safeArea, false);
            child.SetAsFirstSibling(); // preserve original draw order
        }
    }

    private void Apply()
    {
        _appliedArea = Screen.safeArea;
        _appliedScreen = new Vector2Int(Screen.width, Screen.height);
        if (Screen.width <= 0 || Screen.height <= 0) return; // minimized window / first frame

        _safeArea.anchorMin = new Vector2(_appliedArea.xMin / Screen.width, _appliedArea.yMin / Screen.height);
        _safeArea.anchorMax = new Vector2(_appliedArea.xMax / Screen.width, _appliedArea.yMax / Screen.height);
    }
}
