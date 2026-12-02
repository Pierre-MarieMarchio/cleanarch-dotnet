using AppTemplate.Api.Common.Errors;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Shouldly;
using Xunit;

namespace AppTemplate.Api.UnitTests.Common.Errors;

public sealed class ProblemDetailsExtensionsTests
{
    private const string _problemTypes = "https://problems.example/errors";

    [Fact]
    public void TheFrameworksDefaultType_GivesWayToTheProjectsOwn()
    {
        var context = Context();
        string frameworkDefault = context.RequestServices
            .GetRequiredService<IOptions<ApiBehaviorOptions>>().Value.ClientErrorMapping[StatusCodes.Status404NotFound].Link!;
        var problem = new ProblemDetails { Status = StatusCodes.Status404NotFound, Type = frameworkDefault };

        ProblemDetailsExtensions.Customise(new ProblemDetailsContext { HttpContext = context, ProblemDetails = problem });

        problem.Type.ShouldBe($"{_problemTypes}/route.notFound");
    }

    [Fact]
    public void ATypeAWriterChose_IsKept()
    {
        var problem = new ProblemDetails { Status = StatusCodes.Status404NotFound, Type = "https://example.org/problems/chosen" };

        ProblemDetailsExtensions.Customise(new ProblemDetailsContext { HttpContext = Context(), ProblemDetails = problem });

        problem.Type.ShouldBe("https://example.org/problems/chosen");
    }

    private static DefaultHttpContext Context()
    {
        var services = new ServiceCollection();
        services.AddControllers();
        services.AddSingleton(Options.Create(new ProblemTypeOptions { BaseUri = _problemTypes }));

        return new DefaultHttpContext { RequestServices = services.BuildServiceProvider() };
    }
}
