using Amazon.S3;
using AppTemplate.Application.Features.Files.Configuration.Options;
using AppTemplate.Application.Features.Files.Ports.FileContentInventory;
using AppTemplate.Application.Features.Files.Ports.FileContentStore;
using AppTemplate.Application.Features.Files.Ports.FileDirectTransfer;
using AppTemplate.Infrastructure.Storage.Features.Files.Access.Stores;
using AppTemplate.Infrastructure.Storage.Features.Files.Adapters.Inventories;
using AppTemplate.Infrastructure.Storage.Features.Files.Adapters.Services;
using AppTemplate.Infrastructure.Storage.Features.Files.Adapters.Transfers;
using AppTemplate.Infrastructure.Storage.Features.Files.Configuration.Options;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace AppTemplate.Infrastructure.Storage.Features.Files.Adapters.Providers;

internal static class S3FileStoreProvider
{
    internal const string Name = "S3";

    internal static IServiceCollection AddS3FileStore(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton(new FileStoreProvider(Name, SignsUrls: true));

        services.AddOptions<FilesStorageS3Options>()
            .Bind(configuration.GetSection(FilesStorageS3Options.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<FilesStorageS3Options>, FilesStorageS3OptionsValidator>();
        services.TryAddEnumerable(
            ServiceDescriptor.Singleton<IValidateOptions<FilesOptions>, FilesGrantWindowsValidator>());

        services.AddSingleton<IAmazonS3>(provider =>
            BucketClientFactory.Create(provider.GetRequiredService<IOptions<FilesStorageS3Options>>().Value));

        services.AddKeyedSingleton<IAmazonS3>(
            BucketClientFactory.SigningClientKey,
            (provider, _) =>
                BucketClientFactory.CreateForSigning(provider.GetRequiredService<IOptions<FilesStorageS3Options>>().Value));

        services.AddKeyedSingleton<IAmazonS3>(
            BucketClientFactory.WritingClientKey,
            (provider, _) =>
                BucketClientFactory.CreateForWriting(provider.GetRequiredService<IOptions<FilesStorageS3Options>>().Value));

        services.AddScoped<IFileContentStore, S3FileContentStore>();
        services.AddScoped<IFileContentInventory, S3FileContentInventory>();
        services.AddScoped<IFileDirectTransfer, S3FileDirectTransfer>();

        return services;
    }
}
