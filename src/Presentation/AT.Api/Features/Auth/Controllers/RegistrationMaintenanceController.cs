using AppTemplate.Api.Common.Controllers;
using AppTemplate.Api.Features.Maintenance.Contracts.Mapping;
using AppTemplate.Api.Features.Maintenance.Contracts.Responses;
using AppTemplate.Application.Auth.Features.Accounts.UseCases.Commands.PurgeExpiredPendingRegistrations;
using AppTemplate.Application.Auth.Features.Accounts.UseCases.Commands.PurgeUnconfirmedAccounts;
using AppTemplate.Presentation.Core.Common.Security;
using Mediator;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AppTemplate.Api.Features.Auth.Controllers;

[Route("api/v{version:apiVersion}/maintenance")]
[Asp.Versioning.ApiVersion("1.0")]
[Tags("Maintenance")]
[Authorize(Policy = AuthorizationPolicies.Administrator)]
[ProducesResponseType(StatusCodes.Status401Unauthorized, Type = typeof(ProblemDetails))]
[ProducesResponseType(StatusCodes.Status403Forbidden, Type = typeof(ProblemDetails))]
public sealed class RegistrationMaintenanceController(
    ISender sender) : ApiControllerBase
{
    /// <summary>
    /// Deletes every pending registration past its lifetime whose last code is more than a day old, the
    /// window over which an address's codes are counted.
    /// </summary>
    [HttpDelete("pending-registrations/expired")]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(PurgeResponse))]
    public async Task<ActionResult<PurgeResponse>> PurgeExpiredPendingRegistrations(CancellationToken cancellationToken) =>
        OkOrProblem(
            MaintenanceResponseMapping.ToPurgeResponse(
                await sender.Send(new PurgeExpiredPendingRegistrationsCommand(), cancellationToken)));

    /// <summary>
    /// Deletes every account whose address was never confirmed and that has no external sign-in, as an
    /// administrator's deletion does.
    /// </summary>
    [HttpDelete("accounts/unconfirmed")]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(PurgeResponse))]
    public async Task<ActionResult<PurgeResponse>> PurgeUnconfirmedAccounts(CancellationToken cancellationToken) =>
        OkOrProblem(
            MaintenanceResponseMapping.ToPurgeResponse(
                await sender.Send(new PurgeUnconfirmedAccountsCommand(), cancellationToken)));
}
