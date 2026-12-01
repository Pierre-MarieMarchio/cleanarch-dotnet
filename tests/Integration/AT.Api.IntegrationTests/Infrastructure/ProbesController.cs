using AppTemplate.Api.Common.Controllers;
using AppTemplate.Application.Core.Common.Concurrency;
using AppTemplate.Application.Core.Common.Results;
using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace AppTemplate.Api.IntegrationTests.Infrastructure;

[Route("api/v{version:apiVersion}/probes")]
[ApiVersion("1.0")]
[AllowAnonymous]
public sealed class ProbesController : ApiControllerBase
{
    public const string Route = "/api/v1/probes";

    public const string NotFoundCode = "probe.notFound";

    public static readonly Guid KnownId = new("33333333-3333-3333-3333-333333333333");

    private static readonly Versioned<ProbeBody> _known = new(new ProbeBody("Known"), Version: 1);

    [HttpGet]
    public ActionResult<ProbeBody[]> GetAll() => OkOrProblem(Result.Success(new[] { _known.Value }));

    [HttpGet("{probeId:guid}", Name = nameof(GetProbe))]
    public ActionResult<ProbeBody> GetProbe(Guid probeId) => OkOrProblem(Find(probeId));

    [HttpPost]
    public ActionResult<ProbeBody> Create([FromBody] ProbeBody body) =>
        CreatedOrProblem(Result.Success(new Versioned<ProbeBody>(body, Version: 1)), nameof(GetProbe), _ => new { probeId = KnownId });

    [HttpPut("{probeId:guid}")]
    public ActionResult<ProbeBody> Update(Guid probeId, [FromBody] ProbeBody body) =>
        UpdatedOrProblem(Find(probeId).Map(known => new Versioned<ProbeBody>(body, known.Version + 1)));

    [HttpDelete("{probeId:guid}")]
    public ActionResult Delete(Guid probeId) => NoContentOrProblem(Find(probeId));

    private static Result<Versioned<ProbeBody>> Find(Guid probeId) =>
        probeId == KnownId
            ? Result.Success(_known)
            : Result.Failure<Versioned<ProbeBody>>(Error.NotFound(NotFoundCode, "No probe has this id."));
}
