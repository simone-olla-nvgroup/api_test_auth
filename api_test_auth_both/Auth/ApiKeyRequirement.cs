using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authorization;

namespace api_test_auth_both.Auth;

public sealed class ApiKeyRequirement : IAuthorizationRequirement;

public sealed class ApiKeyRequirementHandler : AuthorizationHandler<ApiKeyRequirement>
{
    public const string HeaderName = "X-Api-Key";

    private readonly IHttpContextAccessor _http;
    private readonly string _key;

    public ApiKeyRequirementHandler(IHttpContextAccessor http, IConfiguration cfg)
    {
        _http = http;
        _key = cfg["ApiKey"] ?? throw new InvalidOperationException("ApiKey not configured.");
    }

    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context, ApiKeyRequirement requirement)
    {
        var req = _http.HttpContext?.Request;
        if (req is not null
            && req.Headers.TryGetValue(HeaderName, out var provided)
            && !string.IsNullOrWhiteSpace(provided)
            && CryptographicOperations.FixedTimeEquals(
                   Encoding.UTF8.GetBytes(provided.ToString()),
                   Encoding.UTF8.GetBytes(_key)))
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}
