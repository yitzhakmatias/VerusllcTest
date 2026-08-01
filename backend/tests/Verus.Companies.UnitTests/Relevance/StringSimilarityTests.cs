using Verus.Companies.Application.Relevance;

namespace Verus.Companies.UnitTests.Relevance;

[TestFixture]
public sealed class StringSimilarityTests
{
    [Test]
    public void JaroWinkler_WithIdenticalStrings_IsOne()
    {
        Assert.That(StringSimilarity.JaroWinkler("contoso", "contoso"), Is.EqualTo(1d).Within(0.0001d));
    }

    [Test]
    public void JaroWinkler_WithNothingInCommon_IsZero()
    {
        Assert.That(StringSimilarity.JaroWinkler("abc", "xyz"), Is.EqualTo(0d).Within(0.0001d));
    }

    [Test]
    public void JaroWinkler_RewardsASharedPrefix()
    {
        // The reason this metric was chosen: brand names agree at the start.
        var withPrefix = StringSimilarity.JaroWinkler("contoso", "contosa");
        var withoutPrefix = StringSimilarity.JaroWinkler("contoso", "aontoso");

        Assert.That(withPrefix, Is.GreaterThan(withoutPrefix));
    }

    [Test]
    public void JaroWinkler_IsSymmetricForEqualLengthInputs()
    {
        var forward = StringSimilarity.JaroWinkler("martha", "marhta");
        var backward = StringSimilarity.JaroWinkler("marhta", "martha");

        Assert.That(forward, Is.EqualTo(backward).Within(0.0001d));
    }

    [Test]
    public void Jaro_MatchesThePublishedReferenceValue()
    {
        // "martha"/"marhta" = 0.944 is the textbook worked example for Jaro.
        Assert.That(StringSimilarity.Jaro("martha", "marhta"), Is.EqualTo(0.944d).Within(0.001d));
    }

    [Test]
    public void JaroWinkler_MatchesThePublishedReferenceValue()
    {
        Assert.That(StringSimilarity.JaroWinkler("martha", "marhta"), Is.EqualTo(0.961d).Within(0.001d));
    }

    [TestCase("", "", 0)]
    [TestCase("abc", "", 3)]
    [TestCase("", "abc", 3)]
    [TestCase("kitten", "sitting", 3)]
    [TestCase("contoso", "contoso", 0)]
    public void Levenshtein_ReturnsTheEditDistance(string a, string b, int expected)
    {
        Assert.That(StringSimilarity.Levenshtein(a, b), Is.EqualTo(expected));
    }

    [Test]
    public void NormalizedLevenshtein_IsOneForIdenticalStrings()
    {
        Assert.That(StringSimilarity.NormalizedLevenshtein("acme", "acme"), Is.EqualTo(1d).Within(0.0001d));
    }

    [Test]
    public void DiceCoefficient_IsOneForIdenticalStrings()
    {
        Assert.That(StringSimilarity.DiceCoefficient("acmewidgets", "acmewidgets"), Is.EqualTo(1d).Within(0.0001d));
    }

    [Test]
    public void DiceCoefficient_IsInsensitiveToWordOrder()
    {
        // This is what Jaro-Winkler cannot do, and why both are used together.
        var reordered = StringSimilarity.DiceCoefficient("widgetsacme", "acmewidgets");

        Assert.That(reordered, Is.GreaterThan(0.7d));
    }

    [TestCase("abcdef", "zzcdezz", 3)]
    [TestCase("acme", "acme", 4)]
    [TestCase("abc", "xyz", 0)]
    [TestCase("", "abc", 0)]
    public void LongestCommonSubstring_ReturnsTheLongestSharedRun(string a, string b, int expected)
    {
        Assert.That(StringSimilarity.LongestCommonSubstring(a, b), Is.EqualTo(expected));
    }

    [Test]
    public void Acronym_TakesTheFirstLetterOfEachToken()
    {
        var acronym = StringSimilarity.Acronym(["international", "business", "machines"]);

        Assert.That(acronym, Is.EqualTo("ibm"));
    }

    [Test]
    public void Acronym_WithNoTokens_IsEmpty()
    {
        Assert.That(StringSimilarity.Acronym([]), Is.Empty);
    }

    [Test]
    public void AllMetrics_StayWithinZeroAndOne()
    {
        string[] samples = ["", "a", "acme", "acmewidgets", "verylongcompanynamehere", "123"];

        Assert.Multiple(() =>
        {
            foreach (var a in samples)
            {
                foreach (var b in samples)
                {
                    Assert.That(StringSimilarity.JaroWinkler(a, b), Is.InRange(0d, 1d), $"JW({a},{b})");
                    Assert.That(StringSimilarity.Jaro(a, b), Is.InRange(0d, 1d), $"J({a},{b})");
                    Assert.That(StringSimilarity.DiceCoefficient(a, b), Is.InRange(0d, 1d), $"Dice({a},{b})");
                    Assert.That(StringSimilarity.NormalizedLevenshtein(a, b), Is.InRange(0d, 1d), $"NL({a},{b})");
                }
            }
        });
    }
}
