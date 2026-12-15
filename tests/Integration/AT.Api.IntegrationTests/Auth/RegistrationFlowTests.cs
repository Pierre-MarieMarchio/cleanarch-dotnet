using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using AppTemplate.Api.Features.Auth.Contracts.Requests;
using AppTemplate.Api.Features.Auth.Contracts.Responses;
using AppTemplate.Api.IntegrationTests.Infrastructure;
using AppTemplate.Application.Core.Common.Events;
using AppTemplate.Infrastructure.Auth.Common.Contexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace AppTemplate.Api.IntegrationTests.Auth;

public sealed partial class RegistrationFlowTests(ApiFixture fixture) : IntegrationTestBase(fixture)
{
    private const string _otherPassword = "Other!Chosen1";

    [Fact]
    public async Task TheWholeFlow_RegisterThenVerify_SignsTheAccountIn()
    {
        var client = CreateClient();
        string email = $"newcomer-{Guid.CreateVersion7():N}@integration.test";

        using var registered = await client.PostAsJsonAsync(
            $"{AuthRoute}/register",
            new RegisterRequest(email, ValidPassword),
            TestToken);

        registered.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        var pending = await ApiJson.ReadAsync<RegisterResponse>(registered, TestToken);
        pending.Status.ShouldBe("pending");
        RegistrationIdShape().IsMatch(pending.RegistrationId).ShouldBeTrue(pending.RegistrationId);

        var sent = await RequireLastEmailToAsync(email);
        Emails.Snapshot().Count.ShouldBe(1);
        sent.Subject.ShouldBe("Your registration code");
        sent.HtmlBody.ShouldNotContain("href", Case.Insensitive);
        (await CountAccountsAsync(email)).ShouldBe(0, "no account exists before the address is proven");

        using var tooEarly = await client.PostAsJsonAsync(
            $"{AuthRoute}/login",
            new LoginRequest(email, ValidPassword),
            TestToken);
        tooEarly.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        using var verified = await VerifyAsync(client, pending.RegistrationId, ReadRegistrationCode(sent));
        verified.StatusCode.ShouldBe(HttpStatusCode.OK);

        var authenticated = (await ApiJson.ReadAsync<LoginResponse>(verified, TestToken))
            .ShouldBeOfType<LoginResponse.Authenticated>();
        authenticated.Tokens.AccessToken.ShouldNotBeNullOrWhiteSpace();
        authenticated.Tokens.RefreshToken.ShouldNotBeNullOrWhiteSpace();

        using var profileRequest = new HttpRequestMessage(HttpMethod.Get, $"{AuthRoute}/me");
        profileRequest.Headers.Authorization =
            new AuthenticationHeaderValue("Bearer", authenticated.Tokens.AccessToken);

        using var profileResponse = await client.SendAsync(profileRequest, TestToken);
        profileResponse.StatusCode.ShouldBe(HttpStatusCode.OK);

        var profile = await ApiJson.ReadAsync<CurrentUserResponse>(profileResponse, TestToken);
        profile.Email.ShouldBe(email);
        profile.EmailConfirmed.ShouldBeTrue();

        using var loggedIn = await client.PostAsJsonAsync(
            $"{AuthRoute}/login",
            new LoginRequest(email, ValidPassword),
            TestToken);
        loggedIn.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task TheAccount_TakesTheLanguageOfTheRegistration()
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("fr");

        var registration = await StartRegistrationAsync(client, "francophone");
        var sent = await RequireLastEmailToAsync(registration.User.Email);
        sent.Subject.ShouldBe("Votre code d'inscription");

        using var verified = await VerifyAsync(client, registration.RegistrationId, ReadRegistrationCode(sent));
        verified.StatusCode.ShouldBe(HttpStatusCode.OK);

        (await AccountTestSupport.FindAsync(Fixture, registration.User.Email, TestToken))!.Language.ShouldBe("fr");
    }

    [Fact]
    public async Task AWrongCode_IsRefused_AndCreatesNothing()
    {
        var client = CreateClient();
        var registration = await StartRegistrationAsync(client, "wrong-code");
        string code = ReadRegistrationCode(await RequireLastEmailToAsync(registration.User.Email));

        using var refused = await VerifyAsync(client, registration.RegistrationId, AnotherCode(code));

        refused.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await ApiJson.ReadProblemAsync(refused, TestToken)).Code.ShouldBe("auth.registration.invalid");
        (await CountAccountsAsync(registration.User.Email)).ShouldBe(0);
    }

    [Fact]
    public async Task AnUnknownRegistration_AndAWrongCode_AreIndistinguishable()
    {
        var client = CreateClient();
        var registration = await StartRegistrationAsync(client, "known");
        string code = ReadRegistrationCode(await RequireLastEmailToAsync(registration.User.Email));

        using var wrongCode = await VerifyAsync(client, registration.RegistrationId, AnotherCode(code));
        using var unknownRegistration = await VerifyAsync(
            client,
            $"{Guid.CreateVersion7():N}.AAAAAAAAAAAAAAAAAAAAAA",
            code);
        using var malformedRegistration = await VerifyAsync(client, "not-a-registration", code);

        var first = await ApiJson.ReadProblemAsync(wrongCode, TestToken);
        var second = await ApiJson.ReadProblemAsync(unknownRegistration, TestToken);
        var third = await ApiJson.ReadProblemAsync(malformedRegistration, TestToken);

        first.Code.ShouldBe("auth.registration.invalid");
        second.BodyWithoutTraceId.ShouldBe(first.BodyWithoutTraceId);
        third.BodyWithoutTraceId.ShouldBe(first.BodyWithoutTraceId);
    }

    [Fact]
    public async Task AResentCode_Verifies_AndTheCodeItReplacedNoLongerDoes()
    {
        var client = CreateClient();
        var registration = await StartRegistrationAsync(client, "resend");
        string first = ReadRegistrationCode(await RequireLastEmailToAsync(registration.User.Email));
        Emails.Clear();

        using var resent = await client.PostAsJsonAsync(
            $"{AuthRoute}/register/resend",
            new ResendRegistrationCodeRequest(registration.RegistrationId),
            TestToken);
        resent.StatusCode.ShouldBe(HttpStatusCode.Accepted);

        string second = ReadRegistrationCode(await RequireLastEmailToAsync(registration.User.Email));

        if (first != second)
        {
            using var stale = await VerifyAsync(client, registration.RegistrationId, first);
            stale.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        }

        using var verified = await VerifyAsync(client, registration.RegistrationId, second);
        verified.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task ACode_IsRedeemedOnce()
    {
        var client = CreateClient();
        var registration = await StartRegistrationAsync(client, "once");
        string code = ReadRegistrationCode(await RequireLastEmailToAsync(registration.User.Email));

        using var verified = await VerifyAsync(client, registration.RegistrationId, code);
        verified.StatusCode.ShouldBe(HttpStatusCode.OK);

        using var replayed = await VerifyAsync(client, registration.RegistrationId, code);
        replayed.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await ApiJson.ReadProblemAsync(replayed, TestToken)).Code.ShouldBe("auth.registration.invalid");
    }

    [Fact]
    public async Task AnAddressRegisteredFirstBySomeoneElse_StillBelongsToItsOwner_WithTheOwnersPassword()
    {
        string address = $"shared-{Guid.CreateVersion7():N}@integration.test";
        var someoneElse = CreateClient();
        var owner = CreateClient();

        var other = await StartRegistrationAsync(someoneElse, email: address, password: _otherPassword);
        var own = await StartRegistrationAsync(owner, email: address);

        var codes = await CodesMailedToAsync(address);
        codes.Count.ShouldBe(2, "each registration mails its own code to the address");
        string ownCode = codes[^1];

        using var crossed = await VerifyAsync(someoneElse, other.RegistrationId, ownCode);
        crossed.StatusCode.ShouldBe(
            HttpStatusCode.BadRequest,
            "a code proves the address for the registration it was mailed for, and no other");

        using var verified = await VerifyAsync(owner, own.RegistrationId, ownCode);
        verified.StatusCode.ShouldBe(HttpStatusCode.OK);

        using var withTheOtherPassword = await someoneElse.PostAsJsonAsync(
            $"{AuthRoute}/login",
            new LoginRequest(address, _otherPassword),
            TestToken);
        withTheOtherPassword.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        using var withTheOwnersPassword = await owner.PostAsJsonAsync(
            $"{AuthRoute}/login",
            new LoginRequest(address, ValidPassword),
            TestToken);
        withTheOwnersPassword.StatusCode.ShouldBe(HttpStatusCode.OK);

        using var otherLater = await VerifyAsync(someoneElse, other.RegistrationId, codes[0]);
        otherLater.StatusCode.ShouldBe(
            HttpStatusCode.BadRequest,
            "proving the address ends every other registration of it");
        (await CountAccountsAsync(address)).ShouldBe(1);
    }

    [Fact]
    public async Task AnUnconfirmedAccountLeftFromBefore_IsReplacedByTheVerifiedRegistration()
    {
        string email = $"legacy-{Guid.CreateVersion7():N}@integration.test";
        var legacy = await AccountTestSupport.SeedUnconfirmedAccountAsync(Fixture, email, _otherPassword, TestToken);

        var client = CreateClient();
        var registration = await StartRegistrationAsync(client, email: email);
        string code = ReadRegistrationCode(await RequireLastEmailToAsync(email));

        using var verified = await VerifyAsync(client, registration.RegistrationId, code);
        verified.StatusCode.ShouldBe(HttpStatusCode.OK);

        var account = await AccountTestSupport.FindAsync(Fixture, email, TestToken);
        account.ShouldNotBeNull();
        account.Id.ShouldNotBe(legacy);
        account.EmailConfirmed.ShouldBeTrue();
        Fixture.DomainEvents.Of<UserAccountDeleted>().ShouldContain(deleted => deleted.UserId.Value == legacy);

        using var withTheFormerPassword = await client.PostAsJsonAsync(
            $"{AuthRoute}/login",
            new LoginRequest(email, _otherPassword),
            TestToken);
        withTheFormerPassword.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task AnAddressTakenOnceTheCodeWasMailed_IsAConflict_AndItsOwnerIsTold()
    {
        var client = CreateClient();
        var registration = await StartRegistrationAsync(client, "overtaken");
        string code = ReadRegistrationCode(await RequireLastEmailToAsync(registration.User.Email));
        await AccountTestSupport.SeedUnconfirmedAccountAsync(Fixture, registration.User.Email, ValidPassword, TestToken);
        await ConfirmAsync(registration.User.Email);
        Emails.Clear();

        using var conflicted = await VerifyAsync(client, registration.RegistrationId, code);

        conflicted.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await ApiJson.ReadProblemAsync(conflicted, TestToken)).Code.ShouldBe("auth.registration.alreadyRegistered");
        (await RequireLastEmailToAsync(registration.User.Email)).Subject.ShouldBe("You already have an account");
        (await CountAccountsAsync(registration.User.Email)).ShouldBe(1);
    }

    [Fact]
    public async Task SimultaneousVerifications_OfOneAddress_CreateOneAccount()
    {
        string email = $"racing-{Guid.CreateVersion7():N}@integration.test";
        var first = await StartRegistrationAsync(CreateClient(), email: email);
        var second = await StartRegistrationAsync(CreateClient(), email: email);
        var codes = await CodesMailedToAsync(email);

        var answers = await Task.WhenAll(
            VerifyAsync(CreateClient(), first.RegistrationId, codes[0]),
            VerifyAsync(CreateClient(), second.RegistrationId, codes[1]));

        try
        {
            answers.Count(answer => answer.StatusCode == HttpStatusCode.OK).ShouldBe(1);
            answers.ShouldAllBe(answer => answer.StatusCode == HttpStatusCode.OK
                || answer.StatusCode == HttpStatusCode.BadRequest
                || answer.StatusCode == HttpStatusCode.Conflict);
            (await CountAccountsAsync(email)).ShouldBe(1);
        }
        finally
        {
            foreach (var answer in answers)
            {
                answer.Dispose();
            }
        }
    }

    [Fact]
    public async Task EveryStateOfTheAddress_GetsAnAnswerOfTheSameShapeAndLength_AndItsOwnMail()
    {
        string email = $"probed-{Guid.CreateVersion7():N}@integration.test";

        var free = await RegisterAsync(CreateClient(), email);
        var freeMail = await RequireLastEmailToAsync(email);
        Emails.Clear();

        using (var verified = await VerifyAsync(CreateClient(), free.RegistrationId, ReadRegistrationCode(freeMail)))
        {
            verified.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        await Fixture.SettleMailAsync();
        Emails.Clear();

        var taken = await RegisterAsync(CreateClient(), email);
        var takenMail = await RequireLastEmailToAsync(email);

        takenMail.Subject.ShouldBe("You already have an account");
        takenMail.HtmlBody.ShouldNotContain("href", Case.Insensitive);
        taken.ShouldBeShapedAs(free);

        var answers = new List<RegistrationAnswer>();

        for (int attempt = 0; attempt < 6; attempt++)
        {
            answers.Add(await RegisterAsync(CreateClient(), email));
        }

        answers.ShouldAllBe(answer => answer.HasTheShapeOf(free), "past the address budget the answer keeps its shape");
        answers.Select(answer => answer.RegistrationId).Distinct().Count().ShouldBe(answers.Count);
        (await CountAccountsAsync(email)).ShouldBe(1);
    }

    [Theory]
    [InlineData("confirm-email", """{"email":"someone@integration.test","token":"a-token"}""")]
    [InlineData("resend-confirmation-email", """{"email":"someone@integration.test"}""")]
    public async Task TheRetiredConfirmationRoutes_AnswerGone_AndDoNothing(string route, string body)
    {
        var client = CreateClient();

        using var content = new StringContent(body, System.Text.Encoding.UTF8, "application/json");
        using var response = await client.PostAsync(new Uri($"{AuthRoute}/{route}", UriKind.Relative), content, TestToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Gone);
        (await ApiJson.ReadProblemAsync(response, TestToken)).Code.ShouldBe("auth.emailConfirmation.retired");
        response.Headers.Contains("Deprecation").ShouldBeFalse();
        response.Headers.Contains("Sunset").ShouldBeFalse();
        await Fixture.SettleMailAsync();
        Emails.Snapshot().ShouldBeEmpty();
    }

    private static async Task<HttpResponseMessage> VerifyAsync(HttpClient client, string registrationId, string code) =>
        await client.PostAsJsonAsync(
            $"{AuthRoute}/register/verify",
            new VerifyRegistrationRequest(registrationId, code),
            TestToken);

    private static string AnotherCode(string code) =>
        string.Concat(code.Select(digit => (char)('0' + ((digit - '0' + 1) % 10))));

    private async Task<List<string>> CodesMailedToAsync(string email)
    {
        await Fixture.SettleMailAsync();

        return [.. Emails.Snapshot().Where(sent => sent.Recipient == email).Select(ReadRegistrationCode)];
    }

    private async Task<int> CountAccountsAsync(string email)
    {
        await using var scope = Fixture.Factory.Services.CreateAsyncScope();

        return await scope.ServiceProvider.GetRequiredService<AuthDbContext>().Users
            .AsNoTracking()
            .CountAsync(user => user.Email == email, TestToken);
    }

    private async Task ConfirmAsync(string email)
    {
        await using var scope = Fixture.Factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AuthDbContext>();

        await context.Users
            .Where(user => user.Email == email)
            .ExecuteUpdateAsync(setters => setters.SetProperty(user => user.EmailConfirmed, true), TestToken);
    }

    private static async Task<RegistrationAnswer> RegisterAsync(HttpClient client, string email)
    {
        using var response = await client.PostAsJsonAsync(
            $"{AuthRoute}/register",
            new RegisterRequest(email, ValidPassword),
            TestToken);

        string body = await response.Content.ReadAsStringAsync(TestToken);
        using var json = JsonDocument.Parse(body);

        return new RegistrationAnswer(
            response.StatusCode,
            response.Content.Headers.ContentType?.ToString(),
            response.Headers.Location,
            [.. json.RootElement.EnumerateObject().Select(property => property.Name)],
            json.RootElement.GetProperty("status").GetString(),
            json.RootElement.GetProperty("registrationId").GetString() ?? string.Empty,
            body.Length);
    }

    [GeneratedRegex("^[0-9a-f]{32}\\.[A-Za-z0-9_-]{22}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex RegistrationIdShape();

    private sealed record RegistrationAnswer(
        HttpStatusCode Status,
        string? ContentType,
        Uri? Location,
        string[] Properties,
        string? State,
        string RegistrationId,
        int Length)
    {
        public bool HasTheShapeOf(RegistrationAnswer other) =>
            Status == other.Status
            && ContentType == other.ContentType
            && Location == other.Location
            && Properties.SequenceEqual(other.Properties)
            && State == other.State
            && RegistrationIdShape().IsMatch(RegistrationId)
            && Length == other.Length;

        public void ShouldBeShapedAs(RegistrationAnswer other)
        {
            Status.ShouldBe(HttpStatusCode.Accepted);
            State.ShouldBe("pending");
            HasTheShapeOf(other).ShouldBeTrue($"{this} differs from {other}");
            RegistrationId.ShouldNotBe(other.RegistrationId);
        }
    }
}
