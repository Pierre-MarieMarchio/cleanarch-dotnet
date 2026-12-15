using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AppTemplate.EndToEnd.Tests;

internal sealed record Account(string Email, string Password);

internal sealed record SignedIn(string AccessToken, string RefreshToken);

internal static class Accounts
{
    private static readonly Regex _registrationCode = new(
        "class=\"code\">\\s*(?<code>[0-9]+)\\s*<",
        RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1));

    internal static Account New() =>
        new($"end-to-end-{Guid.NewGuid():N}@example.com", Guid.NewGuid().ToString("N"));

    internal static async Task RegisterAndVerifyAsync(HttpClient api, Account account, CancellationToken cancellationToken)
    {
        string registrationId;

        using (var registered = await Wire.SendAsync(
            api, HttpMethod.Post, "api/v1/auth/register", cancellationToken, new { email = account.Email, password = account.Password }))
        {
            registrationId = Wire.Text(
                await Wire.ExpectJsonAsync(registered, HttpStatusCode.Accepted, cancellationToken),
                "registrationId");
        }

        string mail = await Mailbox.ReadHtmlAsync(account.Email, cancellationToken);
        var code = _registrationCode.Match(mail);

        if (!code.Success)
        {
            throw new InvalidOperationException($"The mail to {account.Email} holds no registration code: {mail}");
        }

        using var verified = await Wire.SendAsync(
            api,
            HttpMethod.Post,
            "api/v1/auth/register/verify",
            cancellationToken,
            new { registrationId, code = code.Groups["code"].Value });

        await Wire.ExpectAsync(verified, HttpStatusCode.OK, cancellationToken);
    }

    internal static async Task<SignedIn> SignInAsync(HttpClient api, Account account, CancellationToken cancellationToken)
    {
        using var response = await Wire.SendAsync(
            api, HttpMethod.Post, "api/v1/auth/login", cancellationToken, new { email = account.Email, password = account.Password });

        var login = await Wire.ExpectJsonAsync(response, HttpStatusCode.OK, cancellationToken);

        return Pair(login.GetProperty("tokens"));
    }

    internal static SignedIn Pair(JsonElement tokens) =>
        new(Wire.Text(tokens, "accessToken"), Wire.Text(tokens, "refreshToken"));
}
