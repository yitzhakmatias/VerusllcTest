using Verus.Companies.Domain.Exceptions;
using Verus.Companies.Domain.ValueObjects;

namespace Verus.Companies.UnitTests.Domain;

[TestFixture]
public sealed class WebsiteUrlTests
{
    [TestCase("https://www.example.com")]
    [TestCase("http://example.com")]
    [TestCase("https://example.com/path?query=1")]
    [TestCase("https://sub.example.co.uk")]
    public void Create_WithWellFormedUrl_Succeeds(string input)
    {
        Assert.DoesNotThrow(() => WebsiteUrl.Create(input));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void Create_WithEmptyUrl_Throws(string? input)
    {
        var ex = Assert.Throws<DomainValidationException>(() => WebsiteUrl.Create(input));

        Assert.That(ex!.Message, Does.Contain("must not be empty"));
    }

    [TestCase("example.com", Description = "No scheme")]
    [TestCase("www.example.com", Description = "No scheme")]
    [TestCase("not a url")]
    [TestCase("htp://example.com", Description = "Typo'd scheme is not a known scheme")]
    [TestCase("://example.com")]
    public void Create_WithMalformedUrl_Throws(string input)
    {
        Assert.Throws<DomainValidationException>(() => WebsiteUrl.Create(input));
    }

    [TestCase("ftp://example.com")]
    [TestCase("file:///c:/temp")]
    [TestCase("javascript:alert(1)")]
    public void Create_WithNonHttpScheme_Throws(string input)
    {
        // Rejecting these matters beyond tidiness: a javascript: URL rendered as an
        // anchor in the frontend would be an XSS vector.
        Assert.Throws<DomainValidationException>(() => WebsiteUrl.Create(input));
    }

    [Test]
    public void Create_WithSchemeButNoDomainSuffix_Throws()
    {
        Assert.Throws<DomainValidationException>(() => WebsiteUrl.Create("https://intranet"));
    }

    [TestCase("https://www.example.com", "example", "com", "example.com")]
    [TestCase("https://example.com", "example", "com", "example.com")]
    [TestCase("https://www.acme-widgets.co.uk", "acme-widgets", "co.uk", "acme-widgets.co.uk")]
    [TestCase("https://shop.contoso.com.au", "contoso", "com.au", "contoso.com.au")]
    [TestCase("https://blog.fabrikam.io", "fabrikam", "io", "fabrikam.io")]
    public void Create_ExtractsDomainParts(
        string input,
        string expectedLabel,
        string expectedSuffix,
        string expectedRegistrable)
    {
        var url = WebsiteUrl.Create(input);

        Assert.Multiple(() =>
        {
            Assert.That(url.DomainLabel, Is.EqualTo(expectedLabel));
            Assert.That(url.PublicSuffix, Is.EqualTo(expectedSuffix));
            Assert.That(url.RegistrableDomain, Is.EqualTo(expectedRegistrable));
        });
    }

    [Test]
    public void Create_LowercasesHost()
    {
        var url = WebsiteUrl.Create("https://WWW.EXAMPLE.COM");

        Assert.That(url.Host, Is.EqualTo("www.example.com"));
    }

    [TestCase("https://acme-widgets.com", new[] { "acme", "widgets" })]
    [TestCase("https://acme2go.com", new[] { "acme", "2", "go" })]
    [TestCase("https://contoso.com", new[] { "contoso" })]
    public void DomainTokens_SplitsOnSeparatorsAndDigitBoundaries(string input, string[] expected)
    {
        var url = WebsiteUrl.Create(input);

        Assert.That(url.DomainTokens, Is.EqualTo(expected));
    }

    [Test]
    public void Create_WhenTooLong_Throws()
    {
        var input = "https://example.com/" + new string('a', WebsiteUrl.MaxLength);

        Assert.Throws<DomainValidationException>(() => WebsiteUrl.Create(input));
    }
}
