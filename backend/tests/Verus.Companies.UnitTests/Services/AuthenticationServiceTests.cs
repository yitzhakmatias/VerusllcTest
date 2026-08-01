using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Verus.Companies.Application.Common;
using Verus.Companies.Application.Dtos;
using Verus.Companies.Application.Ports;
using Verus.Companies.Application.Services;
using Verus.Companies.Infrastructure.Security;

namespace Verus.Companies.UnitTests.Services;

[TestFixture]
public sealed class AuthenticationServiceTests
{
    private static readonly AuthenticatedUser Alice =
        new(Guid.NewGuid(), "alice", "Alice Example", ["user"]);

    private IUserRepository _users = null!;
    private IAccessTokenIssuer _issuer = null!;
    private FixedClock _clock = null!;
    private AuthenticationService _service = null!;

    [SetUp]
    public void SetUp()
    {
        _clock = new FixedClock();
        _users = Substitute.For<IUserRepository>();
        _issuer = Substitute.For<IAccessTokenIssuer>();

        _issuer.Issue(Arg.Any<AuthenticatedUser>())
            .Returns(new IssuedToken("token-value", _clock.UtcNow.AddMinutes(60)));

        _service = new AuthenticationService(
            _users,
            _issuer,
            _clock,
            NullLogger<AuthenticationService>.Instance);
    }

    [Test]
    public async Task LoginAsync_WithCorrectCredentials_IssuesAToken()
    {
        GivenUserExists(passwordValid: true);

        var result = await _service.LoginAsync(new LoginRequest { Username = "alice", Password = "correct" });

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.AccessToken, Is.EqualTo("token-value"));
            Assert.That(result.Value.TokenType, Is.EqualTo("Bearer"));
            Assert.That(result.Value.ExpiresIn, Is.EqualTo(3600));
            Assert.That(result.Value.User.Username, Is.EqualTo("alice"));
            Assert.That(result.Value.User.Roles, Does.Contain("user"));
        });
    }

    [Test]
    public async Task LoginAsync_WithWrongPassword_IsUnauthorized()
    {
        GivenUserExists(passwordValid: false);

        var result = await _service.LoginAsync(new LoginRequest { Username = "alice", Password = "wrong" });

        Assert.That(result.PrimaryErrorType, Is.EqualTo(ErrorType.Unauthorized));
    }

    [Test]
    public async Task LoginAsync_WithUnknownUser_IsUnauthorized()
    {
        _users.FindByUsernameAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns((AuthenticatedUser?)null);

        var result = await _service.LoginAsync(new LoginRequest { Username = "nobody", Password = "x" });

        Assert.That(result.PrimaryErrorType, Is.EqualTo(ErrorType.Unauthorized));
    }

    [Test]
    public async Task LoginAsync_DoesNotRevealWhetherTheUsernameExists()
    {
        // Different messages for "no such user" and "wrong password" would let an
        // attacker enumerate valid accounts.
        _users.FindByUsernameAsync("ghost", Arg.Any<CancellationToken>()).Returns((AuthenticatedUser?)null);
        var unknown = await _service.LoginAsync(new LoginRequest { Username = "ghost", Password = "x" });

        GivenUserExists(passwordValid: false);
        var wrongPassword = await _service.LoginAsync(new LoginRequest { Username = "alice", Password = "x" });

        Assert.That(unknown.Errors[0].Message, Is.EqualTo(wrongPassword.Errors[0].Message));
    }

    [Test]
    public async Task LoginAsync_WithUnknownUser_DoesNotIssueAToken()
    {
        _users.FindByUsernameAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns((AuthenticatedUser?)null);

        await _service.LoginAsync(new LoginRequest { Username = "nobody", Password = "x" });

        _issuer.DidNotReceive().Issue(Arg.Any<AuthenticatedUser>());
    }

    [TestCase("", "password")]
    [TestCase("alice", "")]
    [TestCase("  ", "  ")]
    public async Task LoginAsync_WithMissingCredentials_FailsValidation(string username, string password)
    {
        var result = await _service.LoginAsync(new LoginRequest { Username = username, Password = password });

        Assert.That(result.PrimaryErrorType, Is.EqualTo(ErrorType.Validation));
    }

    private void GivenUserExists(bool passwordValid)
    {
        _users.FindByUsernameAsync("alice", Arg.Any<CancellationToken>()).Returns(Alice);
        _users.VerifyPasswordAsync(Alice, Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(passwordValid);
    }
}

[TestFixture]
public sealed class PasswordHasherTests
{
    [Test]
    public void Hash_ThenVerify_WithTheCorrectPassword_Succeeds()
    {
        var hash = PasswordHasher.Hash("Passw0rd!");

        Assert.That(PasswordHasher.Verify("Passw0rd!", hash), Is.True);
    }

    [Test]
    public void Verify_WithTheWrongPassword_Fails()
    {
        var hash = PasswordHasher.Hash("Passw0rd!");

        Assert.That(PasswordHasher.Verify("passw0rd!", hash), Is.False);
    }

    [Test]
    public void Hash_ProducesADifferentValueEachTime()
    {
        // A per-password salt is what stops two users with the same password from
        // being visibly identical in the store.
        var first = PasswordHasher.Hash("Passw0rd!");
        var second = PasswordHasher.Hash("Passw0rd!");

        Assert.That(first, Is.Not.EqualTo(second));
    }

    [Test]
    public void Hash_EmbedsTheIterationCount()
    {
        var hash = PasswordHasher.Hash("Passw0rd!", iterations: 1000);

        Assert.That(hash, Does.StartWith("1000."));
    }

    [Test]
    public void Verify_AcceptsAHashCreatedWithADifferentIterationCount()
    {
        // Storing the parameters alongside the hash is what makes the cost factor
        // upgradable without invalidating existing credentials.
        var hash = PasswordHasher.Hash("Passw0rd!", iterations: 5000);

        Assert.That(PasswordHasher.Verify("Passw0rd!", hash), Is.True);
    }

    [TestCase("")]
    [TestCase("not-a-hash")]
    [TestCase("abc.def.ghi")]
    [TestCase("1000.notbase64!.alsonot!")]
    [TestCase("0..")]
    public void Verify_WithAMalformedHash_ReturnsFalseWithoutThrowing(string storedHash)
    {
        Assert.That(PasswordHasher.Verify("Passw0rd!", storedHash), Is.False);
    }

    [Test]
    public void Hash_WithAnEmptyPassword_Throws()
    {
        Assert.Throws<ArgumentException>(() => PasswordHasher.Hash(""));
    }
}
