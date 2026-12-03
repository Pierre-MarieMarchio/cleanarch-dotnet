using Microsoft.Extensions.Options;

namespace AppTemplate.PresentationAppMcp.Common.Hosting;

internal sealed class McpOptionsValidator : IValidateOptions<McpOptions>
{
    public ValidateOptionsResult Validate(string? name, McpOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var failures = new List<string>();

        if (!Uri.TryCreate(options.Resource, UriKind.Absolute, out var resource)
            || resource.Scheme is not ("https" or "http")
            || !string.IsNullOrEmpty(resource.Query)
            || !string.IsNullOrEmpty(resource.Fragment)
            || !resource.AbsolutePath.EndsWith(McpEndpoint.Path, StringComparison.Ordinal))
        {
            failures.Add(
                $"{McpOptions.SectionName}:Resource must be the absolute http or https address MCP clients connect to, "
                + $"ending in {McpEndpoint.Path}, without a query or a fragment: tokens are issued for it.");
        }

        foreach ((string key, string scope) in Scopes(options))
        {
            if (!IsOneScope(scope))
            {
                failures.Add(
                    $"{McpOptions.SectionName}:{key} must be one scope as the provider publishes it: "
                    + "printable ASCII without a space, a quote or a backslash (RFC 6749, section 3.3).");
            }
        }

        if (string.Equals(options.ReadScope, options.WriteScope, StringComparison.Ordinal))
        {
            failures.Add(
                $"{McpOptions.SectionName}:ReadScope and {McpOptions.SectionName}:WriteScope name the same scope: "
                + "every token that may read would also call the tools that write.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    private static (string Key, string Scope)[] Scopes(McpOptions options) =>
    [
        (nameof(McpOptions.ReadScope), options.ReadScope),
        (nameof(McpOptions.WriteScope), options.WriteScope),
    ];

    private static bool IsOneScope(string scope) =>
        !string.IsNullOrEmpty(scope) && scope.All(character => character is >= '!' and <= '~' and not '"' and not '\\');
}
