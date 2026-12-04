namespace AppTemplate.Api.Common.Jobs;

internal interface IFeatureJobs
{
    void Add(IServiceCollection services, IConfiguration configuration);
}
