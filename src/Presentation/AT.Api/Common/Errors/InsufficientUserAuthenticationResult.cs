using System.Globalization;
using Microsoft.AspNetCore.Mvc;

namespace AppTemplate.Api.Common.Errors;

internal sealed class InsufficientUserAuthenticationResult(ProblemDetails problem, TimeSpan maxAuthenticationAge)
    : ObjectResult(problem)
{
    private string Challenge { get; } = string.Create(
        CultureInfo.InvariantCulture,
        $"Bearer error=\"insufficient_user_authentication\", max_age={(long)maxAuthenticationAge.TotalSeconds}");

    public override void OnFormatting(ActionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        base.OnFormatting(context);
        context.HttpContext.Response.Headers.WWWAuthenticate = Challenge;
    }
}
