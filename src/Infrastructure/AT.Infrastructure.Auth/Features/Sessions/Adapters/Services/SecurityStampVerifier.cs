using System.Buffers;
using System.Buffers.Text;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using AppTemplate.Infrastructure.Auth.Features.Accounts.Rows.Models;
using Microsoft.AspNetCore.Identity;

namespace AppTemplate.Infrastructure.Auth.Features.Sessions.Adapters.Services;

internal sealed class SecurityStampVerifier(UserManager<AppUser> userManager)
{
    public const string FingerprintClaimType = "stamp_fingerprint";

    public const string StampClaimType = "AspNet.Identity.SecurityStamp";

    public static string FingerprintOf(string stamp) => Base64Url.EncodeToString(Hash(stamp));

    public static bool Matches(string? fingerprint, string stamp)
    {
        Span<byte> presented = stackalloc byte[SHA256.HashSizeInBytes];

        return Base64Url.DecodeFromChars(fingerprint, presented, out _, out int length) == OperationStatus.Done
            && length == presented.Length
            && CryptographicOperations.FixedTimeEquals(presented, Hash(stamp));
    }

    public async Task<bool> IsCurrentAsync(ClaimsPrincipal principal)
    {
        var user = await userManager.GetUserAsync(principal);
        if (user is null)
        {
            return false;
        }

        string? stamp = await userManager.GetSecurityStampAsync(user);

        return stamp is not null && Matches(principal.FindFirstValue(FingerprintClaimType), stamp);
    }

    private static byte[] Hash(string stamp) => SHA256.HashData(Encoding.UTF8.GetBytes(stamp));
}
