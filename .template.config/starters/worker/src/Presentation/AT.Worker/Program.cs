using AppTemplate.Worker;

var builder = Microsoft.Extensions.Hosting.Host.CreateApplicationBuilder(args);

builder.Logging.ClearProviders();

builder.Logging.AddJsonConsole(options => options.IncludeScopes = true);

WorkerComposition.AddServices(builder.Services, builder.Configuration);

using var host = builder.Build();

await host.RunAsync();
