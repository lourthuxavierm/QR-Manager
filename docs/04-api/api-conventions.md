# API Conventions

## Suggested response shape

Success responses should use a consistent resource envelope where useful. Collection endpoints should support pagination.

Example validation error:

```json
{
  "type": "https://api.antonysoft.com/problems/validation",
  "title": "Validation failed",
  "status": 400,
  "detail": "One or more fields are invalid.",
  "traceId": "correlation-id",
  "errors": {
    "destinationUrl": ["A valid HTTPS or HTTP URL is required."]
  }
}
```

## HTTP behavior
- `200 OK`: successful read/update with response body.
- `201 Created`: resource created; include a location where appropriate.
- `204 No Content`: successful operation without response body.
- `400 Bad Request`: malformed or invalid input.
- `401 Unauthorized`: authentication missing or invalid.
- `403 Forbidden`: authenticated but not authorized.
- `404 Not Found`: resource absent or intentionally concealed by tenant policy.
- `409 Conflict`: state or uniqueness conflict.
- `429 Too Many Requests`: rate limit exceeded.
- `500 Internal Server Error`: unexpected failure; return a trace identifier, not stack details.

Use idempotency keys for operations where duplicate submissions could create duplicate business effects.
