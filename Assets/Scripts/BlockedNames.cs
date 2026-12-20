using System.Collections.Generic;
using System.Globalization;
using System.Text;

/// <summary>
/// Tells whether a player name contains a slur or swear word. The rule and both lists are
/// shared by all our online games: the source is _salas_publicas/nombres_bloqueados.json
/// (outside this repo). Change it there first, then copy it here.
/// </summary>
public static class BlockedNames
{
    // Blocked only as a whole word (also plural): they live inside normal names,
    // e.g. "ano" in Mariano, "culo" in Calculo, "cock" in Peacock.
    private static readonly HashSet<string> Words = new HashSet<string>
    {
        "ano", "culo", "puta", "puto", "pija", "pito", "polla", "verga", "cono", "teta", "pene",
        "rape", "cock", "dick", "cunt", "ass", "cum", "fag", "nazi", "hitler", "porn", "porno",
        "sex", "sexo", "marica", "zorra", "perra", "negrata", "spic", "kike", "coon", "tit",
        "penis", "vagina", "anal", "cp",
    };

    // Blocked anywhere in the name, ignoring separators and repeated letters ("f.u.u.c.k").
    private static readonly string[] Fragments =
    {
        "mierda", "pendejo", "cabron", "maricon", "hijueputa", "hijoputa", "hijodeputa", "gonorrea",
        "malparid", "carepicha", "chupala", "violador", "pedofil", "fuck", "shit", "bitch", "nigger",
        "nigga", "faggot", "whore", "asshole", "pussy", "rapist", "pedophil", "motherf", "siegheil",
        "heilhitler", "killyourself",
    };

    /// <summary>True when <paramref name="name"/> must not be shown to other players.</summary>
    public static bool Contains(string name)
    {
        if (string.IsNullOrEmpty(name)) return false;

        var letters = new StringBuilder(name.Length);
        var word = new StringBuilder(name.Length);
        foreach (char c in Normalize(name) + " ") // the space closes the last word
        {
            if (c >= 'a' && c <= 'z')
            {
                word.Append(c);
                letters.Append(c);
                continue;
            }
            if (IsBlockedWord(word.ToString())) return true;
            word.Clear();
        }

        string joined = letters.ToString();
        string squeezed = WithoutRepeats(joined);
        foreach (string fragment in Fragments)
            if (joined.Contains(fragment) || squeezed.Contains(WithoutRepeats(fragment))) return true;
        return false;
    }

    private static bool IsBlockedWord(string word)
        => Words.Contains(word)
           || (word.EndsWith("s", System.StringComparison.Ordinal) && Words.Contains(word.Substring(0, word.Length - 1)))
           || (word.EndsWith("es", System.StringComparison.Ordinal) && Words.Contains(word.Substring(0, word.Length - 2)));

    // Lowercase, no accents (ñ -> n), and digits or symbols used as letters undone.
    private static string Normalize(string name)
    {
        var result = new StringBuilder(name.Length);
        foreach (char c in Decompose(name.ToLowerInvariant()))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            switch (c)
            {
                case '0': result.Append('o'); break;
                case '1': result.Append('i'); break;
                case '3': result.Append('e'); break;
                case '4': case '@': result.Append('a'); break;
                case '5': case '$': result.Append('s'); break;
                case '7': result.Append('t'); break;
                default: result.Append(c); break;
            }
        }
        return result.ToString();
    }

    // Names come from the network: a broken surrogate pair makes Normalize throw.
    private static string Decompose(string text)
    {
        try { return text.Normalize(NormalizationForm.FormD); }
        catch (System.ArgumentException) { return text; }
    }

    private static string WithoutRepeats(string text)
    {
        var result = new StringBuilder(text.Length);
        foreach (char c in text)
            if (result.Length == 0 || result[result.Length - 1] != c) result.Append(c);
        return result.ToString();
    }
}
