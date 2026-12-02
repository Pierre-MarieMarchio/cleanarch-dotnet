using Microsoft.AspNetCore.Mvc;

namespace AppTemplate.Api.Common.Errors;

[AttributeUsage(AttributeTargets.Method)]
internal sealed class ProducesInsufficientUserAuthenticationAttribute : ProducesResponseTypeAttribute
{
    public ProducesInsufficientUserAuthenticationAttribute()
        : base(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)
    {
        Description = "No valid token, or a sign-in older than this operation accepts. The latter carries "
            + "WWW-Authenticate: Bearer error=\"insufficient_user_authentication\" with max_age, the "
            + "longest age in seconds it accepts, which a new sign-in satisfies and a refresh does not.";
    }
}
