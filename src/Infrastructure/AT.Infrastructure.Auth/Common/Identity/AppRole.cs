using Microsoft.AspNetCore.Identity;

namespace AppTemplate.Infrastructure.Auth.Common.Identity;

public sealed class AppRole : IdentityRole<Guid>
{
    public AppRole()
    {
    }

    public AppRole(string roleName) : base(roleName)
    {
    }
}
