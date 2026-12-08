using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using AppTemplate.Presentation.Core.Http.Security;
using AppTemplate.PresentationAppMcp.UnitTests.TestSupport;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Shouldly;
using Xunit;

namespace AppTemplate.PresentationAppMcp.UnitTests;

public sealed class HttpGuardsTests
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ARequestNoEndpointDeclaresAuthorizationFor_IsChallenged()
    {
        await using var host = new McpHost();
        using var http = host.CreateClient();

        using var response = await http.GetAsync("/an-endpoint-a-team-adds", Cancellation);

        response.StatusCode.ShouldBe(
            HttpStatusCode.Unauthorized,
            "The fallback policy covers whatever declares no authorization, so an endpoint added later is closed until it opens itself.");
    }

    [Fact]
    public async Task TheReadinessProbe_AnswersACallerWithoutCredentials()
    {
        await using var host = new McpHost(WithoutHealthChecks);
        using var http = host.CreateClient();

        using var response = await http.GetAsync("/health/ready", Cancellation);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task AChallenge_IsAProblemDocumentOfTheProject()
    {
        await using var host = new McpHost();
        using var http = host.CreateClient();

        using var response = await http.PostAsync("/mcp", ToolsList(), Cancellation);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        var problem = await ProblemAsync(response);
        problem.GetProperty("code").GetString().ShouldBe("auth.required");
        problem.GetProperty("type").GetString()!.ShouldEndWith("/problems/auth.required", Case.Sensitive, "The framework's own RFC link gives way to the project's problem type, MVC or not.");
        problem.GetProperty("traceId").GetString().ShouldNotBeNullOrEmpty();
    }

    [Fact]
    public async Task AnExceptionOutsideATool_AnswersTheServerProblem()
    {
        await using var host = new McpHost(services => services.Replace(ServiceDescriptor.Scoped<IAuthenticationService, BrokenAuthentication>()));
        using var http = host.CreateClient();

        using var response = await http.PostAsync("/mcp", ToolsList(), Cancellation);

        response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
        var problem = await ProblemAsync(response);
        problem.GetProperty("code").GetString().ShouldBe("server.unexpected");
        (await response.Content.ReadAsStringAsync(Cancellation)).ShouldNotContain(BrokenAuthentication.Secret);
    }

    [Fact]
    public async Task OverTheGlobalLimit_ACallerIsRefusedWithAProblemDocument_ButTheProbesStillAnswer()
    {
        await using var host = new McpHost(WithoutHealthChecks);
        await using var limited = host.WithWebHostBuilder(builder => builder
            .UseSetting($"{RateLimitingOptions.SectionName}:{nameof(RateLimitingOptions.GlobalPermitLimit)}", "2")
            .UseSetting($"{RateLimitingOptions.SectionName}:{nameof(RateLimitingOptions.Window)}", "01:00:00"));
        using var http = limited.CreateClient();

        using var first = await http.PostAsync("/mcp", ToolsList(), Cancellation);
        using var second = await http.PostAsync("/mcp", ToolsList(), Cancellation);
        using var refused = await http.PostAsync("/mcp", ToolsList(), Cancellation);
        using var readiness = await http.GetAsync("/health/ready", Cancellation);
        using var liveness = await http.GetAsync("/health", Cancellation);

        first.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        second.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        refused.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests, "Every request costs a credential lookup, so the limit comes before authentication.");
        refused.Headers.RetryAfter.ShouldNotBeNull();
        (await ProblemAsync(refused)).GetProperty("code").GetString().ShouldBe("rateLimit.exceeded");
        readiness.StatusCode.ShouldBe(HttpStatusCode.OK, "Behind a NAT the probes share the users' address, so their traffic must never take an instance out of rotation.");
        liveness.StatusCode.ShouldBe(HttpStatusCode.OK, "The orchestrator's liveness probe must never be told to back off.");
    }

    [Fact]
    public async Task TheReadinessProbe_HasALimitOfItsOwn_ThatLeavesTheCallersBudgetAlone()
    {
        await using var host = new McpHost(WithoutHealthChecks);
        await using var limited = host.WithWebHostBuilder(builder => builder
            .UseSetting($"{RateLimitingOptions.SectionName}:{nameof(RateLimitingOptions.ReadinessPermitLimit)}", "2")
            .UseSetting($"{RateLimitingOptions.SectionName}:{nameof(RateLimitingOptions.Window)}", "01:00:00"));
        using var http = limited.CreateClient();

        using var first = await http.GetAsync("/health/ready", Cancellation);
        using var second = await http.GetAsync("/health/ready", Cancellation);
        using var refused = await http.GetAsync("/health/ready", Cancellation);
        using var call = await http.PostAsync("/mcp", ToolsList(), Cancellation);

        first.StatusCode.ShouldBe(HttpStatusCode.OK);
        second.StatusCode.ShouldBe(HttpStatusCode.OK);
        refused.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests, "Readiness reaches the database, so its own limit bounds what an open probe costs.");
        call.StatusCode.ShouldBe(HttpStatusCode.Unauthorized, "The probe's bucket is not the caller's.");
    }

    [Fact]
    public async Task EveryResponse_CarriesTheSecurityHeaders()
    {
        await using var host = new McpHost();
        using var http = host.CreateClient();

        using var response = await http.GetAsync("/health", Cancellation);

        response.Headers.GetValues("X-Content-Type-Options").ShouldBe(["nosniff"]);
        response.Headers.GetValues("X-Frame-Options").ShouldBe(["DENY"]);
        response.Headers.GetValues("Content-Security-Policy").Single().ShouldBe(SecurityHeadersOptions.DefaultContentSecurityPolicy);
    }

    private static void WithoutHealthChecks(IServiceCollection services) =>
        services.Configure<HealthCheckServiceOptions>(options => options.Registrations.Clear());

    private static async Task<JsonElement> ProblemAsync(HttpResponseMessage response)
    {
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");

        return await response.Content.ReadFromJsonAsync<JsonElement>(Cancellation);
    }

    private static JsonContent ToolsList() =>
        JsonContent.Create(new { jsonrpc = "2.0", id = 1, method = "tools/list" });

    private sealed class BrokenAuthentication : IAuthenticationService
    {
        internal const string Secret = "the key store is unreachable";

        public Task<AuthenticateResult> AuthenticateAsync(HttpContext context, string? scheme) =>
            throw new InvalidOperationException(Secret);

        public Task ChallengeAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) =>
            throw new InvalidOperationException(Secret);

        public Task ForbidAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) =>
            throw new InvalidOperationException(Secret);

        public Task SignInAsync(HttpContext context, string? scheme, ClaimsPrincipal principal, AuthenticationProperties? properties) =>
            throw new InvalidOperationException(Secret);

        public Task SignOutAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) =>
            throw new InvalidOperationException(Secret);
    }
}
