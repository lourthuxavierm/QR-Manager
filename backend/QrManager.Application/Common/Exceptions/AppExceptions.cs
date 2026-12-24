namespace QrManager.Application.Common.Exceptions;

/// <summary>A request the caller can fix (400).</summary>
public class AppException(string message) : Exception(message);

/// <summary>404. Also used for another organization's record, so its existence is not revealed.</summary>
public sealed class NotFoundException(string message) : AppException(message);

/// <summary>403 with a message for the user.</summary>
public sealed class ForbiddenException(string message) : AppException(message);

/// <summary>409: a duplicate, or a record another request changed first.</summary>
public sealed class ConflictException(string message) : AppException(message);

/// <summary>401: wrong or expired credentials.</summary>
public sealed class SignInException(string message) : AppException(message);

/// <summary>403 with code PLAN_LIMIT: the organization's plan does not include the feature or its limit is reached.</summary>
public sealed class PlanLimitException(string feature, string message) : AppException(message)
{
    public string Feature { get; } = feature;
}
