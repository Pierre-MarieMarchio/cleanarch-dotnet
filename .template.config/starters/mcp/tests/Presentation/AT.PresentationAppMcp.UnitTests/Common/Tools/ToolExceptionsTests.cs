using AppTemplate.PresentationAppMcp.UnitTests.TestSupport;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using Shouldly;
using Xunit;

namespace AppTemplate.PresentationAppMcp.UnitTests.Common.Tools;

public sealed class ToolExceptionsTests
{
    //#if (localAuth)
    private const string _caller = TestKeys.ReadWrite;
    //#endif
    //#if (externalAuth)
    private static readonly string _caller = TestTokens.For("alice");
    //#endif

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AnUnexpectedException_AnswersTheServerProblem_WithoutWhatTheExceptionSaid()
    {
        await using var host = new McpHost(FailingTools.Offer);
        await using var client = await host.ConnectAsync(_caller, Cancellation);

        var answer = await client.CallToolAsync(FailingTools.Fails, cancellationToken: Cancellation);

        answer.IsError.ShouldBe(true);
        var problem = answer.StructuredContent.ShouldNotBeNull();
        problem.GetProperty("code").GetString().ShouldBe("server.unexpected");
        problem.GetProperty("traceId").GetString().ShouldNotBeNullOrEmpty();
        Text(answer).ShouldNotContain(FailingTools.Secret, Case.Insensitive, "An exception's message can name what a caller must never learn.");
    }

    [Fact]
    public async Task AConflict_AnswersTheCodeTheApiAnswersFor()
    {
        await using var host = new McpHost(FailingTools.Offer);
        await using var client = await host.ConnectAsync(_caller, Cancellation);

        var answer = await client.CallToolAsync(FailingTools.Conflicts, cancellationToken: Cancellation);

        answer.IsError.ShouldBe(true);
        answer.StructuredContent.ShouldNotBeNull().GetProperty("code").GetString().ShouldBe("concurrency.conflict");
        Text(answer).ShouldNotContain(FailingTools.Secret, Case.Insensitive);
    }

    [Fact]
    public async Task AProtocolError_StaysAProtocolError()
    {
        await using var host = new McpHost(FailingTools.Offer);
        await using var client = await host.ConnectAsync(_caller, Cancellation);

        var refusal = await Should.ThrowAsync<McpProtocolException>(() => client.CallToolAsync("no_such_tool", cancellationToken: Cancellation).AsTask());

        refusal.Message.ShouldContain("Unknown tool", Case.Sensitive, "A request the protocol refuses is not a failure of the server, and the client learns why.");
    }

    private static string Text(CallToolResult answer) =>
        string.Concat(answer.Content.OfType<TextContentBlock>().Select(block => block.Text));
}
