using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Salpicón end-of-match screen: a big paint splat in the winner's body color pops in
/// behind a headline ("¡Ganaste!" / "¡Casi!" / "Fin de la partida").
///
/// Lives on WinPanel; references are wired by SalpiconThemeSetup (Setup All).
/// LobbyUIManager calls <see cref="Present"/> — the winner names themselves stay in
/// LobbyUIManager.winnerText, formatted server-side by GameManager.
/// </summary>
public class WinScreenFx : MonoBehaviour
{
    [SerializeField] private Image splat;
    [SerializeField] private TMP_Text headline;
    [SerializeField] private TMP_Text headlineShadow; // ink copy offset behind headline = hard shadow, like the buttons

    private const float PopDuration = 0.45f;

    /// <summary>Shows the screen for the given outcome and plays the pop-in.</summary>
    /// <param name="title">Big headline text.</param>
    /// <param name="splatColor">Winner's body color; null = no winner (disconnect), uses ink.</param>
    public void Present(string title, Color32? splatColor)
    {
        if (headline != null) headline.text = title;
        if (headlineShadow != null) headlineShadow.text = title;
        if (splat != null) splat.color = splatColor ?? SalpiconTheme.Ink;

        StopAllCoroutines();
        if (isActiveAndEnabled) StartCoroutine(PopIn());
    }

    // Splat overshoots then settles; headline lands right after. Unscaled time: the
    // match end must animate even if something set timeScale to 0.
    private IEnumerator PopIn()
    {
        Transform splatTf = splat != null ? splat.transform : null;
        Transform titleTf = headline != null ? headline.transform.parent : null; // parent holds headline + shadow

        for (float t = 0f; t < PopDuration; t += Time.unscaledDeltaTime)
        {
            float k = t / PopDuration;
            if (splatTf != null) splatTf.localScale = Vector3.one * Overshoot(Mathf.Clamp01(k * 1.4f));
            if (titleTf != null) titleTf.localScale = Vector3.one * Mathf.Lerp(1.5f, 1f, EaseOut(Mathf.Clamp01((k - 0.3f) / 0.7f)));
            yield return null;
        }
        if (splatTf != null) splatTf.localScale = Vector3.one;
        if (titleTf != null) titleTf.localScale = Vector3.one;
    }

    private static float EaseOut(float x) => 1f - (1f - x) * (1f - x);

    // Back-out easing: 0 → ~1.1 → 1.
    private static float Overshoot(float x)
    {
        const float c = 1.7f;
        float y = x - 1f;
        return 1f + (c + 1f) * y * y * y + c * y * y;
    }
}
