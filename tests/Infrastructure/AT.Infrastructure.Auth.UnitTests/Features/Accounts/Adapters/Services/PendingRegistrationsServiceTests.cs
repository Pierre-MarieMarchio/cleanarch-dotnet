using System.Buffers.Text;
using System.Security.Cryptography;
using AppTemplate.Application.Auth.Features.Accounts.Ports.PendingRegistrations;
using AppTemplate.Infrastructure.Auth.Common.Identity;
using AppTemplate.Infrastructure.Auth.Features.Accounts.Access.Tables;
using AppTemplate.Infrastructure.Auth.Features.Accounts.Adapters.Services;
using AppTemplate.Infrastructure.Auth.Features.Accounts.Configuration.Options;
using AppTemplate.Infrastructure.Auth.Features.Accounts.Rows.Models;
using AppTemplate.Infrastructure.Auth.UnitTests.Fixtures;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Shouldly;
using Xunit;

namespace AppTemplate.Infrastructure.Auth.UnitTests.Features.Accounts.Adapters.Services;

public sealed class PendingRegistrationsServiceTests
{
    private const string _email = "someone@identity.test";
    private const string _normalizedEmail = "SOMEONE@IDENTITY.TEST";
    private const string _password = "Correct!Horse9";
    private const string _language = "fr-CA";
    private const string _registrationIdShape = @"^[0-9a-f]{32}\.[A-Za-z0-9_-]{22}$";

    private static readonly RegistrationOptions _limits = new();

    private readonly IUserEmailStore<AppUser> _store = Substitute.For<IUserEmailStore<AppUser>, IUserPasswordStore<AppUser>>();
    private readonly IPendingRegistrationTable _table = Substitute.For<IPendingRegistrationTable>();
    private readonly RecordingPasswordHasher _hasher = new();

    private static CancellationToken TestToken => TestContext.Current.CancellationToken;

    public PendingRegistrationsServiceTests()
    {
        _store.GetUserIdAsync(Arg.Any<AppUser>(), Arg.Any<CancellationToken>())
            .Returns(callInfo => ((AppUser)callInfo[0]!).Id.ToString());
        _store.GetUserNameAsync(Arg.Any<AppUser>(), Arg.Any<CancellationToken>())
            .Returns(callInfo => ((AppUser)callInfo[0]!).UserName);
        _store.GetEmailAsync(Arg.Any<AppUser>(), Arg.Any<CancellationToken>())
            .Returns(callInfo => ((AppUser)callInfo[0]!).Email);
        _store.FindByNameAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns((AppUser?)null);
        _store.FindByEmailAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns((AppUser?)null);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EitherBranch_DerivesOneKey_WritesOneRow_AndAnswersTheSameShape(bool taken)
    {
        if (taken)
        {
            GivenTheAddressIsTaken(confirmed: true);
        }

        var started = await CreateService().StartAsync(_email, _password, TestToken);

        started.Status.ShouldBe(taken ? RegistrationStartStatus.AddressTaken : RegistrationStartStatus.CodeIssued);
        started.RegistrationId.ShouldMatch(_registrationIdShape);
        _hasher.Hashes.ShouldBe(1);
        await _table.Received(1).AddAsync(
            Arg.Is<PendingRegistrationRecord>(registration => registration.IsDecoy == taken
                && (registration.PasswordHash == null) == taken
                && registration.Email == _email
                && registration.NormalizedEmail == _normalizedEmail
                && registration.Language == _language),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AnAddressHeldByAnUnconfirmedAccount_GetsARealRegistration()
    {
        GivenTheAddressIsTaken(confirmed: false);

        var started = await CreateService().StartAsync(_email, _password, TestToken);

        started.Status.ShouldBe(RegistrationStartStatus.CodeIssued);
    }

    [Fact]
    public async Task TheRowHoldsHashesOfTheSecretAndTheCode_NeverEitherOne()
    {
        PendingRegistrationRecord? written = null;
        await _table.AddAsync(Arg.Do<PendingRegistrationRecord>(registration => written = registration), Arg.Any<CancellationToken>());

        var started = await CreateService().StartAsync(_email, _password, TestToken);

        string code = started.VerificationCode.ShouldNotBeNull();
        code.ShouldMatch($"^[0-9]{{{PendingRegistrationsService.CodeLength}}}$");
        PendingRegistrationsService.TryParse(started.RegistrationId, out var id, out byte[] secret).ShouldBeTrue();
        written.ShouldNotBeNull();
        written.Id.ShouldBe(id);
        written.SecretHash.ShouldBe(Base64Url.EncodeToString(SHA256.HashData(secret)));
        written.CodeHash.ShouldBe(PendingRegistrationsService.ComputeCodeHash(secret, code));
        written.CodeHash.ShouldNotContain(code);
        written.PasswordHash.ShouldBe(RecordingPasswordHasher.Hash);
        written.CodeExpiresAt.ShouldBe(written.CreatedAt + _limits.CodeLifetime);
        written.ExpiresAt.ShouldBe(written.CreatedAt + _limits.AttemptLifetime);
    }

    [Fact]
    public async Task PastTheBudget_TheSameKeyIsDerived_AndNoRowIsWritten()
    {
        _table.CountCodesIssuedSinceAsync(_normalizedEmail, Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(_limits.MaxCodesPerHour);

        var started = await CreateService().StartAsync(_email, _password, TestToken);

        started.Status.ShouldBe(RegistrationStartStatus.Withheld);
        started.RegistrationId.ShouldMatch(_registrationIdShape);
        started.VerificationCode.ShouldBeNull();
        _hasher.Hashes.ShouldBe(1);
        await _table.DidNotReceive().AddAsync(Arg.Any<PendingRegistrationRecord>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ARowThatARaceCarriedPastTheBudget_IsTakenBackAndWithheld()
    {
        _table.CountCodesIssuedSinceAsync(_normalizedEmail, Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(_limits.MaxCodesPerHour - 1, _limits.MaxCodesPerHour - 1, _limits.MaxCodesPerHour + 1);

        var started = await CreateService().StartAsync(_email, _password, TestToken);

        started.Status.ShouldBe(RegistrationStartStatus.Withheld);
        PendingRegistrationsService.TryParse(started.RegistrationId, out var id, out _).ShouldBeTrue();
        await _table.Received(1).DeleteAsync(id, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AWeakPassword_IsTheSameRejectionWhetherOrNotTheAddressIsTaken(bool taken)
    {
        if (taken)
        {
            GivenTheAddressIsTaken(confirmed: true);
        }

        var started = await CreateService().StartAsync(_email, "short", TestToken);

        started.Status.ShouldBe(RegistrationStartStatus.Rejected);
        started.PasswordRejection.ShouldNotBeNullOrEmpty();
        started.EmailRejection.ShouldBeNull();
        _hasher.Hashes.ShouldBe(0);
        await _table.DidNotReceive().AddAsync(Arg.Any<PendingRegistrationRecord>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("no-separator")]
    [InlineData("not-a-guid.AAAAAAAAAAAAAAAAAAAAAA")]
    [InlineData("0123456789abcdef0123456789abcdef.")]
    [InlineData("0123456789abcdef0123456789abcdef.AAAA")]
    [InlineData("0123456789abcdef0123456789abcdef.AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    [InlineData("0123456789abcdef0123456789abcdef.!!!!!!!!!!!!!!!!!!!!!!")]
    public async Task AMalformedIdentifier_IsInvalid_AndReadsNothing(string? registrationId)
    {
        PendingRegistrationsService.TryParse(registrationId, out _, out _).ShouldBeFalse();

        (await CreateService().VerifyAsync(registrationId!, "12345678", TestToken))
            .ShouldBe(RegistrationVerificationOutcome.Invalid);
        (await CreateService().ResendAsync(registrationId!, TestToken)).ShouldBe(RegistrationResendOutcome.Refused);
        await _table.DidNotReceive().FindAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void AWellFormedIdentifier_Parses() =>
        PendingRegistrationsService.TryParse("0123456789abcdef0123456789abcdef.AAAAAAAAAAAAAAAAAAAAAA", out _, out _)
            .ShouldBeTrue();

    private static AppUser ExistingAccount(bool confirmed) => new()
    {
        Id = Guid.CreateVersion7(),
        UserName = _email,
        Email = _email,
        EmailConfirmed = confirmed,
    };

    private void GivenTheAddressIsTaken(bool confirmed) =>
        _store.FindByEmailAsync(_normalizedEmail, Arg.Any<CancellationToken>()).Returns(ExistingAccount(confirmed));

    private PendingRegistrationsService CreateService()
    {
        var userManager = new UserManager<AppUser>(
            _store,
            new OptionsWrapper<IdentityOptions>(new IdentityOptions
            {
                User = { RequireUniqueEmail = true, AllowedUserNameCharacters = string.Empty },
            }),
            _hasher,
            [new UserValidator<AppUser>()],
            [new PasswordValidator<AppUser>()],
            new UpperInvariantLookupNormalizer(),
            new IdentityErrorDescriber(),
            Substitute.For<IServiceProvider>(),
            NullLogger<UserManager<AppUser>>.Instance);

        return new PendingRegistrationsService(
            _table,
            userManager,
            new FixedLanguage(_language),
            TheClock.Start(),
            new OptionsWrapper<RegistrationOptions>(_limits));
    }
}
