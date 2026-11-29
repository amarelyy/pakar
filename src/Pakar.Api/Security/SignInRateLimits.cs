using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace Pakar.Api.Security;

/// <summary>
/// Limits repeated sign-in, registration and password attempts. Counted per client address (the web server in front
/// of the API passes it on) and, for password changes, per signed-in account. Limits per minute are configurable
/// under <c>RateLimits</c>; many people can share one campus address, so the defaults leave room for that.
/// </summary>
public static class SignInRateLimits
{
    public const string Login = "login";
    public const string Register = "register";
    public const string Password = "password";
    public const string RejectedMessage = "Too many attempts. Please wait a minute and try again.";

    public static IServiceCollection AddSignInRateLimits(this IServiceCollection services, IConfiguration configuration)
    {
        var login = configuration.GetValue("RateLimits:LoginPerMinute", 20);
        var register = configuration.GetValue("RateLimits:RegisterPerMinute", 10);
        var password = configuration.GetValue("RateLimits:PasswordPerMinute", 5);

        return services.AddRateLimiter(options =>
        {
            options.AddPolicy(Login, context => PerMinute(ClientAddress(context), login));
            options.AddPolicy(Register, context => PerMinute(ClientAddress(context), register));
            options.AddPolicy(Password, context => PerMinute(
                context.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? ClientAddress(context), password));
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            // Plain text, so the web app shows the sentence as it is.
            options.OnRejected = async (rejected, ct) =>
            {
                rejected.HttpContext.Response.ContentType = "text/plain; charset=utf-8";
                await rejected.HttpContext.Response.WriteAsync(RejectedMessage, ct);
            };
        });
    }

    private static string ClientAddress(HttpContext context) =>
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown";

    private static RateLimitPartition<string> PerMinute(string key, int limit) =>
        RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = Math.Max(1, limit),
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        });
}
