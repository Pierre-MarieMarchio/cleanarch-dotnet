using System.Net;
using System.Net.Http.Json;
using AppTemplate.Api.IntegrationTests.Infrastructure;
using Microsoft.Extensions.Configuration;
using Shouldly;
using Xunit;

namespace AppTemplate.Api.IntegrationTests.Caching;

public sealed class CacheHeaderTests(ApiFixture fixture) : IntegrationTestBase(fixture)
{
    private static readonly Uri _list = new(ProbesController.Route, UriKind.Relative);

    private static readonly Uri _item = new($"{ProbesController.Route}/{ProbesController.KnownId}", UriKind.Relative);

    [Fact]
    public async Task AGetOfAList_CarriesTheCacheHeader()
    {
        using var response = await CreateProbeClient().GetAsync(_list, TestToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        AssertRevalidateOnly(response);
    }

    [Fact]
    public async Task AGetOfAnItem_CarriesTheCacheHeader()
    {
        using var response = await CreateProbeClient().GetAsync(_item, TestToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        AssertRevalidateOnly(response);
    }

    [Fact]
    public async Task A304Revalidation_CarriesTheCacheHeaderToo()
    {
        var client = CreateProbeClient();
        string tag = await ReadETagAsync(client);

        using var request = new HttpRequestMessage(HttpMethod.Get, _item);
        request.Headers.TryAddWithoutValidation("If-None-Match", tag);

        using var response = await client.SendAsync(request, TestToken);

        response.StatusCode.ShouldBe(HttpStatusCode.NotModified);
        AssertRevalidateOnly(response);
    }

    [Fact]
    public async Task ACreate_DoesNotCarryTheCacheHeader()
    {
        using var response = await CreateProbeClient().PostAsJsonAsync(_list, new ProbeBody("Created"), TestToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        response.Headers.Contains("Cache-Control").ShouldBeFalse(
            "a write is not a cacheable representation; nothing here states otherwise for it.");
    }

    [Fact]
    public async Task AnUpdate_DoesNotCarryTheCacheHeader()
    {
        using var response = await CreateProbeClient().PutAsJsonAsync(_item, new ProbeBody("Updated"), TestToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Headers.Contains("Cache-Control").ShouldBeFalse();
    }

    [Fact]
    public async Task ADelete_DoesNotCarryTheCacheHeader()
    {
        using var response = await CreateProbeClient().DeleteAsync(_item, TestToken);

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        response.Headers.Contains("Cache-Control").ShouldBeFalse();
    }

    [Fact]
    public async Task TheVaryHeader_KeepsAuthorizationBesideTheOriginCorsWrites()
    {
        const string allowed = "https://first.integration.test";
        using var host = Fixture.ProbeHost.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration(
            (_, configuration) => configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Cors:AllowedOrigins:0"] = allowed,
                ["Cors:AllowedOrigins:1"] = "https://second.integration.test",
            })));
        using var client = host.CreateClient();

        using var request = new HttpRequestMessage(HttpMethod.Get, _list);
        request.Headers.TryAddWithoutValidation("Origin", allowed);

        using var response = await client.SendAsync(request, TestToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Headers.Vary.ShouldBe(["Origin", "Authorization"], ignoreOrder: true);
    }

    private static async Task<string> ReadETagAsync(HttpClient client)
    {
        using var response = await client.GetAsync(_item, TestToken);

        return response.Headers.ETag?.ToString()
            ?? throw new InvalidOperationException("The probe published no ETag.");
    }

    private static void AssertRevalidateOnly(HttpResponseMessage response)
    {
        var cacheControl = response.Headers.CacheControl;

        cacheControl.ShouldNotBeNull(
            "a read must state whether it may be stored: " +
            string.Join(", ", response.Headers.Select(header => header.Key)));
        cacheControl.Private.ShouldBeTrue("a shared cache must never be allowed to hold this response.");
        cacheControl.NoCache.ShouldBeTrue(
            "storage is allowed, but only reuse after revalidating — otherwise the ETag this API "
            + "publishes is a validator with nothing that ever calls it.");
        cacheControl.NoStore.ShouldBeFalse("no-store would forbid the very storage revalidation depends on.");
        cacheControl.Public.ShouldBeFalse();
    }
}
