namespace Verus.Companies.Application.Relevance;

/// <summary>
/// Pure, allocation-conscious string metrics. Deliberately dependency-free and
/// deterministic: every number the relevance strategy reports can be reproduced
/// by hand, which is what makes the strategy explainable in review.
/// </summary>
public static class StringSimilarity
{
    /// <summary>
    /// Jaro-Winkler similarity in [0,1]. Chosen over plain Levenshtein for brand
    /// comparison because it rewards a shared prefix, and company names and their
    /// domains almost always agree at the start ("Microsoft" / "microsoft") while
    /// diverging at the end ("Microsoft Corporation" / "microsoft").
    /// </summary>
    public static double JaroWinkler(string a, string b, double prefixScale = 0.1d)
    {
        var jaro = Jaro(a, b);

        if (jaro <= 0.7d)
        {
            return jaro;
        }

        var prefix = 0;
        var max = Math.Min(4, Math.Min(a.Length, b.Length));

        while (prefix < max && a[prefix] == b[prefix])
        {
            prefix++;
        }

        return jaro + (prefix * prefixScale * (1d - jaro));
    }

    /// <summary>Jaro similarity in [0,1].</summary>
    public static double Jaro(string a, string b)
    {
        if (ReferenceEquals(a, b) || string.Equals(a, b, StringComparison.Ordinal))
        {
            return 1d;
        }

        if (a.Length == 0 || b.Length == 0)
        {
            return 0d;
        }

        var matchWindow = Math.Max(0, (Math.Max(a.Length, b.Length) / 2) - 1);
        var aMatched = new bool[a.Length];
        var bMatched = new bool[b.Length];
        var matches = 0;

        for (var i = 0; i < a.Length; i++)
        {
            var start = Math.Max(0, i - matchWindow);
            var end = Math.Min(i + matchWindow + 1, b.Length);

            for (var j = start; j < end; j++)
            {
                if (bMatched[j] || a[i] != b[j])
                {
                    continue;
                }

                aMatched[i] = true;
                bMatched[j] = true;
                matches++;
                break;
            }
        }

        if (matches == 0)
        {
            return 0d;
        }

        // Count transpositions: matched characters that appear in a different order.
        var transpositions = 0;
        var k = 0;

        for (var i = 0; i < a.Length; i++)
        {
            if (!aMatched[i])
            {
                continue;
            }

            while (!bMatched[k])
            {
                k++;
            }

            if (a[i] != b[k])
            {
                transpositions++;
            }

            k++;
        }

        var m = (double)matches;
        return ((m / a.Length) + (m / b.Length) + ((m - (transpositions / 2d)) / m)) / 3d;
    }

    /// <summary>Levenshtein edit distance, computed with two rolling rows.</summary>
    public static int Levenshtein(string a, string b)
    {
        if (a.Length == 0)
        {
            return b.Length;
        }

        if (b.Length == 0)
        {
            return a.Length;
        }

        var previous = new int[b.Length + 1];
        var current = new int[b.Length + 1];

        for (var j = 0; j <= b.Length; j++)
        {
            previous[j] = j;
        }

        for (var i = 1; i <= a.Length; i++)
        {
            current[0] = i;

            for (var j = 1; j <= b.Length; j++)
            {
                var substitutionCost = a[i - 1] == b[j - 1] ? 0 : 1;

                current[j] = Math.Min(
                    Math.Min(current[j - 1] + 1, previous[j] + 1),
                    previous[j - 1] + substitutionCost);
            }

            (previous, current) = (current, previous);
        }

        return previous[b.Length];
    }

    /// <summary>Levenshtein distance rescaled to a [0,1] similarity.</summary>
    public static double NormalizedLevenshtein(string a, string b)
    {
        if (a.Length == 0 && b.Length == 0)
        {
            return 1d;
        }

        var longest = Math.Max(a.Length, b.Length);
        return 1d - ((double)Levenshtein(a, b) / longest);
    }

    /// <summary>
    /// Dice coefficient over character bigrams. Complements Jaro-Winkler by being
    /// order-insensitive at the word level, so "Widgets Acme" still scores well
    /// against "acmewidgets".
    /// </summary>
    public static double DiceCoefficient(string a, string b)
    {
        if (a.Length < 2 || b.Length < 2)
        {
            return string.Equals(a, b, StringComparison.Ordinal) ? 1d : 0d;
        }

        var aBigrams = Bigrams(a);
        var bBigrams = Bigrams(b);

        var intersection = 0;
        foreach (var (bigram, count) in aBigrams)
        {
            if (bBigrams.TryGetValue(bigram, out var otherCount))
            {
                intersection += Math.Min(count, otherCount);
            }
        }

        return 2d * intersection / (a.Length - 1 + b.Length - 1);
    }

    private static Dictionary<string, int> Bigrams(string value)
    {
        var result = new Dictionary<string, int>(value.Length, StringComparer.Ordinal);

        for (var i = 0; i < value.Length - 1; i++)
        {
            var bigram = value.Substring(i, 2);
            result[bigram] = result.TryGetValue(bigram, out var count) ? count + 1 : 1;
        }

        return result;
    }

    /// <summary>
    /// Longest common substring length. Used to detect that a domain contains a
    /// name token verbatim even when the two strings differ a lot overall.
    /// </summary>
    public static int LongestCommonSubstring(string a, string b)
    {
        if (a.Length == 0 || b.Length == 0)
        {
            return 0;
        }

        var previous = new int[b.Length + 1];
        var current = new int[b.Length + 1];
        var best = 0;

        for (var i = 1; i <= a.Length; i++)
        {
            for (var j = 1; j <= b.Length; j++)
            {
                current[j] = a[i - 1] == b[j - 1] ? previous[j - 1] + 1 : 0;

                if (current[j] > best)
                {
                    best = current[j];
                }
            }

            (previous, current) = (current, previous);
            Array.Clear(current);
        }

        return best;
    }

    /// <summary>
    /// Acronym of a token sequence: ["international", "business", "machines"] => "ibm".
    /// Catches the common case where the domain is an initialism of the name.
    /// </summary>
    public static string Acronym(IReadOnlyList<string> tokens)
    {
        if (tokens.Count == 0)
        {
            return string.Empty;
        }

        return string.Create(tokens.Count, tokens, static (span, source) =>
        {
            for (var i = 0; i < source.Count; i++)
            {
                span[i] = source[i][0];
            }
        });
    }
}
