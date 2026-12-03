using AppTemplate.PresentationAppMcp.Common.Hosting;
using Shouldly;
using Xunit;

namespace AppTemplate.PresentationAppMcp.UnitTests.Common.Hosting;

public sealed class McpOptionsValidatorTests
{
    [Theory]
    [InlineData("https://tools.example.com/mcp")]
    [InlineData("http://localhost:5190/mcp")]
    public void TheAddressClientsConnectTo_IsAccepted(string resource) =>
        new McpOptionsValidator().Validate(null, new McpOptions { Resource = resource }).Succeeded.ShouldBeTrue();

    [Theory]
    [InlineData("")]
    [InlineData("/mcp")]
    [InlineData("ftp://tools.example.com/mcp")]
    [InlineData("https://tools.example.com/")]
    [InlineData("https://tools.example.com/mcp?tenant=1")]
    [InlineData("https://tools.example.com/mcp#tools")]
    public void AnythingElse_IsRefused(string resource) =>
        new McpOptionsValidator().Validate(null, new McpOptions { Resource = resource }).Failed.ShouldBeTrue();

    [Theory]
    [InlineData("mcp.read")]
    [InlineData("api://tools/Tools.Read")]
    public void AScopeAsTheProviderPublishesIt_IsAccepted(string scope) =>
        new McpOptionsValidator().Validate(null, WithReadScope(scope)).Succeeded.ShouldBeTrue();

    [Theory]
    [InlineData("")]
    [InlineData("read write")]
    [InlineData("read\\")]
    [InlineData("read\t")]
    [InlineData("write")]
    public void AnythingButOneScopeOfItsOwn_IsRefusedAsTheReadScope(string scope) =>
        new McpOptionsValidator().Validate(null, WithReadScope(scope)).Failed.ShouldBeTrue();

    private static McpOptions WithReadScope(string scope) =>
        new() { Resource = "https://tools.example.com/mcp", ReadScope = scope };
}
