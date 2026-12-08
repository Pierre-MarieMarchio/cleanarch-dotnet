using AppTemplate.Presentation.Core.Http.Errors;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Shouldly;
using Xunit;

namespace AppTemplate.Presentation.Core.UnitTests.Http.Errors;

public sealed class ProblemDocumentsRegistrationTests
{
    private const string _problemTypes = "https://problems.example/errors";

    [Theory]
    [InlineData(StatusCodes.Status400BadRequest, "request.malformed")]
    [InlineData(StatusCodes.Status401Unauthorized, "auth.required")]
    [InlineData(StatusCodes.Status404NotFound, "route.notFound")]
    [InlineData(StatusCodes.Status405MethodNotAllowed, "request.methodNotAllowed")]
    [InlineData(StatusCodes.Status500InternalServerError, "server.unexpected")]
    public void TheTypeMvcWritesByDefault_GivesWayToTheProjectsOwn(int status, string code)
    {
        var context = Context();
        string frameworkDefault = context.RequestServices
            .GetRequiredService<IOptions<ApiBehaviorOptions>>().Value.ClientErrorMapping[status].Link!;
        var problem = new ProblemDetails { Status = status, Type = frameworkDefault };

        ProblemDocumentsRegistration.Customise(new ProblemDetailsContext { HttpContext = context, ProblemDetails = problem });

        problem.Type.ShouldBe($"{_problemTypes}/{code}");
    }

    [Fact]
    public void TheTypeTheStatusCodePagesWriteByDefault_GivesWayToTheProjectsOwn()
    {
        var context = Context();
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        var problem = new ProblemDetails { Type = "https://tools.ietf.org/html/rfc9110#section-15.5.5" };

        ProblemDocumentsRegistration.Customise(new ProblemDetailsContext { HttpContext = context, ProblemDetails = problem });

        problem.Type.ShouldBe($"{_problemTypes}/route.notFound");
    }

    [Fact]
    public void ATypeAWriterChose_IsKept()
    {
        var problem = new ProblemDetails { Status = StatusCodes.Status404NotFound, Type = "https://example.org/problems/chosen" };

        ProblemDocumentsRegistration.Customise(new ProblemDetailsContext { HttpContext = Context(), ProblemDetails = problem });

        problem.Type.ShouldBe("https://example.org/problems/chosen");
    }

    private static DefaultHttpContext Context()
    {
        var services = new ServiceCollection();
        services.AddControllers();
        services.AddSingleton(Options.Create(new ProblemTypesOptions { BaseUri = _problemTypes }));

        return new DefaultHttpContext { RequestServices = services.BuildServiceProvider() };
    }
}
