using System.Globalization;
using System.Reflection;
using Microsoft.AspNetCore.Identity;

namespace AppTemplate.Api.IntegrationTests.Auth;

internal static class AuthenticatorCodes
{
    private static readonly MethodInfo _fromBase32 = typeof(IdentityOptions).Assembly
        .GetType("Microsoft.AspNetCore.Identity.Base32", throwOnError: true)!
        .GetMethod("FromBase32", BindingFlags.Public | BindingFlags.Static)!;

    private static readonly MethodInfo _computeTotp = typeof(IdentityOptions).Assembly
        .GetType("Microsoft.AspNetCore.Identity.Rfc6238AuthenticationService", throwOnError: true)!
        .GetMethod("ComputeTotp", BindingFlags.NonPublic | BindingFlags.Static)!;

    private const int _timestepsIdentityAcceptsOnEitherSide = 2;

    public static string CurrentCodeFor(string base32SharedKey) => CodeAt(base32SharedKey, CurrentTimestep());

    public static string PreviousCodeFor(string base32SharedKey) => CodeAt(base32SharedKey, CurrentTimestep() - 1);

    public static string NextCodeFor(string base32SharedKey) => CodeAt(base32SharedKey, CurrentTimestep() + 1);

    public static string WrongCodeFor(string base32SharedKey)
    {
        ulong now = CurrentTimestep();
        var accepted = Enumerable.Range(-_timestepsIdentityAcceptsOnEitherSide, (2 * _timestepsIdentityAcceptsOnEitherSide) + 1)
            .Select(offset => CodeAt(base32SharedKey, (ulong)((long)now + offset)))
            .ToHashSet();

        return Enumerable.Range(0, accepted.Count + 1)
            .Select(candidate => candidate.ToString("D6", CultureInfo.InvariantCulture))
            .First(candidate => !accepted.Contains(candidate));
    }

    private static ulong CurrentTimestep() => (ulong)(DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30);

    private static string CodeAt(string base32SharedKey, ulong timestep)
    {
        byte[] key = (byte[])_fromBase32.Invoke(null, [base32SharedKey])!;
        int code = (int)_computeTotp.Invoke(null, [key, timestep, null])!;

        return code.ToString("D6", CultureInfo.InvariantCulture);
    }
}
