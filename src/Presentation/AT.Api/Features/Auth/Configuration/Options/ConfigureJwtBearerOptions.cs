using AppTemplate.Api.Common.Errors;
using AppTemplate.Infrastructure.Auth.Features.Sessions.Adapters.Services;
using AppTemplate.Infrastructure.Auth.Features.Sessions.Configuration.Options;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;

namespace AppTemplate.Api.Features.Auth.Configuration.Options;

internal sealed class ConfigureJwtBearerOptions(IOptions<JwtOptions> jwtOptions, SessionTokenVerifier tokens)
    : IConfigureNamedOptions<JwtBearerOptions>
{
    public void Configure(JwtBearerOptions options) =>
        Configure(JwtBearerDefaults.AuthenticationScheme, options);

    public void Configure(string? name, JwtBearerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (!string.Equals(name, JwtBearerDefaults.AuthenticationScheme, StringComparison.Ordinal))
        {
            return;
        }

        options.RequireHttpsMetadata = jwtOptions.Value.RequireHttpsMetadata;
        options.SaveToken = false;
        options.TokenValidationParameters = tokens.CreateParameters();

        options.Events = new JwtBearerEvents
        {
            OnChallenge = context =>
            {
                context.HandleResponse();

                return WriteProblemAsync(
                    context.HttpContext,
                    StatusCodes.Status401Unauthorized,
                    "Unauthorized",
                    "This endpoint requires a valid access token.");
            },

            OnForbidden = context => WriteProblemAsync(
                context.HttpContext,
                StatusCodes.Status403Forbidden,
                "Forbidden",
                "The authenticated caller is not permitted to access this resource."),

            OnTokenValidated = async context =>
            {
                string? rejection = await context.HttpContext.RequestServices
                    .GetRequiredService<SessionPrincipalVerifier>()
                    .RejectionOfAsync(context.Principal);

                if (rejection is not null)
                {
                    context.Fail(rejection);
                }
            },
        };
    }

    private static Task WriteProblemAsync(HttpContext context, int status, string title, string detail) =>
        ProblemResponse.WriteAsync(
            context,
            status,
            ProblemDetailsNormaliser.CodeFor(status),
            title,
            detail,
            context.RequestAborted);
}
