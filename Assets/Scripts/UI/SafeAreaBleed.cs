using UnityEngine;

/// <summary>
/// Stretches this RectTransform over the WHOLE screen even when it lives inside
/// SafeAreaRoot's "SafeArea" rect. Put it on panel backgrounds: content stays clear of
/// the notch, but the background reaches the screen edges.
///
/// Why: SafeAreaRoot moves every canvas child (panel backgrounds included) inside the
/// safe area, which on the Honor test phone left a ~78 px strip of the 3D sky visible
/// on the notch side of the menu (found 2026-12-05).
///
/// How: every LateUpdate it maps the root canvas corners into the parent's local space
/// and sets offsets so the rect covers them. Only writes when the value changes, so it
/// doesn't dirty the layout every frame.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(RectTransform))]
public class SafeAreaBleed : MonoBehaviour
{
    private readonly Vector3[] _corners = new Vector3[4];

    private void OnEnable() => Fit();
    private void LateUpdate() => Fit();

    private void Fit()
    {
        var rect   = (RectTransform)transform;
        var parent = rect.parent as RectTransform;
        var canvas = GetComponentInParent<Canvas>();
        if (parent == null || canvas == null) return; // not under a canvas: nothing to cover

        var root = (RectTransform)canvas.rootCanvas.transform;
        root.GetWorldCorners(_corners); // 0 = bottom-left, 2 = top-right
        Vector2 min = parent.InverseTransformPoint(_corners[0]);
        Vector2 max = parent.InverseTransformPoint(_corners[2]);

        Rect parentRect = parent.rect;
        Vector2 offsetMin = min - parentRect.min;
        Vector2 offsetMax = max - parentRect.max;

        if (rect.anchorMin != Vector2.zero || rect.anchorMax != Vector2.one)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
        }
        // 0.5 px tolerance: float noise from the inverse transform must not trigger rebuilds.
        if ((rect.offsetMin - offsetMin).sqrMagnitude > 0.25f) rect.offsetMin = offsetMin;
        if ((rect.offsetMax - offsetMax).sqrMagnitude > 0.25f) rect.offsetMax = offsetMax;
    }
}
