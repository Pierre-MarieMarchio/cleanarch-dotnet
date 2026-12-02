namespace AppTemplate.Application.Features.Files.Configuration.Options;

public sealed class OrphanSweepOptions
{
    public int PageSize { get; set; } = 500;

    public int MaxPagesPerPass { get; set; } = 500;
}
