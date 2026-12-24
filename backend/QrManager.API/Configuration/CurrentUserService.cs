using System.Globalization;
using QrManager.Application.Common.Interfaces;

namespace QrManager.API.Configuration;

/// <summary>Identity from the verified token or API key only, never from the request body, query or headers.</summary>
public sealed class CurrentUserService(IHttpContextAccessor accessor) : ICurrentUserService
{
    public const string ApiKeyClaim = "api_key_id";

    public long? OrganizationId => Read("org_id");
    public long? UserId => Read("sub");
    public long? ApiKeyId => Read(ApiKeyClaim);

    private long? Read(string claim) => accessor.HttpContext?.User is { Identity.IsAuthenticated: true } user
        && long.TryParse(user.FindFirst(claim)?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? id : null;
}
