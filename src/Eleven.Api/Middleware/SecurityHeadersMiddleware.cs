namespace Eleven.Api.Middleware;

/// <summary>
/// Sets baseline HTTP security response headers:
/// - X-Content-Type-Options: nosniff (prevents MIME-type sniffing)
/// - X-Frame-Options: DENY (clickjacking protection)
/// - Referrer-Policy: no-referrer (prevents referrer leakage)
/// - Permissions-Policy: camera=(), microphone=(), geolocation=() (disables sensitive device features)
/// </summary>
public class SecurityHeadersMiddleware
{
    private readonly RequestDelegate _next;

    public SecurityHeadersMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        context.Response.OnStarting(() =>
        {
            var headers = context.Response.Headers;
            headers["X-Content-Type-Options"] = "nosniff";
            headers["X-Frame-Options"] = "DENY";
            headers["Referrer-Policy"] = "no-referrer";
            headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
            return Task.CompletedTask;
        });

        await _next(context);
    }
}
