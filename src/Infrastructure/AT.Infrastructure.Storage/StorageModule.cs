using AppTemplate.Application.Features.Files.Configuration.Options;
using AppTemplate.Application.Features.Files.Ports.FileContentScanner;
using AppTemplate.Infrastructure.Storage.Features.Files.Adapters.Providers;
using AppTemplate.Infrastructure.Storage.Features.Files.Adapters.Scanners;
using AppTemplate.Infrastructure.Storage.Features.Files.Configuration.Options;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace AppTemplate.Infrastructure.Storage;

public static class StorageModule
{
    private static readonly Dictionary<string, Func<IServiceCollection, IConfiguration, IServiceCollection>> _fileStores =
        new(StringComparer.OrdinalIgnoreCase)
        {
            [S3FileStoreProvider.Name] = S3FileStoreProvider.AddS3FileStore,
            [FileSystemFileStoreProvider.Name] = FileSystemFileStoreProvider.AddFileSystemFileStore,
        };

    public static IServiceCollection AddStorageModule(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        AddFileStore(services, configuration);

        AddScanner(services, configuration);

        services.TryAddSingleton(TimeProvider.System);

        services.TryAddEnumerable(
            ServiceDescriptor.Singleton<IValidateOptions<FilesOptions>, FilesCategoriesStorageValidator>());
        services.TryAddEnumerable(
            ServiceDescriptor.Singleton<IValidateOptions<FilesOptions>, FilesCategoriesScanningValidator>());

        return services;
    }

    private static void AddFileStore(IServiceCollection services, IConfiguration configuration)
    {
        string provider = (configuration.GetSection(FilesStorageOptions.SectionName).Get<FilesStorageOptions>()
            ?? new FilesStorageOptions()).Provider;

        if (!_fileStores.TryGetValue(provider, out var addFileStore))
        {
            throw new InvalidOperationException(
                $"'{FilesStorageOptions.SectionName}:Provider' is '{provider}', which names no store this " +
                $"module implements. Use one of {string.Join(", ", _fileStores.Keys.Select(name => $"'{name}'"))}.");
        }

        addFileStore(services, configuration);
    }

    private static void AddScanner(IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<FilesScanningOptions>()
            .Bind(configuration.GetSection(FilesScanningOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<FilesScanningOptions>, FilesScanningOptionsValidator>();

        bool enabled = configuration.GetSection(FilesScanningOptions.SectionName)
            .GetValue<bool>(nameof(FilesScanningOptions.Enabled));

        if (enabled)
        {
            services.AddScoped<IFileContentScanner, ClamAvFileContentScanner>();
        }
        else
        {
            services.AddScoped<IFileContentScanner, NoOpFileContentScanner>();
        }
    }
}
