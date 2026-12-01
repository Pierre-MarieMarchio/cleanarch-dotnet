using System.Buffers.Text;
using System.Text;
using System.Text.Json.Nodes;
using AppTemplate.Api.IntegrationTests.Infrastructure;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace AppTemplate.Api.IntegrationTests.Auth;

internal static class ResignedToken
{
    public static string From(string accessToken, Action<JsonObject> edit)
    {
        var payload = JsonNode.Parse(Base64Url.DecodeFromChars(accessToken.Split('.')[1]))!.AsObject();

        edit(payload);

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(ApiFactory.SigningKey));

        return new JsonWebTokenHandler().CreateToken(
            payload.ToJsonString(),
            new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
    }
}
