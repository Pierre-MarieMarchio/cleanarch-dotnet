using Microsoft.AspNetCore.Http;

namespace AppTemplate.Presentation.Core.Http.Security;

public delegate string? ResponseContentSecurityPolicy(HttpContext context);
