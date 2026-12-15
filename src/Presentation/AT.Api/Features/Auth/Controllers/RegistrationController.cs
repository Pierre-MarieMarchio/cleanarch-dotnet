//#if (browserSessions)
using System.ComponentModel.DataAnnotations;
//#endif
using AppTemplate.Api.Common.Caching;
using AppTemplate.Api.Common.Controllers;
using AppTemplate.Api.Common.Errors;
using AppTemplate.Api.Common.Security;
//#if (browserSessions)
using AppTemplate.Api.Features.Auth.Composition;
//#endif
using AppTemplate.Api.Features.Auth.Contracts.Mapping;
using AppTemplate.Api.Features.Auth.Contracts.Requests;
using AppTemplate.Api.Features.Auth.Contracts.Responses;
using AppTemplate.Application.Auth.Features.Accounts.UseCases.Commands.Register;
using AppTemplate.Application.Auth.Features.Accounts.UseCases.Commands.ResendRegistrationCode;
using AppTemplate.Application.Auth.Features.Accounts.UseCases.Commands.VerifyRegistration;
using AppTemplate.Presentation.Core.Http.Errors;
using Mediator;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace AppTemplate.Api.Features.Auth.Controllers;

[Route("api/v{version:apiVersion}/auth")]
[Asp.Versioning.ApiVersion("1.0")]
public sealed class RegistrationController(
    ISender sender) : ApiControllerBase
{
    private const string _retiredCode = "auth.emailConfirmation.retired";

    /// <summary>
    /// Starts a registration and mails the address a code, or a notice when an account already holds
    /// it.
    /// </summary>
    [HttpPost("register")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitingExtensions.Authentication)]
    [NoStore]
    [ProducesResponseType(StatusCodes.Status202Accepted, Type = typeof(RegisterResponse))]
    [ProducesResponseType(StatusCodes.Status400BadRequest, Type = typeof(ValidationProblemDetails))]
    public async Task<ActionResult<RegisterResponse>> Register(
        [FromBody] RegisterRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var result = await sender.Send(new RegisterCommand(request.Email, request.Password), cancellationToken);

        return result.IsSuccess
            ? AcceptedOrProblem(result, RegisterResponse.Pending(result.Value))
            : result.Error!.ToActionResult(HttpContext);
    }

    /// <summary>
    /// Exchanges the code mailed to the address for the account, created then, and signs it in as
    /// <c>POST /auth/login</c> does.
    /// </summary>
    [HttpPost("register/verify")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitingExtensions.Authentication)]
    [NoStore]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(LoginResponse))]
    [ProducesResponseType(StatusCodes.Status400BadRequest, Type = typeof(ValidationProblemDetails))]
    [ProducesResponseType(StatusCodes.Status403Forbidden, Type = typeof(ProblemDetails))]
    [ProducesResponseType(StatusCodes.Status409Conflict, Type = typeof(ProblemDetails))]
    public async Task<ActionResult<LoginResponse>> VerifyRegistration(
        [FromBody] VerifyRegistrationRequest request,
        //#if (browserSessions)
        [FromHeader(Name = BrowserSession.ModeHeader), RegularExpression(BrowserSession.ModePattern)]
        string? refreshTokenMode,
        //#endif
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var command = new VerifyRegistrationCommand(request.RegistrationId, request.Code);
        var response = AuthResponseMapping.ToLoginResponse(await sender.Send(command, cancellationToken));
        //#if (browserSessions)

        response = BrowserSession.Deliver(HttpContext, refreshTokenMode, response);
        //#endif

        return OkOrProblem(response);
    }

    /// <summary>Mails a fresh code for a registration, within its limits; the answer never says whether.</summary>
    [HttpPost("register/resend")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitingExtensions.Authentication)]
    [ProducesResponseType(StatusCodes.Status202Accepted)]
    [ProducesResponseType(StatusCodes.Status400BadRequest, Type = typeof(ValidationProblemDetails))]
    public async Task<ActionResult> ResendRegistrationCode(
        [FromBody] ResendRegistrationCodeRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var result = await sender.Send(new ResendRegistrationCodeCommand(request.RegistrationId), cancellationToken);

        return result.IsSuccess ? Accepted() : result.Error!.ToActionResult(HttpContext);
    }

    /// <summary>Retired: an address is now proven by the code <c>POST /auth/register/verify</c> takes.</summary>
    [HttpPost("confirm-email")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitingExtensions.Authentication)]
    [ProducesResponseType(StatusCodes.Status410Gone, Type = typeof(ProblemDetails))]
    public ActionResult ConfirmEmail() => Retired();

    /// <summary>Retired: <c>POST /auth/register/resend</c> mails a fresh code.</summary>
    [HttpPost("resend-confirmation-email")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitingExtensions.Authentication)]
    [ProducesResponseType(StatusCodes.Status410Gone, Type = typeof(ProblemDetails))]
    public ActionResult ResendConfirmationEmail() => Retired();

    private ObjectResult Retired()
    {
        var problem = new ProblemDetails
        {
            Status = StatusCodes.Status410Gone,
            Title = "Gone",
            Detail = "Addresses are confirmed by the code POST /auth/register/verify takes.",
        };

        problem.Extensions["code"] = _retiredCode;
        ProblemDetailsNormaliser.Normalise(problem, HttpContext);

        var result = new ObjectResult(problem) { StatusCode = StatusCodes.Status410Gone };
        result.ContentTypes.Add("application/problem+json");

        return result;
    }
}
