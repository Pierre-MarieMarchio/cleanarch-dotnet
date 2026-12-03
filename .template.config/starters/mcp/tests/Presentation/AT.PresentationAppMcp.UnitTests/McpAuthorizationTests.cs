using System.Net;
using System.Net.Http.Json;
//#if (notes)
using AppTemplate.Application.Features.Notes.Services;
//#endif
//#if (externalAuth)
using AppTemplate.Presentation.Core.Common.Security;
using AppTemplate.PresentationAppMcp.Common.Hosting;
//#endif
using AppTemplate.PresentationAppMcp.UnitTests.TestSupport;
using Microsoft.Extensions.DependencyInjection;
//#if (notes)
using Microsoft.Extensions.DependencyInjection.Extensions;
//#endif
using ModelContextProtocol;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Shouldly;
using Xunit;

namespace AppTemplate.PresentationAppMcp.UnitTests;

public sealed class McpAuthorizationTests
{
    //#if (localAuth)
    private const string _caller = TestKeys.ReadWrite;

    private const string _anotherCaller = TestKeys.Another;
    //#endif
    //#if (externalAuth)
    private static readonly string _caller = TestTokens.For("alice");

    private static readonly string _anotherCaller = TestTokens.For("bob");
    //#endif

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ACallWithoutCredentials_IsRefusedBeforeAnyTool()
    {
        await using var host = new McpHost();
        using var http = host.CreateClient();

        using var response = await http.PostAsync("/mcp", ToolsList(), Cancellation);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        //#if (externalAuth)
        response.Headers.WwwAuthenticate.ToString().ShouldContain(
            "resource_metadata=\"http://localhost/.well-known/oauth-protected-resource/mcp\"",
            Case.Sensitive,
            "The challenge names where a client learns which provider issues tokens for this server.");
        //#endif
    }

    [Fact]
    public async Task TheHealthEndpoint_AnswersAnyone()
    {
        await using var host = new McpHost();
        using var http = host.CreateClient();

        using var response = await http.GetAsync("/health", Cancellation);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task ACaller_ListsTheToolsTheServerDeclares()
    {
        await using var host = new McpHost();
        await using var client = await host.ConnectAsync(_caller, Cancellation);

        var tools = await client.ListToolsAsync(cancellationToken: Cancellation);

        tools.Select(tool => tool.Name).ShouldBe(ToolCatalogue.Names, ignoreOrder: true);
    }

    [Fact]
    public async Task EveryTool_SaysWhetherItOnlyReads()
    {
        await using var host = new McpHost();
        await using var client = await host.ConnectAsync(_caller, Cancellation);

        var tools = await client.ListToolsAsync(cancellationToken: Cancellation);

        tools.Where(tool => tool.ProtocolTool.Annotations?.ReadOnlyHint == true).Select(tool => tool.Name)
            .ShouldBe(ToolCatalogue.ReadOnlyNames, ignoreOrder: true);
        tools.Where(tool => tool.ProtocolTool.Annotations?.ReadOnlyHint != true && tool.ProtocolTool.Annotations?.DestructiveHint != false).ShouldBeEmpty(
            "No tool deletes or overwrites, and a client asks its user before a tool that does not say so.");
    }
    //#if (externalAuth)

    [Fact]
    public async Task TheResourceMetadata_NamesThisServerAndTheProviderThatIssuesItsTokens()
    {
        await using var host = new McpHost();
        using var http = host.CreateClient();

        var metadata = await http.GetFromJsonAsync<Dictionary<string, object>>(
            "/.well-known/oauth-protected-resource/mcp",
            Cancellation);

        metadata.ShouldNotBeNull();
        metadata["resource"].ToString().ShouldBe(McpHost.Resource);
        metadata["authorization_servers"].ToString()!.ShouldContain(TestTokens.Issuer);
        metadata["scopes_supported"].ToString().ShouldBe("[\"read\",\"write\"]");
    }

    [Fact]
    public async Task ATokenThatOnlyReads_IsRefusedAnyToolThatWrites()
    {
        await using var host = new McpHost(ProbeTools.Offer);
        await using var reader = await host.ConnectAsync(TestTokens.For("alice", scopes: "read"), Cancellation);
        await using var writer = await host.ConnectAsync(TestTokens.For("alice"), Cancellation);

        var listed = await reader.ListToolsAsync(cancellationToken: Cancellation);
        await Should.ThrowAsync<McpProtocolException>(() => reader.CallToolAsync(ProbeTools.Writes, cancellationToken: Cancellation).AsTask());
        var written = await writer.CallToolAsync(ProbeTools.Writes, cancellationToken: Cancellation);

        listed.Select(tool => tool.Name).ShouldNotContain(ProbeTools.Writes);
        written.IsError.ShouldNotBe(true, "The refusal is the token's scope: a token that writes calls the same tool.");
    }

    [Fact]
    public async Task ATokenWithoutAScope_CallsNoTool()
    {
        await using var host = new McpHost(ProbeTools.Offer);
        await using var client = await host.ConnectAsync(TestTokens.For("alice", scopes: "profile"), Cancellation);

        var listed = await client.ListToolsAsync(cancellationToken: Cancellation);

        listed.ShouldBeEmpty("Any token the provider issues for this audience authenticates; only a scope reaches a tool.");
        await Should.ThrowAsync<McpProtocolException>(() => client.CallToolAsync(ProbeTools.Reads, cancellationToken: Cancellation).AsTask());
    }

    [Fact]
    public async Task AnEntraToken_GrantsEachScopeItsScpClaimNames()
    {
        await using var host = new McpHost(ProbeTools.Offer);
        await using var client = await host.ConnectAsync(TestTokens.For("alice", scopes: "read write", scopeClaim: "scp"), Cancellation);

        var read = await client.CallToolAsync(ProbeTools.Reads, cancellationToken: Cancellation);
        var written = await client.CallToolAsync(ProbeTools.Writes, cancellationToken: Cancellation);

        read.IsError.ShouldNotBe(true);
        written.IsError.ShouldNotBe(true, "Entra ID writes the granted scopes in scp, separated by spaces, as other providers do in scope.");
    }

    [Fact]
    public async Task AnEntraToken_GrantsAScopeConfiguredAsItsApplicationIdUri_ByTheNameItsScpClaimCarries()
    {
        await using var host = new McpHost(services =>
        {
            ProbeTools.Offer(services);
            services.Configure<McpOptions>(options =>
            {
                options.ReadScope = "api://tools/Tools.Read";
                options.WriteScope = "api://tools/Tools.Write";
            });
        });
        await using var entra = await host.ConnectAsync(TestTokens.For("alice", scopes: "Tools.Read", scopeClaim: "scp"), Cancellation);
        await using var other = await host.ConnectAsync(TestTokens.For("alice", scopes: "Tools.Read Tools.Write"), Cancellation);

        var read = await entra.CallToolAsync(ProbeTools.Reads, cancellationToken: Cancellation);
        await Should.ThrowAsync<McpProtocolException>(() => entra.CallToolAsync(ProbeTools.Writes, cancellationToken: Cancellation).AsTask());
        var listedByOther = await other.ListToolsAsync(cancellationToken: Cancellation);

        read.IsError.ShouldNotBe(true, "Entra ID publishes api://<app>/Tools.Read but writes only Tools.Read in scp.");
        listedByOther.ShouldBeEmpty("Only scp drops the application ID URI: a provider that writes scope carries the scope as configured.");
    }

    [Fact]
    public async Task ATokenIssuedForTheApi_IsRefused()
    {
        await using var host = new McpHost();
        using var http = host.CreateClient();
        http.DefaultRequestHeaders.Authorization = new("Bearer", TestTokens.For("alice", audience: TestTokens.ApiAudience));

        using var response = await http.PostAsync("/mcp", ToolsList(), Cancellation);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task OnceTheTokenTypeIsSet_ATokenOfAnotherType_IsRefused()
    {
        await using var host = new McpHost(services =>
        {
            ProbeTools.Offer(services);
            services.Configure<AuthenticationExternalOptions>(options => options.TokenType = "at+jwt");
        });
        using var http = host.CreateClient();
        http.DefaultRequestHeaders.Authorization = new("Bearer", TestTokens.For("alice"));

        using var refused = await http.PostAsync("/mcp", ToolsList(), Cancellation);
        await using var client = await host.ConnectAsync(TestTokens.For("alice", type: "at+jwt"), Cancellation);

        refused.StatusCode.ShouldBe(
            HttpStatusCode.Unauthorized,
            "an id_token issued to a client whose id is the server's resource passes every other check.");
        (await client.CallToolAsync(ProbeTools.Reads, cancellationToken: Cancellation)).IsError.ShouldNotBe(true);
    }
    //#endif
    //#if (localAuth)

    [Fact]
    public async Task ARevokedOrUnknownKey_IsRefused()
    {
        await using var host = new McpHost();
        using var http = host.CreateClient();
        http.DefaultRequestHeaders.Authorization = new("Bearer", TestKeys.Revoked);

        using var response = await http.PostAsync("/mcp", ToolsList(), Cancellation);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        response.Headers.WwwAuthenticate.ToString().ShouldBe("Bearer");
    }

    [Fact]
    public async Task AKeyThatOnlyReads_SeesNoToolThatWrites()
    {
        await using var host = new McpHost();
        await using var client = await host.ConnectAsync(TestKeys.ReadOnly, Cancellation);

        var tools = await client.ListToolsAsync(cancellationToken: Cancellation);

        tools.Select(tool => tool.Name).ShouldBe(ToolCatalogue.ReadOnlyNames, ignoreOrder: true);
    }

    [Fact]
    public async Task AKeyThatOnlyReads_IsRefusedAnyToolThatWrites()
    {
        await using var host = new McpHost(ProbeTools.Offer);
        await using var reader = await host.ConnectAsync(TestKeys.ReadOnly, Cancellation);
        await using var writer = await host.ConnectAsync(TestKeys.ReadWrite, Cancellation);

        await Should.ThrowAsync<McpProtocolException>(() => reader.CallToolAsync(ProbeTools.Writes, cancellationToken: Cancellation).AsTask());
        var written = await writer.CallToolAsync(ProbeTools.Writes, cancellationToken: Cancellation);

        written.IsError.ShouldNotBe(true, "The refusal is the key's scope: a key that writes calls the same tool.");
    }
    //#if (notes)

    [Fact]
    public async Task AKeyThatOnlyReads_IsRefusedCreatingANote()
    {
        await using var host = new McpHost(services => services.Replace(ServiceDescriptor.Scoped<INoteService, InMemoryNotes>()));
        await using var client = await host.ConnectAsync(TestKeys.ReadOnly, Cancellation);

        await Should.ThrowAsync<McpProtocolException>(() => client.CallToolAsync(
            "create_note",
            new Dictionary<string, object?> { ["title"] = "Groceries", ["body"] = "Milk" },
            cancellationToken: Cancellation).AsTask());
    }
    //#endif
    //#endif

    [Fact]
    public async Task EachCaller_IsKnownToTheToolsByItsOwnIdentityAlone()
    {
        await using var host = new McpHost(ProbeTools.Offer);
        await using var owner = await host.ConnectAsync(_caller, Cancellation);
        await using var again = await host.ConnectAsync(_caller, Cancellation);
        await using var stranger = await host.ConnectAsync(_anotherCaller, Cancellation);

        string ownerSeen = await WhoAmIAsync(owner);
        string ownerSeenAgain = await WhoAmIAsync(again);
        string strangerSeen = await WhoAmIAsync(stranger);

        ownerSeen.ShouldNotBeNullOrEmpty();
        ownerSeenAgain.ShouldBe(ownerSeen);
        strangerSeen.ShouldNotBeNullOrEmpty();
        strangerSeen.ShouldNotBe(ownerSeen, "A tool scopes what it reads to the caller it sees, so two credentials must never share one.");
    }
    //#if (notes)

    [Fact]
    public async Task ARecordOfAnotherCaller_AnswersAsAnAbsentOne()
    {
        await using var host = new McpHost(services => services.Replace(ServiceDescriptor.Scoped<INoteService, InMemoryNotes>()));
        await using var owner = await host.ConnectAsync(_caller, Cancellation);
        await using var stranger = await host.ConnectAsync(_anotherCaller, Cancellation);

        var created = await owner.CallToolAsync(
            "create_note",
            new Dictionary<string, object?> { ["title"] = "Groceries", ["body"] = "Milk" },
            cancellationToken: Cancellation);
        string noteId = created.StructuredContent!.Value.GetProperty("id").GetString()!;

        var byOwner = await owner.CallToolAsync("get_note", new Dictionary<string, object?> { ["noteId"] = noteId }, cancellationToken: Cancellation);
        var byStranger = await stranger.CallToolAsync("get_note", new Dictionary<string, object?> { ["noteId"] = noteId }, cancellationToken: Cancellation);
        var absent = await stranger.CallToolAsync("get_note", new Dictionary<string, object?> { ["noteId"] = Guid.CreateVersion7() }, cancellationToken: Cancellation);

        byOwner.IsError.ShouldNotBe(true);
        byStranger.IsError.ShouldBe(true);
        byStranger.StructuredContent!.Value.GetProperty("code").GetString().ShouldBe(
            absent.StructuredContent!.Value.GetProperty("code").GetString(),
            "Another caller's note answers exactly as a note that does not exist, so a tool reveals nothing the caller does not own.");
    }
    //#endif

    private static async Task<string> WhoAmIAsync(McpClient client)
    {
        var answer = await client.CallToolAsync(ProbeTools.Reads, cancellationToken: Cancellation);

        return answer.Content.OfType<TextContentBlock>().Single().Text;
    }

    private static JsonContent ToolsList() =>
        JsonContent.Create(new { jsonrpc = "2.0", id = 1, method = "tools/list" });
}
