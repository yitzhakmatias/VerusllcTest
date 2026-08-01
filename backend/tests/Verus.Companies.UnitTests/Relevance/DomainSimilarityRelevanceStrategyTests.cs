using Microsoft.Extensions.Logging.Abstractions;
using Verus.Companies.Application.Relevance;
using Verus.Companies.Domain.ValueObjects;

namespace Verus.Companies.UnitTests.Relevance;

[TestFixture]
public sealed class DomainSimilarityRelevanceStrategyTests
{
    private DomainSimilarityRelevanceStrategy _strategy = null!;

    [SetUp]
    public void SetUp()
    {
        _strategy = new DomainSimilarityRelevanceStrategy(
            TestOptions.Relevance(),
            NullLogger<DomainSimilarityRelevanceStrategy>.Instance);
    }

    // ---------------------------------------------------------------------
    // Matches that must be accepted
    // ---------------------------------------------------------------------

    [TestCase("Example", "https://www.example.com", Description = "Exact match")]
    [TestCase("Contoso", "https://contoso.com", Description = "Exact match, no www")]
    [TestCase("Acme Widgets", "https://acmewidgets.com", Description = "Concatenated words")]
    [TestCase("Acme Widgets", "https://acme-widgets.com", Description = "Hyphenated domain")]
    [TestCase("Acme Widgets, Inc.", "https://acmewidgets.com", Description = "Legal suffix ignored")]
    [TestCase("Northwind Traders", "https://www.northwindtraders.com", Description = "Full phrase")]
    [TestCase("Northwind Traders", "https://northwind.com", Description = "Leading brand word only")]
    [TestCase("Adventure Works Cycles", "https://adventure-works.com", Description = "Partial brand")]
    [TestCase("Fabrikam Residences", "https://fabrikam.com", Description = "Brand plus generic word")]
    [TestCase("Microsoft Corporation", "https://www.microsoft.com", Description = "Corporate suffix")]
    [TestCase("Contoso", "https://www.contoso.co.uk", Description = "Multi-part public suffix")]
    [TestCase("Contoso", "https://shop.contoso.com", Description = "Subdomain ignored")]
    [TestCase("International Business Machines", "https://www.ibm.com", Description = "Acronym")]
    [TestCase("General Electric", "https://www.ge.com", Description = "Two-letter acronym")]
    [TestCase("Hewlett Packard Enterprise", "https://www.hpe.com", Description = "Three-letter acronym")]
    [TestCase("Acme", "https://acmecorp.com", Description = "Domain adds a corporate word")]
    [TestCase("Contoso Manufacturing", "https://www.contoso.com", Description = "Name adds a descriptive word")]
    [TestCase("Tailspin Toys", "https://tailspin.com", Description = "Domain drops a word")]
    [TestCase("Wide World Importers", "https://wideworldimporters.com", Description = "Three words concatenated")]
    [TestCase("Blue Yonder Airlines", "https://blueyonder.com", Description = "Two of three words")]
    [TestCase("Woodgrove Bank", "https://woodgrove.com", Description = "Brand plus sector word")]
    [TestCase("Proseware Inc", "https://proseware.co.uk", Description = "Suffix stripped, multi-part TLD")]
    [TestCase("Acme Widgets", "https://acme-widgets.co.uk", Description = "Hyphenated, multi-part TLD")]
    public async Task AssessAsync_WithRelevantPair_IsRelevant(string name, string url)
    {
        var assessment = await Assess(name, url);

        Assert.That(
            assessment.IsRelevant,
            Is.True,
            $"Expected '{name}' to be relevant to '{url}' but scored {assessment.Score:0.000}. {assessment.Explain()}");
    }

    // ---------------------------------------------------------------------
    // Matches that must be rejected
    // ---------------------------------------------------------------------

    [TestCase("Acme Widgets", "https://www.google.com", Description = "Completely unrelated")]
    [TestCase("Contoso", "https://facebook.com", Description = "Completely unrelated")]
    [TestCase("Northwind Traders", "https://example.com", Description = "Placeholder domain")]
    [TestCase("Tailspin Toys", "https://fabrikam.com", Description = "Two different brands")]
    [TestCase("My Company", "https://randomsite12345.com", Description = "Generic name, random domain")]
    [TestCase("Apple", "https://microsoft.com", Description = "Two real, unrelated brands")]
    [TestCase("Bank of America", "https://chase.com", Description = "Same sector, different brand")]
    [TestCase("Contoso Manufacturing", "https://tailspintoys.com", Description = "Different brands")]
    [TestCase("Blue Yonder Airlines", "https://woodgrove.com", Description = "Different brands")]
    [TestCase("Some Random Startup", "https://github.com", Description = "Generic name, unrelated domain")]
    [TestCase("Wide World Importers", "https://fabrikam.com", Description = "Different brands")]
    [TestCase("Litware", "https://proseware.com", Description = "Shared 'ware' suffix is not enough")]
    [TestCase("Acme Widgets", "https://amazon.com", Description = "Different brands")]
    [TestCase("Northwind", "https://southwind-industries.com", Description = "Shared 'wind' stem is not enough")]
    public async Task AssessAsync_WithIrrelevantPair_IsNotRelevant(string name, string url)
    {
        var assessment = await Assess(name, url);

        Assert.That(
            assessment.IsRelevant,
            Is.False,
            $"Expected '{name}' NOT to be relevant to '{url}' but scored {assessment.Score:0.000}. {assessment.Explain()}");
    }

    // ---------------------------------------------------------------------
    // Individual signals
    // ---------------------------------------------------------------------

    [Test]
    public async Task AssessAsync_WithAcronymDomain_ScoresOnTheAcronymSignal()
    {
        var assessment = await Assess("International Business Machines", "https://www.ibm.com");

        var acronym = assessment.Signals.Single(s => s.Name == "acronym");

        Assert.Multiple(() =>
        {
            Assert.That(acronym.Score, Is.EqualTo(1d).Within(0.001d));
            Assert.That(assessment.IsRelevant, Is.True);
        });
    }

    [Test]
    public async Task AssessAsync_WithExactMatch_ScoresOneOnDirectMatch()
    {
        var assessment = await Assess("Contoso", "https://contoso.com");

        var direct = assessment.Signals.Single(s => s.Name == "direct-match");

        Assert.That(direct.Score, Is.EqualTo(1d).Within(0.001d));
    }

    [Test]
    public async Task AssessAsync_AlwaysReportsAllFourSignals()
    {
        var assessment = await Assess("Acme Widgets", "https://acmewidgets.com");

        Assert.That(
            assessment.Signals.Select(s => s.Name),
            Is.EquivalentTo(new[] { "direct-match", "token-coverage", "fuzzy-similarity", "acronym" }));
    }

    [Test]
    public async Task AssessAsync_EverySignalScoreIsWithinZeroAndOne()
    {
        var assessment = await Assess("Adventure Works Cycles", "https://adventure-works.com");

        Assert.Multiple(() =>
        {
            foreach (var signal in assessment.Signals)
            {
                Assert.That(signal.Score, Is.InRange(0d, 1d), $"Signal '{signal.Name}' escaped [0,1].");
            }

            Assert.That(assessment.Score, Is.InRange(0d, 1d));
        });
    }

    [Test]
    public async Task AssessAsync_EverySignalCarriesAnExplanation()
    {
        // The specification calls for an explainable strategy: a signal with no
        // detail text cannot justify a rejection to the user.
        var assessment = await Assess("Acme", "https://google.com");

        Assert.That(assessment.Signals.All(s => !string.IsNullOrWhiteSpace(s.Detail)), Is.True);
    }

    [Test]
    public async Task Explain_MentionsTheScoreAndThreshold()
    {
        var assessment = await Assess("Acme", "https://google.com");

        var explanation = assessment.Explain();

        Assert.Multiple(() =>
        {
            Assert.That(explanation, Does.Contain("relevance"));
            Assert.That(explanation, Does.Contain("threshold"));
        });
    }

    // ---------------------------------------------------------------------
    // Configuration behaviour
    // ---------------------------------------------------------------------

    [Test]
    public async Task AssessAsync_RespectsAConfiguredThreshold()
    {
        var strict = new DomainSimilarityRelevanceStrategy(
            TestOptions.Relevance(threshold: 0.99d),
            NullLogger<DomainSimilarityRelevanceStrategy>.Instance);

        var name = CompanyName.Create("Northwind Traders");
        var url = WebsiteUrl.Create("https://northwind.com");

        var assessment = await strict.AssessAsync(name, url);

        Assert.Multiple(() =>
        {
            Assert.That(assessment.Threshold, Is.EqualTo(0.99d));
            Assert.That(assessment.IsRelevant, Is.False, "A near-perfect threshold should reject a partial match.");
        });
    }

    [Test]
    public async Task AssessAsync_WhenLocalHostsAllowed_BypassesTheCheck()
    {
        var permissive = new DomainSimilarityRelevanceStrategy(
            TestOptions.Relevance(allowLocalHosts: true),
            NullLogger<DomainSimilarityRelevanceStrategy>.Instance);

        var assessment = await permissive.AssessAsync(
            CompanyName.Create("Anything At All"),
            WebsiteUrl.Create("http://localhost:4200"));

        Assert.Multiple(() =>
        {
            Assert.That(assessment.IsRelevant, Is.True);
            Assert.That(assessment.Signals.Single().Name, Is.EqualTo("local-host-bypass"));
        });
    }

    [Test]
    public async Task AssessAsync_WhenLocalHostsDisallowed_DoesNotBypass()
    {
        var assessment = await Assess("Anything At All", "http://localhost:4200");

        Assert.That(assessment.IsRelevant, Is.False);
    }

    [Test]
    public async Task AssessAsync_IsDeterministic()
    {
        // No network call and no randomness: the same input must always produce
        // the same score, or the stored value stops being reproducible.
        var first = await Assess("Acme Widgets", "https://acme-widgets.com");
        var second = await Assess("Acme Widgets", "https://acme-widgets.com");

        Assert.That(second.Score, Is.EqualTo(first.Score));
    }

    [Test]
    public async Task AssessAsync_ReportsTheStrategyName()
    {
        var assessment = await Assess("Contoso", "https://contoso.com");

        Assert.That(assessment.Strategy, Is.EqualTo("domain-similarity/v1"));
    }

    [Test]
    public void AssessAsync_WhenCancelled_Throws()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.ThrowsAsync<OperationCanceledException>(() => _strategy.AssessAsync(
            CompanyName.Create("Contoso"),
            WebsiteUrl.Create("https://contoso.com"),
            cts.Token));
    }

    private Task<Verus.Companies.Application.Ports.RelevanceAssessment> Assess(string name, string url) =>
        _strategy.AssessAsync(CompanyName.Create(name), WebsiteUrl.Create(url));
}
