using AppTemplate.Application.Auth.Features.Accounts.Ports.Accounts;
using AppTemplate.Application.Auth.Features.Accounts.Ports.PendingRegistrations;
using AppTemplate.Infrastructure.Auth.Common.Identity;
using AppTemplate.Infrastructure.Auth.Features.ExternalLogins.Adapters.Services;
using AppTemplate.Infrastructure.Auth.UnitTests.Fixtures;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using Shouldly;
using Xunit;

namespace AppTemplate.Infrastructure.Auth.UnitTests.Features.ExternalLogins.Adapters.Services;

public sealed class ExternalLoginsServiceTests : IDisposable
{
    private const string _provider = "google";
    private const string _subject = "108412345678901234567";

    private readonly AccountRows _rows = new();
    private readonly IAppUserDirectory _directory = Substitute.For<IAppUserDirectory>();
    private readonly IPendingRegistrations _pendingRegistrations = Substitute.For<IPendingRegistrations>();
    private readonly IdentityOptions _identityOptions = new()
    {
        User = { RequireUniqueEmail = true, AllowedUserNameCharacters = string.Empty },
    };
    private readonly FakeTimeProvider _clock = TheClock.Start();

    private static CancellationToken TestToken => TestContext.Current.CancellationToken;

    public void Dispose() => _rows.Dispose();

    [Fact]
    public async Task FindByExternalLoginAsync_ReturnsTheAccountThePairIsAttachedTo()
    {
        var user = _rows.Add("someone", "someone@example.com", emailConfirmed: true);
        _rows.Link(user.Id, _provider, _subject);

        var account = await CreateService().FindByExternalLoginAsync(_provider, _subject, TestToken);

        account.ShouldNotBeNull();
        account.UserId.ShouldBe(user.Id);
        account.Email.ShouldBe("someone@example.com");
    }

    [Fact]
    public async Task FindByExternalLoginAsync_ReturnsNothingWhenThePairIsAttachedToNobody()
    {
        _rows.Add("someone", "someone@example.com", emailConfirmed: true);

        (await CreateService().FindByExternalLoginAsync(_provider, _subject, TestToken)).ShouldBeNull();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FindByEmailAsync_CarriesWhetherTheAddressWasEverConfirmed(bool confirmed)
    {
        _rows.Add("someone", "someone@example.com", confirmed);

        var match = await CreateService().FindByEmailAsync("someone@example.com", TestToken);

        match.ShouldNotBeNull();
        match.EmailConfirmed.ShouldBe(confirmed);
    }

    [Fact]
    public async Task FindByEmailAsync_ReturnsNothingWhenNoAccountHoldsTheAddress() =>
        (await CreateService().FindByEmailAsync("nobody@example.com", TestToken)).ShouldBeNull();

    [Fact]
    public async Task LinkAsync_AttachesThePairToAnExistingAccount()
    {
        var user = GivenTheAccountExists("someone", "someone@example.com");

        bool linked = await CreateService().LinkAsync(user.Id, _provider, _subject, TestToken);

        linked.ShouldBeTrue();
        _rows.IsLinked(user.Id, _provider, _subject).ShouldBeTrue();
    }

    [Fact]
    public async Task LinkAsync_RefusesWhenTheAccountDoesNotExist()
    {
        _directory.FindByIdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns((AppUser?)null);

        bool linked = await CreateService().LinkAsync(Guid.CreateVersion7(), _provider, _subject, TestToken);

        linked.ShouldBeFalse();
    }

    [Fact]
    public async Task LinkAsync_RefusesWhenThePairIsAlreadyAttachedToSomebodyElse()
    {
        var other = _rows.Add("first", "first@example.com", emailConfirmed: true);
        _rows.Link(other.Id, _provider, _subject);

        var user = GivenTheAccountExists("second", "second@example.com");

        bool linked = await CreateService().LinkAsync(user.Id, _provider, _subject, TestToken);

        linked.ShouldBeFalse();
        _rows.IsLinked(user.Id, _provider, _subject).ShouldBeFalse();
    }

    [Fact]
    public async Task ProvisionAsync_CreatesAnAccountAndAttachesTheProviderIdentityToIt()
    {
        var creation = await CreateService().ProvisionAsync("someone@example.com", _provider, _subject, TestToken);

        var account = creation.Account.ShouldNotBeNull();
        account.Email.ShouldBe("someone@example.com");
        _rows.IsLinked(account.UserId, _provider, _subject).ShouldBeTrue();
    }

    [Fact]
    public async Task ProvisionAsync_EnrolsAConfirmedPasswordlessAccount_InTheLanguageOfTheRequest()
    {
        await CreateService().ProvisionAsync("someone@example.com", _provider, _subject, TestToken);

        var user = _rows.Users.ShouldHaveSingleItem();
        user.EmailConfirmed.ShouldBeTrue();
        user.PasswordHash.ShouldBeNull();
        user.Language.ShouldBe("fr");
        user.CreatedAt.ShouldBe(_clock.GetUtcNow());
    }

    [Fact]
    public async Task ProvisionAsync_UsesTheAddressAsTheUserName()
    {
        await CreateService().ProvisionAsync("rené.dupont+news@example.com", _provider, _subject, TestToken);

        _rows.Users.ShouldHaveSingleItem().UserName.ShouldBe("rené.dupont+news@example.com");
    }

    [Fact]
    public async Task ProvisionAsync_ReportsARefusedLink_SoTheEnrolmentIsAbandoned()
    {
        var other = _rows.Add("first", "first@example.com", emailConfirmed: true);
        _rows.Link(other.Id, _provider, _subject);

        var creation = await CreateService().ProvisionAsync("someone@example.com", _provider, _subject, TestToken);

        creation.Status.ShouldBe(AccountCreationStatus.Rejected);
        await _pendingRegistrations.DidNotReceiveWithAnyArgs().DeleteForAddressAsync(default!, TestToken);
    }

    [Fact]
    public async Task ProvisionAsync_EndsThePendingRegistrationsOfTheAddress()
    {
        await CreateService().ProvisionAsync("someone@example.com", _provider, _subject, TestToken);

        await _pendingRegistrations.Received(1).DeleteForAddressAsync("someone@example.com", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ProvisionAsync_ObservesCancellationOnEntry()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(
            () => CreateService().ProvisionAsync("someone@example.com", _provider, _subject, cancelled.Token));
    }

    private AppUser GivenTheAccountExists(string userName, string email)
    {
        var user = _rows.Add(userName, email, emailConfirmed: true);

        _directory.FindByIdAsync(user.Id, Arg.Any<CancellationToken>()).Returns(user);

        return user;
    }

    private ExternalLoginsService CreateService()
    {
        var userManager = CreateUserManager();

        return new(
            userManager,
            _directory,
            new EnrolmentWithoutTransaction(userManager),
            _pendingRegistrations,
            new FixedLanguage("fr"),
            _clock);
    }

    private UserManager<AppUser> CreateUserManager() =>
        new(
            _rows,
            new OptionsWrapper<IdentityOptions>(_identityOptions),
            Substitute.For<IPasswordHasher<AppUser>>(),
            [new UserValidator<AppUser>()],
            [],
            new UpperInvariantLookupNormalizer(),
            new IdentityErrorDescriber(),
            Substitute.For<IServiceProvider>(),
            NullLogger<UserManager<AppUser>>.Instance);

    private sealed class EnrolmentWithoutTransaction(UserManager<AppUser> userManager) : IConfirmedAccountEnrolment
    {
        public async Task<EnrolmentOutcome> EnrolAsync(
            Func<AppUser> newAccount,
            Func<AppUser, Task<bool>> completeAsync,
            CancellationToken cancellationToken = default)
        {
            var account = newAccount();

            if (!(await userManager.CreateAsync(account)).Succeeded)
            {
                return EnrolmentOutcome.AddressTaken;
            }

            return await completeAsync(account) ? EnrolmentOutcome.Created(account, null) : EnrolmentOutcome.Rejected;
        }
    }
}
