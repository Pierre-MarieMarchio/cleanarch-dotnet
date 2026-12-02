using System.Security.Claims;
using AppTemplate.Application.Auth.Features.Sessions.UseCases.Commands.Login;
using AppTemplate.Application.Auth.Features.Sessions.UseCases.Commands.Logout;
using AppTemplate.Infrastructure.Auth.Features.Sessions.Adapters.Services;
using Mediator;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace AppTemplate.PresentationAppPortal.Features.Auth.Composition;

public sealed class CookieSession(SessionTokenVerifier tokens, ISender sender)
{
    internal const string RefreshTokenName = "refresh_token";

    public async Task<bool> SignInAsync(HttpContext context, LoginOutcome.Authenticated session)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(session);

        var validated = await tokens.ValidateAsync(session.AccessToken);

        if (!validated.IsValid)
        {
            return false;
        }

        var identity = new ClaimsIdentity(
            validated.ClaimsIdentity.Claims,
            CookieAuthenticationDefaults.AuthenticationScheme,
            validated.ClaimsIdentity.NameClaimType,
            validated.ClaimsIdentity.RoleClaimType);

        var properties = new AuthenticationProperties
        {
            IsPersistent = true,
            ExpiresUtc = session.RefreshTokenExpiresAt,
        };
        properties.StoreTokens([new AuthenticationToken { Name = RefreshTokenName, Value = session.RefreshToken }]);

        await context.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity), properties);

        return true;
    }

    public async Task SignOutAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        string? refreshToken = await context.GetTokenAsync(CookieAuthenticationDefaults.AuthenticationScheme, RefreshTokenName);

        if (!string.IsNullOrEmpty(refreshToken))
        {
            await sender.Send(new LogoutCommand(refreshToken), context.RequestAborted);
        }

        await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    }
}
