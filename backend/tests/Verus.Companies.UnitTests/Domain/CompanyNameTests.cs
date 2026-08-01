using Verus.Companies.Domain.Exceptions;
using Verus.Companies.Domain.ValueObjects;

namespace Verus.Companies.UnitTests.Domain;

[TestFixture]
public sealed class CompanyNameTests
{
    [TestCase("Acme")]
    [TestCase("Acme Widgets, Inc.")]
    [TestCase("3M")]
    [TestCase("O'Reilly Media")]
    public void Create_WithValidName_Succeeds(string input)
    {
        var name = CompanyName.Create(input);

        Assert.That(name.Value, Is.EqualTo(input));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    [TestCase("\t\n")]
    public void Create_WithEmptyName_Throws(string? input)
    {
        var ex = Assert.Throws<DomainValidationException>(() => CompanyName.Create(input));

        Assert.That(ex!.Message, Does.Contain("must not be empty"));
    }

    [Test]
    public void Create_WithSingleCharacter_Throws()
    {
        // The specification asks for "at least a few characters"; a single
        // character is treated as below that bar.
        var ex = Assert.Throws<DomainValidationException>(() => CompanyName.Create("A"));

        Assert.That(ex!.Message, Does.Contain("at least 2 characters"));
    }

    [Test]
    public void Create_WithPunctuationOnly_Throws()
    {
        var ex = Assert.Throws<DomainValidationException>(() => CompanyName.Create("!!!"));

        Assert.That(ex!.Message, Does.Contain("letter or digit"));
    }

    [Test]
    public void Create_WhenTooLong_Throws()
    {
        var input = new string('a', CompanyName.MaxLength + 1);

        Assert.Throws<DomainValidationException>(() => CompanyName.Create(input));
    }

    [Test]
    public void Create_TrimsAndCollapsesWhitespace()
    {
        var name = CompanyName.Create("  Acme    Widgets  ");

        Assert.That(name.Value, Is.EqualTo("Acme Widgets"));
    }

    [TestCase("Acme Widgets, Inc.", "acme widgets")]
    [TestCase("Fabrikam LLC", "fabrikam")]
    [TestCase("The Northwind Group", "northwind")]
    [TestCase("Contoso Ltd.", "contoso")]
    public void Normalized_StripsLegalSuffixesAndPunctuation(string input, string expected)
    {
        var name = CompanyName.Create(input);

        Assert.That(name.Normalized, Is.EqualTo(expected));
    }

    [Test]
    public void Normalized_WhenNameIsOnlySuffixes_FallsBackToOriginalTokens()
    {
        // Stripping every token would leave an empty normalised form, which would
        // silently break search. The fallback keeps the original words.
        var name = CompanyName.Create("LLC");

        Assert.That(name.Normalized, Is.EqualTo("llc"));
    }

    [Test]
    public void Tokens_SplitsOnNormalizedWords()
    {
        var name = CompanyName.Create("Adventure Works Cycles");

        Assert.That(name.Tokens, Is.EqualTo(new[] { "adventure", "works", "cycles" }));
    }

    [Test]
    public void TryCreate_OnFailure_ReturnsFalseAndMessageWithoutThrowing()
    {
        var ok = CompanyName.TryCreate("", out var name, out var error);

        Assert.Multiple(() =>
        {
            Assert.That(ok, Is.False);
            Assert.That(name, Is.Null);
            Assert.That(error, Is.Not.Null.And.Not.Empty);
        });
    }

    [Test]
    public void Equality_IsByValue()
    {
        var a = CompanyName.Create("Acme");
        var b = CompanyName.Create("Acme");

        Assert.That(a, Is.EqualTo(b));
    }
}
