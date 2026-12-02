using System.Text.Json;
using AppTemplate.Api.Features.Auth.Configuration.Options;
using AppTemplate.Api.UnitTests.TestSupport;
using AppTemplate.Infrastructure.Auth.Features.Sessions.Adapters.Services;
using AppTemplate.Infrastructure.Auth.Features.Sessions.Configuration.Options;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using Shouldly;
using Xunit;

namespace AppTemplate.Api.UnitTests.Features.Auth.Configuration.Options;

public sealed class ConfigureJwtBearerOptionsTests
{
    private const string _problemTypes = "https://problems.example/errors";

    private static readonly AuthenticationScheme _scheme =
        new(JwtBearerDefaults.AuthenticationScheme, displayName: null, typeof(JwtBearerHandler));

    private static CancellationToken TestToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AChallenge_AnswersTheProjectsProblemDocument()
    {
        var options = Configured();
        var context = Context();

        await options.Events.Challenge(new JwtBearerChallengeContext(context, _scheme, options, new AuthenticationProperties()));

        await ShouldAnswerAsync(context, StatusCodes.Status401Unauthorized, "auth.required");
    }

    [Fact]
    public async Task AForbiddenCaller_IsAnsweredTheProjectsProblemDocument()
    {
        var options = Configured();
        var context = Context();

        await options.Events.Forbidden(new ForbiddenContext(context, _scheme, options));

        await ShouldAnswerAsync(context, StatusCodes.Status403Forbidden, "auth.forbidden");
    }

    private static JwtBearerOptions Configured()
    {
        var jwt = new OptionsWrapper<JwtOptions>(new JwtOptions
        {
            Key = "api-unit-tests-signing-key-0123456789-abcdefghij",
            Issuer = "https://localhost/app-template",
            Audience = "app-template-api",
        });
        var options = new JwtBearerOptions();

        new ConfigureJwtBearerOptions(jwt, new SessionTokenVerifier(jwt)).Configure(options);

        return options;
    }

    private static DefaultHttpContext Context()
    {
        var context = HttpContextFactory.Create(_problemTypes);
        context.Response.Body = new MemoryStream();

        return context;
    }

    private static async Task ShouldAnswerAsync(DefaultHttpContext context, int status, string code)
    {
        context.Response.StatusCode.ShouldBe(status);
        context.Response.ContentType.ShouldStartWith("application/problem+json");

        context.Response.Body.Position = 0;
        using var document = await JsonDocument.ParseAsync(context.Response.Body, cancellationToken: TestToken);
        var problem = document.RootElement;

        problem.GetProperty("status").GetInt32().ShouldBe(status);
        problem.GetProperty("code").GetString().ShouldBe(code);
        problem.GetProperty("type").GetString().ShouldBe($"{_problemTypes}/{code}");
        problem.GetProperty("traceId").GetString().ShouldBe(context.TraceIdentifier);
    }
}
