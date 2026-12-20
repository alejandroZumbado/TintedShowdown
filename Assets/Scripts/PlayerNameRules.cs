using System.Text;

/// <summary>
/// Single place that decides what a player name may contain. Names are shown to strangers
/// (public room list, win screen), so they are cleaned both when saved and when received:
/// a modified client can send anything.
/// </summary>
public static class PlayerNameRules
{
    public const int MaxLength = 16;
    public const string Fallback = "Jugador";

    // Payload limit of the FixedString32Bytes used by ActionPlayerManager.playerName:
    // 16 non-Latin letters can take 48 bytes and would throw.
    private const int MaxUtf8Bytes = 29;

    // No '<' or '>' on purpose: TextMeshPro would run them as rich-text tags.
    private const string AllowedPunctuation = "-_.!?'";

    /// <summary>
    /// Cleaned name, or an empty string when nothing usable is left. A name with a blocked word
    /// becomes <see cref="Fallback"/>, on purpose without telling the player off.
    /// </summary>
    public static string Clean(string raw)
    {
        if (string.IsNullOrEmpty(raw)) return string.Empty;

        string clean = KeepAllowed(raw);
        // Both: dropping characters can hide a word ("$hit" -> "hit") or complete one ("pu#ta").
        return BlockedNames.Contains(raw) || BlockedNames.Contains(clean) ? Fallback : clean;
    }

    private static string KeepAllowed(string raw)
    {
        var result = new StringBuilder(MaxLength);
        int bytes = 0;
        foreach (char c in raw)
        {
            bool isSpace = char.IsWhiteSpace(c);
            if (isSpace && (result.Length == 0 || result[result.Length - 1] == ' ')) continue;
            if (!isSpace && !char.IsLetterOrDigit(c) && AllowedPunctuation.IndexOf(c) < 0) continue;

            char kept = isSpace ? ' ' : c;
            int size = kept < 0x80 ? 1 : kept < 0x800 ? 2 : 3;
            if (result.Length == MaxLength || bytes + size > MaxUtf8Bytes) break;
            result.Append(kept);
            bytes += size;
        }
        return result.ToString().TrimEnd();
    }

    /// <summary>Same as <see cref="Clean"/>, but never empty.</summary>
    public static string CleanOrFallback(string raw)
    {
        string clean = Clean(raw);
        return clean.Length > 0 ? clean : Fallback;
    }
}
