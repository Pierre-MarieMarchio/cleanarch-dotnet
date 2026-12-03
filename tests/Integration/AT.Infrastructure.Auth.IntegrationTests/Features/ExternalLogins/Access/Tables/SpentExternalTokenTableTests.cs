using System.Buffers.Text;
using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using AppTemplate.Infrastructure.Auth.Common.Contexts;
using AppTemplate.Infrastructure.Auth.Features.ExternalLogins.Access.Tables;
using AppTemplate.Infrastructure.Auth.IntegrationTests.Fixtures;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace AppTemplate.Infrastructure.Auth.IntegrationTests.Features.ExternalLogins.Access.Tables;

public sealed class SpentExternalTokenTableTests(GrantTableFixture fixture) : IClassFixture<GrantTableFixture>
{
    private static CancellationToken TestToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task SpendingATokenAlreadySpent_IsRefused()
    {
        string tokenHash = ATokenHash();
        var expiresAt = DateTimeOffset.UtcNow.AddMinutes(5);

        (await SpendAsync(tokenHash, expiresAt)).ShouldBeTrue();
        (await SpendAsync(tokenHash, expiresAt)).ShouldBeFalse(
            "an id_token signs in once: a second presentation is a replay, whichever instance receives it.");
        (await CountAsync(tokenHash)).ShouldBe(1);
    }

    [Fact]
    public async Task PurgeExpiredAsync_RemovesOnlyWhatHasExpired_AndAnswersTheCount()
    {
        var cutoff = DateTimeOffset.UtcNow.AddYears(-10);
        string expired = ATokenHash();
        string expiringAtTheCutoff = ATokenHash();
        string live = ATokenHash();

        await SpendAsync(expired, cutoff.AddMinutes(-1));
        await SpendAsync(expiringAtTheCutoff, cutoff);
        await SpendAsync(live, cutoff.AddMinutes(1));

        int purged;

        await using (var scope = fixture.Services.CreateAsyncScope())
        {
            purged = await scope.ServiceProvider.GetRequiredService<ISpentExternalTokenTable>()
                .PurgeExpiredAsync(cutoff, TestToken);
        }

        purged.ShouldBe(2);
        (await CountAsync(expired)).ShouldBe(0);
        (await CountAsync(expiringAtTheCutoff)).ShouldBe(0);
        (await CountAsync(live)).ShouldBe(1);
    }

    private async Task<bool> SpendAsync(string tokenHash, DateTimeOffset expiresAt)
    {
        await using var scope = fixture.Services.CreateAsyncScope();

        return await scope.ServiceProvider.GetRequiredService<ISpentExternalTokenTable>()
            .TrySpendAsync(tokenHash, expiresAt, TestToken);
    }

    private async Task<int> CountAsync(string tokenHash)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        var connection = scope.ServiceProvider.GetRequiredService<AuthDbContext>().Database.GetDbConnection();

        if (connection.State != ConnectionState.Open)
        {
            await connection.OpenAsync(TestToken);
        }

        await using var command = connection.CreateCommand();
        command.CommandText =
            $"""SELECT count(*) FROM {DatabaseServer.Table(AuthDbContext.IdentitySchema, "SpentExternalTokens")} WHERE "TokenHash" = @tokenHash""";

        var parameter = command.CreateParameter();
        parameter.ParameterName = "tokenHash";
        parameter.Value = tokenHash;
        command.Parameters.Add(parameter);

        return Convert.ToInt32(await command.ExecuteScalarAsync(TestToken), CultureInfo.InvariantCulture);
    }

    private static string ATokenHash() =>
        Base64Url.EncodeToString(SHA256.HashData(RandomNumberGenerator.GetBytes(32)));
}
