using System.Net;
using System.Net.Http.Json;
using AppTemplate.Api.Common.Contracts;
using AppTemplate.Api.Features.Files.Contracts.Requests;
using AppTemplate.Api.Features.Files.Contracts.Responses;
using AppTemplate.Api.IntegrationTests.Infrastructure;
using Shouldly;
using Xunit;

namespace AppTemplate.Api.IntegrationTests.Files;

public sealed class StoredFileCursorPaginationTests(ApiFixture fixture) : IntegrationTestBase(fixture)
{
    private const string _filesRoute = "/api/v1/files";

    [Fact]
    public async Task AFullWalk_UnderTheDefaultSort_CoversEveryFileExactlyOnce()
    {
        var (client, _, _) = await SignInAsync();

        var ids = new List<Guid>();
        for (int index = 1; index <= 7; index++)
        {
            ids.Add(await RegisterFileAsync(client, $"report-{index}.pdf"));
        }

        var seen = await WalkAsync(client, "pageSize=2");

        seen.Count.ShouldBe(ids.Count);
        seen.ShouldBe(ids, ignoreOrder: true);
    }

    private static async Task<Guid> RegisterFileAsync(HttpClient client, string fileName)
    {
        using var response = await client.PostAsJsonAsync(
            new Uri(_filesRoute, UriKind.Relative),
            new RegisterFileRequest("document", fileName, "application/pdf", SizeInBytes: 4_096, new string('a', 64)),
            TestToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Created);

        return (await ApiJson.ReadAsync<StoredFileRegistrationResponse>(response, TestToken)).Id;
    }

    private static async Task<List<Guid>> WalkAsync(HttpClient client, string query)
    {
        var seen = new List<Guid>();
        string? cursor = null;

        do
        {
            string pageQuery = cursor is null
                ? $"paging=cursor&{query}"
                : $"paging=cursor&{query}&cursor={Uri.EscapeDataString(cursor)}";

            using var response = await client.GetAsync(new Uri($"{_filesRoute}?{pageQuery}", UriKind.Relative), TestToken);
            response.StatusCode.ShouldBe(HttpStatusCode.OK);

            var page = await ApiJson.ReadAsync<PagedResponse<StoredFileResponse>>(response, TestToken);
            seen.AddRange(page.Items.Select(item => item.Id));
            cursor = page.NextCursor;
        }
        while (cursor is not null);

        return seen;
    }
}
