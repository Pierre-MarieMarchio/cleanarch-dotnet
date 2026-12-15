using System.Buffers.Text;
using System.Data;
using System.Data.Common;
using System.Globalization;
using System.Security.Cryptography;
using AppTemplate.Application.Auth.Features.Accounts.Ports.PendingRegistrations;
using AppTemplate.Infrastructure.Auth.Common.Contexts;
using AppTemplate.Infrastructure.Auth.Features.Accounts.Adapters.Services;
using AppTemplate.Infrastructure.Auth.Features.Accounts.Configuration.Options;
using AppTemplate.Infrastructure.Auth.IntegrationTests.Fixtures;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Shouldly;
using Xunit;

namespace AppTemplate.Infrastructure.Auth.IntegrationTests.Features.Accounts.Adapters.Services;

public sealed class PendingRegistrationsServiceTests(GrantTableFixture fixture)
    : IClassFixture<GrantTableFixture>, IAsyncDisposable
{
    private const string _password = "Correct!Horse9";

    private static readonly RegistrationOptions _limits = new();

    private static readonly string _table = DatabaseServer.Table(AuthDbContext.IdentitySchema, "PendingRegistrations");

    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 3, 2, 9, 0, 0, TimeSpan.Zero));

    private ServiceProvider? _services;

    private static CancellationToken TestToken => TestContext.Current.CancellationToken;

    private ServiceProvider Services => _services ??= fixture.ComposeWith(
        services => services.AddSingleton<TimeProvider>(_clock));

    public async ValueTask DisposeAsync()
    {
        if (_services is not null)
        {
            await _services.DisposeAsync();
        }
    }

    [Fact]
    public async Task TheMailedCode_Verifies_AndHandsBackTheRegistrationsAddressPasswordHashAndLanguage()
    {
        string email = AnAddress();
        var started = await StartAsync(email);

        started.Status.ShouldBe(RegistrationStartStatus.CodeIssued);

        var verification = await VerifyAsync(started.RegistrationId, started.VerificationCode!);

        verification.Verified.ShouldBeTrue();
        verification.Email.ShouldBe(email);
        verification.Language.ShouldBe("en");
        verification.PasswordHash.ShouldNotBeNullOrEmpty();
        verification.PasswordHash.ShouldNotContain(_password);
    }

    [Fact]
    public async Task ARegistrationForATakenAddress_TakesTheSameShape_AndStoresNoPassword()
    {
        var owner = await fixture.CreateUserAsync(TestToken);
        string free = AnAddress();

        var decoy = await StartAsync(owner.Email!);
        var real = await StartAsync(free);

        decoy.Status.ShouldBe(RegistrationStartStatus.AddressTaken);
        decoy.VerificationCode.ShouldBeNull();
        decoy.RegistrationId.Length.ShouldBe(real.RegistrationId.Length);
        decoy.RegistrationId.ShouldMatch(@"^[0-9a-f]{32}\.[A-Za-z0-9_-]{22}$");
        real.RegistrationId.ShouldMatch(@"^[0-9a-f]{32}\.[A-Za-z0-9_-]{22}$");

        var stored = await StoredAsync(decoy.RegistrationId);
        stored.IsDecoy.ShouldBeTrue();
        stored.HoldsAPassword.ShouldBeFalse("a registration for a taken address must never hold a password to install.");
        (await StoredAsync(real.RegistrationId)).HoldsAPassword.ShouldBeTrue();
        (await StoredAsync(real.RegistrationId)).IsDecoy.ShouldBeFalse();
    }

    [Fact]
    public async Task ARegistrationForATakenAddress_NeverVerifies_EvenWithItsOwnCode()
    {
        var owner = await fixture.CreateUserAsync(TestToken);
        var decoy = await StartAsync(owner.Email!);
        await GivenItsCodeIsAsync(decoy.RegistrationId, "12345678");

        (await VerifyAsync(decoy.RegistrationId, "12345678")).ShouldBe(RegistrationVerificationOutcome.Invalid);
    }

    [Fact]
    public async Task AWrongCode_IsInvalid_AndSpendsATry()
    {
        var started = await StartAsync(AnAddress());

        (await VerifyAsync(started.RegistrationId, WrongCode(started))).ShouldBe(RegistrationVerificationOutcome.Invalid);

        (await StoredAsync(started.RegistrationId)).FailedAttempts.ShouldBe(1);
        (await VerifyAsync(started.RegistrationId, started.VerificationCode!)).Verified.ShouldBeTrue();
    }

    [Fact]
    public async Task AnExpiredCode_IsInvalid()
    {
        var started = await StartAsync(AnAddress());

        _clock.Advance(_limits.CodeLifetime);

        (await VerifyAsync(started.RegistrationId, started.VerificationCode!)).ShouldBe(RegistrationVerificationOutcome.Invalid);
    }

    [Fact]
    public async Task OneRegistrationsCode_DoesNotVerifyAnotherForTheSameAddress()
    {
        string email = AnAddress();
        var first = await StartAsync(email);
        var second = await StartAsync(email);

        (await VerifyAsync(second.RegistrationId, first.VerificationCode!)).Verified.ShouldBe(
            first.VerificationCode == second.VerificationCode,
            "a code is bound to the registration it was mailed for.");
        (await VerifyAsync(ForgedId(first.RegistrationId), first.VerificationCode!)).ShouldBe(
            RegistrationVerificationOutcome.Invalid,
            "an identifier with the right id and another secret is no one's registration.");
    }

    [Fact]
    public async Task OnceItsTriesAreSpent_EvenTheRightCodeIsInvalid()
    {
        var started = await StartAsync(AnAddress());

        for (int attempt = 0; attempt < _limits.MaxFailedAttempts; attempt++)
        {
            await VerifyAsync(started.RegistrationId, WrongCode(started));
        }

        (await VerifyAsync(started.RegistrationId, started.VerificationCode!)).ShouldBe(RegistrationVerificationOutcome.Invalid);
        (await StoredAsync(started.RegistrationId)).FailedAttempts.ShouldBe(_limits.MaxFailedAttempts);
    }

    [Fact]
    public async Task SimultaneousGuesses_SpendNoMoreThanTheTriesACodeAllows()
    {
        var started = await StartAsync(AnAddress());
        var rendezvous = new Rendezvous(participants: 12);

        var guesses = await Task.WhenAll(Enumerable.Range(0, 12).Select(guess => GuessAsync(
            started.RegistrationId,
            guess == 11 ? started.VerificationCode! : WrongCode(started, guess),
            rendezvous)));

        (await StoredAsync(started.RegistrationId)).FailedAttempts.ShouldBe(
            _limits.MaxFailedAttempts,
            "each guess spends its try in one conditional update before the code is compared, so twelve " +
            "guesses at once still get no more comparisons than one code allows.");
        guesses.Count(guess => guess).ShouldBeLessThanOrEqualTo(1);
        (await VerifyAsync(started.RegistrationId, started.VerificationCode!)).ShouldBe(RegistrationVerificationOutcome.Invalid);
    }

    [Fact]
    public async Task AResentCode_ReplacesThePreviousOne()
    {
        string email = AnAddress();
        var started = await StartAsync(email);

        var resent = await ResendAsync(started.RegistrationId);

        resent.Status.ShouldBe(RegistrationResendStatus.CodeIssued);
        resent.Email.ShouldBe(email);
        resent.Language.ShouldBe("en");
        (await VerifyAsync(started.RegistrationId, started.VerificationCode!)).Verified.ShouldBe(
            resent.VerificationCode == started.VerificationCode,
            "a resent code replaces the one before it.");
        (await VerifyAsync(started.RegistrationId, resent.VerificationCode!)).Verified.ShouldBeTrue();
    }

    [Fact]
    public async Task AResendForATakenAddress_DoesTheSameWork_AndIssuesNoUsableCode()
    {
        var owner = await fixture.CreateUserAsync(TestToken);
        var decoy = await StartAsync(owner.Email!);
        string before = (await StoredAsync(decoy.RegistrationId)).CodeHash;

        var resent = await ResendAsync(decoy.RegistrationId);

        resent.Status.ShouldBe(RegistrationResendStatus.AddressTaken);
        resent.VerificationCode.ShouldBeNull();
        var stored = await StoredAsync(decoy.RegistrationId);
        stored.CodeHash.ShouldNotBe(before);
        stored.Resends.ShouldBe(1);
    }

    [Fact]
    public async Task ResendsStopAtTheirCap()
    {
        var started = await StartAsync(AnAddress());

        for (int resend = 0; resend < _limits.MaxResends; resend++)
        {
            _clock.Advance(TimeSpan.FromMinutes(1));
            (await ResendAsync(started.RegistrationId)).Status.ShouldBe(RegistrationResendStatus.CodeIssued);
        }

        (await ResendAsync(started.RegistrationId)).ShouldBe(RegistrationResendOutcome.Refused);
    }

    [Fact]
    public async Task ARegistrationWhoseCodeSpentItsTries_CannotBeResent()
    {
        var started = await StartAsync(AnAddress());

        for (int attempt = 0; attempt < _limits.MaxFailedAttempts; attempt++)
        {
            await VerifyAsync(started.RegistrationId, WrongCode(started));
        }

        (await ResendAsync(started.RegistrationId)).ShouldBe(RegistrationResendOutcome.Refused);
    }

    [Fact]
    public async Task AResentCode_NeverOutlivesItsRegistration()
    {
        var started = await StartAsync(AnAddress());

        var beforeTheEnd = TimeSpan.FromMinutes(1);
        _clock.Advance(_limits.AttemptLifetime - beforeTheEnd);
        var resent = await ResendAsync(started.RegistrationId);
        resent.Status.ShouldBe(RegistrationResendStatus.CodeIssued);

        _clock.Advance(beforeTheEnd);

        (await VerifyAsync(started.RegistrationId, resent.VerificationCode!)).ShouldBe(
            RegistrationVerificationOutcome.Invalid,
            "a registration dies when its lifetime from its start is over, whatever was resent.");
        (await ResendAsync(started.RegistrationId)).ShouldBe(RegistrationResendOutcome.Refused);
    }

    [Fact]
    public async Task PastTheHourlyBudget_ARegistrationIsAnsweredAlike_AndWritesNothing()
    {
        string email = AnAddress();

        for (int start = 0; start < _limits.MaxCodesPerHour; start++)
        {
            (await StartAsync(email)).Status.ShouldBe(RegistrationStartStatus.CodeIssued);
        }

        var withheld = await StartAsync(email);

        withheld.Status.ShouldBe(RegistrationStartStatus.Withheld);
        withheld.VerificationCode.ShouldBeNull();
        withheld.RegistrationId.ShouldMatch(@"^[0-9a-f]{32}\.[A-Za-z0-9_-]{22}$");
        (await CountAsync(email)).ShouldBe(_limits.MaxCodesPerHour);
        (await VerifyAsync(withheld.RegistrationId, "00000000")).ShouldBe(RegistrationVerificationOutcome.Invalid);

        _clock.Advance(TimeSpan.FromHours(1));

        (await StartAsync(email)).Status.ShouldBe(RegistrationStartStatus.CodeIssued);
    }

    [Fact]
    public async Task PastTheBudget_AResendIsWithheld_AndNamesNoAccountForAFreeAddress()
    {
        string email = AnAddress();
        var first = await StartAsync(email);

        for (int start = 1; start < _limits.MaxCodesPerHour; start++)
        {
            (await StartAsync(email)).Status.ShouldBe(RegistrationStartStatus.CodeIssued);
        }

        var withheldStart = await StartAsync(email);
        var withheldResend = await ResendAsync(first.RegistrationId);

        withheldStart.Status.ShouldBe(RegistrationStartStatus.Withheld);
        withheldStart.HolderId.ShouldBeNull();
        withheldResend.Status.ShouldBe(RegistrationResendStatus.Withheld);
        withheldResend.HolderId.ShouldBeNull();
        withheldResend.VerificationCode.ShouldBeNull();
        (await CountAsync(email)).ShouldBe(_limits.MaxCodesPerHour);
    }

    [Fact]
    public async Task PastTheBudget_AWithheldRegistrationOrResend_NamesTheAccountThatHoldsTheAddress()
    {
        var owner = await fixture.CreateUserAsync(TestToken);
        var first = await StartAsync(owner.Email!);

        for (int start = 1; start < _limits.MaxCodesPerHour; start++)
        {
            (await StartAsync(owner.Email!)).Status.ShouldBe(RegistrationStartStatus.AddressTaken);
        }

        var withheldStart = await StartAsync(owner.Email!);
        var withheldResend = await ResendAsync(first.RegistrationId);

        withheldStart.Status.ShouldBe(RegistrationStartStatus.Withheld);
        withheldStart.HolderId.ShouldBe(owner.Id);
        withheldResend.Status.ShouldBe(RegistrationResendStatus.Withheld);
        withheldResend.HolderId.ShouldBe(owner.Id);
    }

    [Fact]
    public async Task AResentCode_CountsAgainstTheBudget()
    {
        string email = AnAddress();
        var started = await StartAsync(email);

        for (int resend = 0; resend < _limits.MaxResends; resend++)
        {
            (await ResendAsync(started.RegistrationId)).Status.ShouldBe(RegistrationResendStatus.CodeIssued);
        }

        for (int start = 1 + _limits.MaxResends; start < _limits.MaxCodesPerHour; start++)
        {
            (await StartAsync(email)).Status.ShouldBe(RegistrationStartStatus.CodeIssued);
        }

        (await StartAsync(email)).Status.ShouldBe(RegistrationStartStatus.Withheld);
    }

    [Fact]
    public async Task PastTheDailyBudget_HoursOfQuietDoNotRefillIt()
    {
        string email = AnAddress();

        for (int hour = 0; hour < _limits.MaxCodesPerDay / _limits.MaxCodesPerHour; hour++)
        {
            for (int start = 0; start < _limits.MaxCodesPerHour; start++)
            {
                (await StartAsync(email)).Status.ShouldBe(RegistrationStartStatus.CodeIssued);
            }

            _clock.Advance(TimeSpan.FromMinutes(61));
        }

        (await StartAsync(email)).Status.ShouldBe(RegistrationStartStatus.Withheld);

        _clock.Advance(TimeSpan.FromDays(1));

        (await StartAsync(email)).Status.ShouldBe(RegistrationStartStatus.CodeIssued);
    }

    [Fact]
    public async Task SimultaneousRegistrations_NeverIssueMoreCodesThanTheBudget()
    {
        string email = AnAddress();
        var rendezvous = new Rendezvous(participants: 8);

        var starts = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => StartAsync(email, rendezvous)));

        starts.Count(start => start.Status is RegistrationStartStatus.CodeIssued).ShouldBeLessThanOrEqualTo(_limits.MaxCodesPerHour);
        (await CountAsync(email)).ShouldBe(starts.Count(start => start.Status is RegistrationStartStatus.CodeIssued));
    }

    [Fact]
    public async Task DeletingForAnAddress_RemovesEveryRegistrationOfThatAddressAlone()
    {
        string email = AnAddress();
        string other = AnAddress();
        await StartAsync(email);
        await StartAsync(email.ToUpperInvariant());
        await StartAsync(other);

        int deleted;

        await using (var scope = Services.CreateAsyncScope())
        {
            deleted = await scope.ServiceProvider.GetRequiredService<IPendingRegistrations>()
                .DeleteForAddressAsync(email, TestToken);
        }

        deleted.ShouldBe(2);
        (await CountAsync(email)).ShouldBe(0);
        (await CountAsync(other)).ShouldBe(1);
    }

    private async Task<RegistrationStartOutcome> StartAsync(string email, Rendezvous? rendezvous = null)
    {
        await using var scope = Services.CreateAsyncScope();
        var registrations = scope.ServiceProvider.GetRequiredService<IPendingRegistrations>();

        if (rendezvous is not null)
        {
            await scope.ServiceProvider.GetRequiredService<AuthDbContext>().Database.OpenConnectionAsync(TestToken);
            await rendezvous.ArriveAsync(TestToken);
        }

        return await registrations.StartAsync(email, _password, TestToken);
    }

    private async Task<RegistrationResendOutcome> ResendAsync(string registrationId)
    {
        await using var scope = Services.CreateAsyncScope();

        return await scope.ServiceProvider.GetRequiredService<IPendingRegistrations>()
            .ResendAsync(registrationId, TestToken);
    }

    private async Task<RegistrationVerificationOutcome> VerifyAsync(string registrationId, string code)
    {
        await using var scope = Services.CreateAsyncScope();

        return await scope.ServiceProvider.GetRequiredService<IPendingRegistrations>()
            .VerifyAsync(registrationId, code, TestToken);
    }

    private async Task<bool> GuessAsync(string registrationId, string code, Rendezvous rendezvous)
    {
        await using var scope = Services.CreateAsyncScope();
        var registrations = scope.ServiceProvider.GetRequiredService<IPendingRegistrations>();

        await scope.ServiceProvider.GetRequiredService<AuthDbContext>().Database.OpenConnectionAsync(TestToken);
        await rendezvous.ArriveAsync(TestToken);

        return (await registrations.VerifyAsync(registrationId, code, TestToken)).Verified;
    }

    private async Task<StoredRegistration> StoredAsync(string registrationId)
    {
        await using var scope = Services.CreateAsyncScope();
        await using var command = await CommandAsync(
            scope,
            $"""
            SELECT "FailedAttempts", "Resends", "IsDecoy", "PasswordHash", "CodeHash"
            FROM {_table} WHERE "SecretHash" = @secretHash
            """,
            ("secretHash", SecretHashOf(registrationId)));
        await using var reader = await command.ExecuteReaderAsync(TestToken);

        (await reader.ReadAsync(TestToken)).ShouldBeTrue($"no registration is stored for {registrationId}.");

        return new StoredRegistration(
            Convert.ToInt32(reader.GetValue(0), CultureInfo.InvariantCulture),
            Convert.ToInt32(reader.GetValue(1), CultureInfo.InvariantCulture),
            Convert.ToBoolean(reader.GetValue(2), CultureInfo.InvariantCulture),
            !await reader.IsDBNullAsync(3, TestToken),
            reader.GetString(4));
    }

    private async Task<int> CountAsync(string email)
    {
        await using var scope = Services.CreateAsyncScope();
        await using var command = await CommandAsync(
            scope,
            $"""SELECT count(*) FROM {_table} WHERE "NormalizedEmail" = @normalizedEmail""",
            ("normalizedEmail", email.ToUpperInvariant()));

        return Convert.ToInt32(await command.ExecuteScalarAsync(TestToken), CultureInfo.InvariantCulture);
    }

    private async Task GivenItsCodeIsAsync(string registrationId, string code)
    {
        PendingRegistrationsService.TryParse(registrationId, out _, out byte[] secret).ShouldBeTrue();

        await using var scope = Services.CreateAsyncScope();
        await using var command = await CommandAsync(
            scope,
            $"""UPDATE {_table} SET "CodeHash" = @codeHash WHERE "SecretHash" = @secretHash""",
            ("codeHash", PendingRegistrationsService.ComputeCodeHash(secret, code)),
            ("secretHash", SecretHashOf(registrationId)));

        (await command.ExecuteNonQueryAsync(TestToken)).ShouldBe(1);
    }

    private static async Task<DbCommand> CommandAsync(
        AsyncServiceScope scope,
        string text,
        params (string Name, object Value)[] parameters)
    {
        var connection = scope.ServiceProvider.GetRequiredService<AuthDbContext>().Database.GetDbConnection();

        if (connection.State != ConnectionState.Open)
        {
            await connection.OpenAsync(TestToken);
        }

        var command = connection.CreateCommand();
        command.CommandText = text;

        foreach ((string name, object value) in parameters)
        {
            var parameter = command.CreateParameter();
            parameter.ParameterName = name;
            parameter.Value = value;
            command.Parameters.Add(parameter);
        }

        return command;
    }

    private static string SecretHashOf(string registrationId)
    {
        PendingRegistrationsService.TryParse(registrationId, out _, out byte[] secret).ShouldBeTrue();

        return Base64Url.EncodeToString(SHA256.HashData(secret));
    }

    private static string WrongCode(RegistrationStartOutcome started, int offset = 0)
    {
        int code = int.Parse(started.VerificationCode!, CultureInfo.InvariantCulture);
        int codes = (int)Math.Pow(10, PendingRegistrationsService.CodeLength);

        return ((code + 1 + offset) % codes).ToString(
            $"D{PendingRegistrationsService.CodeLength}",
            CultureInfo.InvariantCulture);
    }

    private static string ForgedId(string registrationId) =>
        $"{registrationId[..registrationId.IndexOf('.', StringComparison.Ordinal)]}.AAAAAAAAAAAAAAAAAAAAAA";

    private static string AnAddress() =>
        $"pending-{Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture)[..12]}@identity.test";

    private sealed record StoredRegistration(
        int FailedAttempts,
        int Resends,
        bool IsDecoy,
        bool HoldsAPassword,
        string CodeHash);
}
