using System.Text.Json;
using AppTemplate.Application.Core.Common.Concurrency;
using AppTemplate.Application.Core.Common.Validation;
using AppTemplate.Domain.Core.Common.Exceptions;
using AppTemplate.Presentation.Core.Http.Errors;
using AppTemplate.Presentation.Core.UnitTests.TestDoubles;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit;

namespace AppTemplate.Presentation.Core.UnitTests.Http.Errors;

public sealed class GlobalExceptionHandlerTests
{
    [Fact]
    public async Task TryHandleAsync_ClientCancellation_OverwritesTheFrameworksDefaultFiveHundred_WithFourNinetyNine()
    {
        var handler = new GlobalExceptionHandler(NullLogger<GlobalExceptionHandler>.Instance);
        var httpContext = ProblemContext.Create();
        httpContext.Response.StatusCode = StatusCodes.Status500InternalServerError;

        bool handled = await handler.TryHandleAsync(httpContext, new OperationCanceledException(), TestContext.Current.CancellationToken);

        handled.ShouldBeTrue();
        httpContext.Response.StatusCode.ShouldBe(StatusCodes.Status499ClientClosedRequest);
    }

    [Fact]
    public async Task TryHandleAsync_ClientCancellation_WritesNoBody()
    {
        var handler = new GlobalExceptionHandler(NullLogger<GlobalExceptionHandler>.Instance);
        var httpContext = ProblemContext.Create();
        using var body = new MemoryStream();
        httpContext.Response.Body = body;

        await handler.TryHandleAsync(httpContext, new OperationCanceledException(), TestContext.Current.CancellationToken);

        body.Length.ShouldBe(0);
    }

    [Fact]
    public async Task TryHandleAsync_ClientCancellation_WhenResponseAlreadyStarted_DoesNotThrow()
    {
        var handler = new GlobalExceptionHandler(NullLogger<GlobalExceptionHandler>.Instance);
        var httpContext = ProblemContext.Create();
        httpContext.Features.Set<IHttpResponseFeature>(new StartedResponseFeature());

        bool handled = await handler.TryHandleAsync(httpContext, new OperationCanceledException(), TestContext.Current.CancellationToken);

        handled.ShouldBeTrue();
    }

    [Fact]
    public async Task TryHandleAsync_AUniquenessConflict_Answers409WithItsCode()
    {
        var handler = new GlobalExceptionHandler(NullLogger<GlobalExceptionHandler>.Instance);
        var httpContext = ProblemContext.Create();
        using var body = new MemoryStream();
        httpContext.Response.Body = body;

        bool handled = await handler.TryHandleAsync(
            httpContext,
            new UniquenessConflictException("lost the race"),
            TestContext.Current.CancellationToken);

        handled.ShouldBeTrue();
        httpContext.Response.StatusCode.ShouldBe(StatusCodes.Status409Conflict);

        body.Position = 0;
        using var document = await JsonDocument.ParseAsync(body, cancellationToken: TestContext.Current.CancellationToken);
        document.RootElement.GetProperty("code").GetString().ShouldBe("uniqueness.conflict");
    }

    [Fact]
    public async Task TryHandleAsync_OperationCanceledException_WithTimeoutFeature_Answers504NotFourNinetyNine()
    {
        var handler = new GlobalExceptionHandler(NullLogger<GlobalExceptionHandler>.Instance);
        var httpContext = ProblemContext.Create();
        httpContext.Features.Set<IHttpRequestTimeoutFeature>(new FakeRequestTimeoutFeature());
        using var body = new MemoryStream();
        httpContext.Response.Body = body;

        bool handled = await handler.TryHandleAsync(httpContext, new OperationCanceledException(), TestContext.Current.CancellationToken);

        handled.ShouldBeTrue();
        httpContext.Response.StatusCode.ShouldBe(StatusCodes.Status504GatewayTimeout);

        body.Position = 0;
        using var document = await JsonDocument.ParseAsync(body, cancellationToken: TestContext.Current.CancellationToken);
        document.RootElement.GetProperty("code").GetString().ShouldBe("request.timeout");
    }

    [Fact]
    public async Task TryHandleAsync_OperationCanceledException_WithoutTimeoutFeature_StaysFourNinetyNine()
    {
        var handler = new GlobalExceptionHandler(NullLogger<GlobalExceptionHandler>.Instance);
        var httpContext = ProblemContext.Create();

        await handler.TryHandleAsync(httpContext, new OperationCanceledException(), TestContext.Current.CancellationToken);

        httpContext.Response.StatusCode.ShouldBe(StatusCodes.Status499ClientClosedRequest);
    }

    [Fact]
    public async Task TryHandleAsync_DomainExceptionOutsideDomainGuard_Answers409WithTheCodeDomainGuardGives()
    {
        var handler = new GlobalExceptionHandler(NullLogger<GlobalExceptionHandler>.Instance);
        var httpContext = ProblemContext.Create();
        using var body = new MemoryStream();
        httpContext.Response.Body = body;
        string guardedCode = DomainGuard.Try(() => throw new DomainException("A rule.")).Error!.Code;

        bool handled = await handler.TryHandleAsync(httpContext, new DomainException("A rule."), TestContext.Current.CancellationToken);

        handled.ShouldBeTrue();
        httpContext.Response.StatusCode.ShouldBe(StatusCodes.Status409Conflict);

        body.Position = 0;
        using var document = await JsonDocument.ParseAsync(body, cancellationToken: TestContext.Current.CancellationToken);
        document.RootElement.GetProperty("code").GetString().ShouldBe("domain.invariantViolated");
        document.RootElement.GetProperty("code").GetString().ShouldBe(guardedCode);
        document.RootElement.GetProperty("status").GetInt32().ShouldBe(StatusCodes.Status409Conflict);
    }

    [Theory]
    [InlineData("cancelled")]
    [InlineData("timeout")]
    [InlineData("conflict")]
    [InlineData("unhandled")]
    public async Task TryHandleAsync_ARequestLineCarryingLineBreaks_LogsOneLineThatStillNamesTheRequest(string outcome)
    {
        var logger = new RecordingLogger<GlobalExceptionHandler>();
        var handler = new GlobalExceptionHandler(logger);
        var httpContext = ProblemContext.Create();
        httpContext.Request.Method = "GET\r\nFORGED";
        httpContext.Request.Path = "/todo-lists\r\nFORGED entry";
        httpContext.Response.Body = Stream.Null;

        if (outcome == "timeout")
        {
            httpContext.Features.Set<IHttpRequestTimeoutFeature>(new FakeRequestTimeoutFeature());
        }

        Exception exception = outcome switch
        {
            "conflict" => new UniquenessConflictException("lost the race"),
            "unhandled" => new InvalidOperationException("broken"),
            _ => new OperationCanceledException(),
        };

        await handler.TryHandleAsync(httpContext, exception, TestContext.Current.CancellationToken);

        string message = logger.Entries.ShouldHaveSingleItem().Message;
        message.ShouldNotContain('\r', "A carriage return in a request line would let a caller write a forged entry in a text log.");
        message.ShouldNotContain('\n', "A line feed in a request line would let a caller write a forged entry in a text log.");
        message.ShouldContain("todo-lists", Case.Sensitive, "The entry still names the request it is about.");
    }

    private sealed class FakeRequestTimeoutFeature : IHttpRequestTimeoutFeature
    {
        public CancellationToken RequestTimeoutToken => CancellationToken.None;

        public void DisableTimeout()
        {
        }
    }

    private sealed class StartedResponseFeature : IHttpResponseFeature
    {
        public int StatusCode { get; set; }

        public string? ReasonPhrase { get; set; }

        public IHeaderDictionary Headers { get; set; } = new HeaderDictionary();

        public Stream Body { get; set; } = Stream.Null;

        public bool HasStarted => true;

        public void OnStarting(Func<object, Task> callback, object state)
        {
        }

        public void OnCompleted(Func<object, Task> callback, object state)
        {
        }
    }
}
