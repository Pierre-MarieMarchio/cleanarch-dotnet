using System.Text.RegularExpressions;
using AppTemplate.Architecture.Tests.Fixtures;
using Shouldly;
using Xunit;

namespace AppTemplate.Architecture.Tests.Rules;

public sealed partial class HttpHostPipelineTests
{
    private const string _webSdk = "Microsoft.NET.Sdk.Web";
    private const string _apiProject = "AppTemplate.Api";
    private const string _forwardedHeaders = "UseTrustedForwardedHeaders";

    [GeneratedRegex(@"^\s*app\.(Use[A-Za-z0-9_]+)\s*\(", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex Middleware();

    [Fact]
    public void EveryHostButTheApi_AppliesTheForwardedHeadersFirst()
    {
        var offences = ProjectReferenceGraph.SourceProjects.Values
            .Where(project => project.HasProgram && project.Sdk == _webSdk && project.Name != _apiProject)
            .Select(project => Path.Combine(ProjectReferenceGraph.RootOf(project), "Program.cs"))
            .Select(program => (Program: program, First: FirstMiddlewareIn(File.ReadAllText(program))))
            .Where(host => host.First != _forwardedHeaders)
            .Select(host => $"{RepositoryTree.Relative(host.Program)}: '{host.First ?? "nothing"}' comes first")
            .Order(StringComparer.Ordinal)
            .ToList();

        offences.ShouldBeEmpty(
            $"A host that serves HTTP applies the forwarded headers with {_forwardedHeaders} before any other "
            + "middleware, or what runs ahead of it reads the proxy's address and scheme: a sign-in builds an "
            + "http redirect behind a TLS-terminating proxy and the security log records the proxy. The API "
            + "applies them first in UseHttpPipeline, which RequestPipelineTests holds. Move the call to the "
            + "first app.Use line of each Program.cs named here.");
    }

    [Fact]
    public void TheFirstMiddleware_IsTheFirstAppUseLine_AndNothingElse()
    {
        FirstMiddlewareIn("""
            var app = builder.Build();
            // app.UseCommentedOut();
            services.UseNotTheApp();
                app.UseTrustedForwardedHeaders ();
            app.UseAuthentication();
            """).ShouldBe(_forwardedHeaders);

        FirstMiddlewareIn("app.MapHealthEndpoints();").ShouldBeNull();
    }

    private static string? FirstMiddlewareIn(string source) =>
        Middleware().Match(source) is { Success: true } first ? first.Groups[1].Value : null;
}
