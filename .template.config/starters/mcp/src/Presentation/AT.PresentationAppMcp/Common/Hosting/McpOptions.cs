namespace AppTemplate.PresentationAppMcp.Common.Hosting;

public sealed class McpOptions
{
    public const string SectionName = "Mcp";

    public string Resource { get; set; } = string.Empty;

    public string ReadScope { get; set; } = "read";

    public string WriteScope { get; set; } = "write";
}
