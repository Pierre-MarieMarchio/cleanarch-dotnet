using System.Reflection;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Controllers;

namespace AppTemplate.Api.IntegrationTests.Infrastructure;

internal sealed class ProbeControllerFeature : IApplicationFeatureProvider<ControllerFeature>
{
    public void PopulateFeature(IEnumerable<ApplicationPart> parts, ControllerFeature feature)
    {
        ArgumentNullException.ThrowIfNull(feature);

        feature.Controllers.Add(typeof(ProbesController).GetTypeInfo());
    }
}
