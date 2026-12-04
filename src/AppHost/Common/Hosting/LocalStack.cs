using System.Net;
using System.Text.RegularExpressions;
using Aspire.Hosting.Dotnet;

namespace AppTemplate.AppHost.Common.Hosting;

internal sealed partial class LocalStack
{
    private const string _healthPath = "/health";
    private const string _databaseName = "appdb";
    private const string _defaultConnection = "Default";
    //#if (files)
    private const string _bucketName = "app-files";
    private const string _storageAccessKeyId = "app-template-dev";
    //#endif

    private readonly IDistributedApplicationBuilder _builder;
    private readonly ProjectFile _project;
    //#if (serverDatabase)
    private readonly IResourceBuilder<IResource> _database;
    //#endif
    private readonly IResourceBuilder<IResourceWithConnectionString> _connectionString;
    //#if (sendsEmail)
    private readonly IResourceBuilder<ContainerResource> _mailCatcher;
    private readonly IResourceBuilder<ParameterResource> _emailPassword;
    //#endif
    //#if (files)
    private readonly IResourceBuilder<ContainerResource> _objectStore;
    private readonly IResourceBuilder<ParameterResource> _storageSecretKey;
    //#endif
    //#if (localAuth)
    private readonly IResourceBuilder<ParameterResource> _jwtKey;
    private readonly IResourceBuilder<ParameterResource> _seedEnabled;
    private readonly IResourceBuilder<ParameterResource> _seedAdminPassword;
    //#endif
    /*#if (externalAuth)
    private readonly IResourceBuilder<ParameterResource> _authority;
    private readonly IResourceBuilder<ParameterResource> _audience;
    private readonly IResourceBuilder<ParameterResource> _interactiveClientId;
    private readonly IResourceBuilder<ParameterResource> _interactiveClientSecret;
    private readonly IResourceBuilder<ParameterResource> _browserClientId;
    #endif*/

    internal LocalStack(IDistributedApplicationBuilder builder, ProjectFile project)
    {
        _builder = builder;
        _project = project;

        var images = ContainerImages.FromCompose(project.Root);

        /*#if (sqlServer)
        var database = builder.AddSqlServer("db")
            .WithComposeImage(images)
            .WithEnvironment("MSSQL_MEMORY_LIMIT_MB", "1024")
            .WithDataVolume()
            .AddDatabase(_databaseName);

        _database = database;
        _connectionString = database;
        #else*/
        var database = builder.AddPostgres("db", builder.AddParameter("db-username", "appuser"))
            .WithComposeImage(images)
            .WithEnvironment("POSTGRES_DB", _databaseName)
            .WithEnvironment("POSTGRES_INITDB_ARGS", "--encoding=UTF8 --locale=C")
            .WithDataVolume()
            .AddDatabase(_databaseName);

        _database = database;
        _connectionString = builder.AddConnectionString(
            $"{_databaseName}-connection",
            ReferenceExpression.Create($"{database.Resource.ConnectionStringExpression};Include Error Detail=true;Gss Encryption Mode=Disable"));
        //#endif
        //#if (sendsEmail)

        _mailCatcher = builder.AddContainer("mailpit", "axllent/mailpit")
            .WithComposeImage(images)
            .WithEnvironment("MP_SMTP_AUTH_ACCEPT_ANY", "true")
            .WithEnvironment("MP_SMTP_AUTH_ALLOW_INSECURE", "true")
            .WithEnvironment("MP_MAX_MESSAGES", "500")
            .WithHttpEndpoint(targetPort: 8025, name: "ui")
            .WithEndpoint(targetPort: 1025, scheme: "tcp", name: "smtp");

        _emailPassword = builder.AddParameter("email-password", string.Empty, secret: true).AsOptional();
        //#endif

        //#if (files)
        _storageSecretKey = builder.AddParameter("storage-secret-access-key", Generated(), secret: true, persist: true);

        var objectStore = builder.AddContainer("objectstore", "chrislusf/seaweedfs")
            .WithComposeImage(images)
            .WithArgs(
                "mini", "-dir=/data", "-s3.port=9000", $"-bucket={_bucketName}",
                "-s3.autoCreateBucket=false", "-master.telemetry=false",
                "-admin.ui=false", "-webdav=false", "-s3.port.iceberg=0", "-s3.port.lance=0")
            .WithEnvironment("AWS_ACCESS_KEY_ID", _storageAccessKeyId)
            .WithEnvironment("AWS_SECRET_ACCESS_KEY", _storageSecretKey)
            .WithHttpEndpoint(targetPort: 9000, name: "s3")
            .WithHttpEndpoint(targetPort: 8888, name: "filer")
            .WithHttpHealthCheck("/healthz", endpointName: "s3")
            .WithHttpHealthCheck($"/buckets/{_bucketName}/", endpointName: "filer");
        _objectStore = objectStore.WithVolume(VolumeNameGenerator.Generate(objectStore, "data"), "/data");
        //#endif

        //#if (localAuth)
        _jwtKey = builder.AddParameter("jwt-key", Generated(), secret: true, persist: true);
        _seedEnabled = builder.AddParameter("seed-enabled", "false");
        _seedAdminPassword = builder.AddParameter("seed-admin-password", Generated(), secret: true, persist: true);
        //#endif
        /*#if (externalAuth)
        _authority = builder.AddParameter("external-auth-authority");
        _audience = builder.AddParameter("external-auth-audience");
        _interactiveClientId = builder.AddParameter("external-auth-interactive-client-id", string.Empty).AsOptional();
        _interactiveClientSecret = builder.AddParameter("external-auth-interactive-client-secret", string.Empty, secret: true).AsOptional();
        _browserClientId = builder.AddParameter("external-auth-browser-client-id", string.Empty).AsOptional();
        #endif*/
    }

    internal void AddHosts()
    {
        var waitForTheSchema = WaitForTheServicesAndTheMigrations(AddMigrations());
        var api = _project.Presentation
            .Where(host => host.Framework == "api")
            .Select(host => AddApi(host, waitForTheSchema))
            .SingleOrDefault();
        Action<IResourceBuilder<DotnetProjectResource>> waitForUpstream = api is null
            ? waitForTheSchema
            : host =>
            {
                waitForTheSchema(host);
                host.WaitFor(api);
            };

        /*#if (localAuth)*/
        var others = StartTheOtherHosts(waitForTheSchema, waitForUpstream);

        foreach (var host in api is null ? others : [api, .. others])
        {
            WithMailedLinks(host, api ?? host);
        }
        /*#else
        StartTheOtherHosts(waitForTheSchema, waitForUpstream);
        #endif*/

        foreach (var app in _project.WebApps)
        {
            AddWebApp(app, api ?? throw new InvalidOperationException(
                $"{ProjectFile.FileName} records the web app {app.Name}, which relays to the API, but no API."));
        }
    }

    private List<IResourceBuilder<DotnetProjectResource>> StartTheOtherHosts(
        Action<IResourceBuilder<DotnetProjectResource>> waitForTheSchema,
        Action<IResourceBuilder<DotnetProjectResource>> waitForUpstream)
    {
        var kinds = HostKind.All();

        return
        [
            .. _project.Presentation
                .Where(host => host.Framework != "api")
                .Select(host => (kinds.GetValueOrDefault(host.Framework) ?? throw new InvalidOperationException(
                        $"{ProjectFile.FileName} records the host {host.Name} as {host.Framework}, and no {nameof(HostKind)} under "
                        + $"src/AppHost lists {host.Framework} among its frameworks: add one that says how the host starts."))
                    .Start(new HostStart(this, host, waitForTheSchema, waitForUpstream)))
                .OfType<IResourceBuilder<DotnetProjectResource>>(),
        ];
    }

    private IResourceBuilder<DotnetProjectResource> AddApi(
        PresentationProject host,
        Action<IResourceBuilder<DotnetProjectResource>> waitForTheSchema)
    {
        var api = AddHost("api", host)
            .WithHttpEndpoint(name: "http")
            .WithHttpHealthCheck(_healthPath)
            .WithEnvironment("ReverseProxy__Enabled", "true")
            .WithEnvironment("ReverseProxy__KnownProxies__0", IPAddress.Loopback.ToString())
            .WithEnvironment("ReverseProxy__KnownProxies__1", IPAddress.IPv6Loopback.ToString());

        waitForTheSchema(api);
        //#if (localAuth)
        WithSessionTokens(api);
        //#endif

        return api;
    }

    internal IResourceBuilder<DotnetProjectResource> AddHttpHost(PresentationProject host) =>
        AddHost($"presentation-{Kebab(host.Name)}", host)
            .WithHttpEndpoint(name: "http")
            .WithHttpHealthCheck(_healthPath);
    /*#if (externalAuth)

    internal void WithInteractiveClient(IResourceBuilder<DotnetProjectResource> host) =>
        host
            .WithEnvironment("Authentication__External__Interactive__ClientId", _interactiveClientId)
            .WithEnvironment("Authentication__External__Interactive__ClientSecret", _interactiveClientSecret);
    #endif*/

    private Action<IResourceBuilder<DotnetProjectResource>> WaitForTheServicesAndTheMigrations(IResourceBuilder<ContainerResource> migrations) =>
        host =>
        {
            WaitForTheServices(host);
            host.WaitForCompletion(migrations);
        };

    private IResourceBuilder<ContainerResource> AddMigrations()
    {
        //#if (localAuth)
        var identity = AddMigration("migrate-identity", "Auth");
        //#endif
        var business = AddMigration("migrate", "Persistence");
        //#if (localAuth)
        business.WaitForCompletion(identity);
        //#endif

        return business;
    }

    private IResourceBuilder<ContainerResource> AddMigration(string name, string module)
    {
        var migration = ReadingTheDatabase(_builder.AddDockerfile(name, _project.Root, "Dockerfile", stage: "migrate")
            .WithBuildArg("PROJECT", _project.InfrastructureFolder(module)));
        //#if (serverDatabase)
        migration.WaitFor(_database);
        //#endif

        return migration;
    }

    private IResourceBuilder<T> ReadingTheDatabase<T>(IResourceBuilder<T> resource)
        where T : IResourceWithEnvironment =>
        resource
            .WithReferenceEnvironment(ReferenceEnvironmentInjectionFlags.ConnectionString)
            .WithReference(_connectionString, _defaultConnection);

    private void WaitForTheServices(IResourceBuilder<DotnetProjectResource> host)
    {
        //#if (serverDatabase)
        host.WaitFor(_database);
        //#endif
        //#if (sendsEmail)
        host.WaitForStart(_mailCatcher);
        //#endif
        //#if (files)
        host.WaitFor(_objectStore);
        //#endif
    }

    //#if (localAuth)
    private static void WithMailedLinks(IResourceBuilder<DotnetProjectResource> host, IResourceBuilder<DotnetProjectResource> pages)
    {
        if (!pages.Resource.Annotations.OfType<EndpointAnnotation>().Any(endpoint => endpoint.Name == "http"))
        {
            return;
        }

        var address = pages.GetEndpoint("http");

        host
            .WithEnvironment("EmailConfirmation__ConfirmEmailUrl", $"{address}/confirm-email")
            .WithEnvironment("PasswordReset__ResetPasswordUrl", $"{address}/reset-password")
            .WithEnvironment("EmailChange__ConfirmEmailChangeUrl", $"{address}/confirm-email-change");
    }

    internal void WithSessionTokens(IResourceBuilder<DotnetProjectResource> host) =>
        host.WithEnvironment("Jwt__Key", _jwtKey);

    //#endif
    private void AddWebApp(WebApp app, IResourceBuilder<DotnetProjectResource> api)
    {
        string workspace = Path.Combine(_project.Root, "src", "Web");
        string context = PublishesTheDotNetClient(app) ? _project.Root : workspace;
        string dockerfile = Path.Combine(workspace, "apps", app.Name, "Dockerfile");

        /*#if (externalAuth)
        var web = _builder
        #else*/
        _builder
        /*#endif*/
            .AddDockerfile($"web-{Kebab(app.Name)}", context, Path.GetRelativePath(context, dockerfile))
            .WithHttpEndpoint(port: app.Port, targetPort: 8080, name: "http")
            .WithHttpHealthCheck("/")
            .WithEnvironment("API_UPSTREAM", api.GetEndpoint("http"))
            .WaitFor(api);
        /*#if (externalAuth)

        if (app.Rendering == "ssr")
        {
            web
                .WithEnvironment("EXTERNAL_AUTH_AUTHORITY", _authority)
                .WithEnvironment("EXTERNAL_AUTH_INTERACTIVE_CLIENT_ID", _interactiveClientId)
                .WithEnvironment("EXTERNAL_AUTH_INTERACTIVE_CLIENT_SECRET", _interactiveClientSecret)
                .WithEnvironment("EXTERNAL_AUTH_INTERACTIVE_SCOPE", string.Empty)
                .WithEnvironment("PUBLIC_ORIGIN", web.GetEndpoint("http"));
        }

        if (app.Framework == "blazor-wasm")
        {
            web
                .WithEnvironment("SIGN_IN_AUTHORITY", _authority)
                .WithEnvironment("SIGN_IN_CLIENT_ID", _browserClientId);
        }
        #endif*/
    }

    private static bool PublishesTheDotNetClient(WebApp app) => app.Framework == "blazor-wasm";

    internal IResourceBuilder<DotnetProjectResource> AddHost(string name, PresentationProject host)
    {
        var project = _builder.AddDotnetProject(name, _project.ProjectPath(host.Name), options => options.ExcludeLaunchProfile = true)
            .WithEnvironment("ASPNETCORE_ENVIRONMENT", "Development");

        ReadingTheDatabase(project);

        //#if (localAuth)
        project
            .WithEnvironment("IdentitySeed__Enabled", _seedEnabled)
            .WithEnvironment("IdentitySeed__AdminPassword", _seedAdminPassword);
        //#endif
        /*#if (externalAuth)
        project
            .WithEnvironment("Authentication__External__Authority", _authority)
            .WithEnvironment("Authentication__External__Audience", _audience);
        #endif*/
        //#if (files)
        var storage = _objectStore.GetEndpoint("s3");

        project
            .WithEnvironment("Files__Storage__S3__BucketName", _bucketName)
            .WithEnvironment("Files__Storage__S3__Endpoint", storage)
            .WithEnvironment("Files__Storage__S3__PublicEndpoint", storage)
            .WithEnvironment("Files__Storage__S3__AccessKeyId", _storageAccessKeyId)
            .WithEnvironment("Files__Storage__S3__SecretAccessKey", _storageSecretKey);
        //#endif
        //#if (sendsEmail)

        var smtp = _mailCatcher.GetEndpoint("smtp");

        project
            .WithEnvironment("Email__Smtp__Host", $"{smtp.Property(EndpointProperty.Host)}")
            .WithEnvironment("Email__Smtp__Port", $"{smtp.Property(EndpointProperty.Port)}")
            .WithEnvironment("Email__Smtp__Password", _emailPassword);
        //#endif

        return project.WithEnvironment(ExportTelemetryToTheDashboard);
    }

    private static void ExportTelemetryToTheDashboard(EnvironmentCallbackContext context)
    {
        var variables = context.EnvironmentVariables;

        if (variables.ContainsKey("OTEL_EXPORTER_OTLP_ENDPOINT"))
        {
            variables["OpenTelemetry__Enabled"] = "true";
        }
    }

    private static GenerateParameterDefault Generated() => new() { MinLength = 48, Special = false };

    internal static string Kebab(string name) =>
        Separators().Replace(LowerThenUpper().Replace(UpperRunThenWord().Replace(name, "$1-$2"), "$1-$2"), "-")
            .ToLowerInvariant();

    [GeneratedRegex("([A-Z]+)([A-Z][a-z])", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex UpperRunThenWord();

    [GeneratedRegex("([a-z0-9])([A-Z])", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex LowerThenUpper();

    [GeneratedRegex(@"[.\s_-]+", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex Separators();
}
