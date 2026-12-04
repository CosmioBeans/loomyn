using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace Hub.Server.Accounts;

/// <summary>The policies endpoints use; anything else needs a signed-in person (the fallback policy).</summary>
public static class Policies
{
    /// <summary>Seeing the home and controlling the light: open, unless <c>Hub:SignInForLightControl</c> is on.</summary>
    public const string LightControl = "light-control";

    public static bool LightControlNeedsSignIn(IConfiguration config) => config.GetValue("Hub:SignInForLightControl", false);
}

/// <summary>
/// The session cookie. Over HTTPS it's <c>__Host-loomyn-session</c> with <c>Secure</c>; over plain
/// HTTP, where a browser can't keep a Secure cookie, <c>loomyn-session</c>. Always HttpOnly,
/// SameSite=Strict, Path=/, and renewed for 90 days when the session's use is recorded.
/// </summary>
internal static class SessionCookie
{
    public const string Name = "loomyn-session";
    public const string SecureName = "__Host-loomyn-session";

    public static string? Read(HttpRequest request) =>
        request.IsHttps && request.Cookies[SecureName] is { Length: > 0 } secure ? secure : request.Cookies[Name];

    public static void Write(HttpResponse response, string token) =>
        response.Cookies.Append(NameFor(response), token, Options(response, SessionStore.Unused));

    public static void Clear(HttpResponse response) => response.Cookies.Delete(NameFor(response), Options(response, null));

    private static string NameFor(HttpResponse response) => response.HttpContext.Request.IsHttps ? SecureName : Name;

    private static CookieOptions Options(HttpResponse response, TimeSpan? maxAge) => new()
    {
        HttpOnly = true,
        SameSite = SameSiteMode.Strict,
        Path = "/",
        Secure = response.HttpContext.Request.IsHttps,
        MaxAge = maxAge,
        IsEssential = true,
    };
}

/// <summary>
/// Signs a request in from its session cookie. A cookie for a session that has ended is cleared. A
/// request that needs a person and has none gets a 401 problem, not a redirect.
/// </summary>
public sealed class SessionAuthentication(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    SessionStore sessions,
    AccountStore accounts) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "loomyn-session";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (SessionCookie.Read(Request) is not { Length: > 0 } token) return Task.FromResult(AuthenticateResult.NoResult());
        if (sessions.Find(token, out var touched) is not { } session)
        {
            SessionCookie.Clear(Response);
            return Task.FromResult(AuthenticateResult.NoResult());
        }
        if (accounts.Current.Find(session.AccountId) is not { } account)
        {
            // The account was removed (or accounts.json deleted to start over).
            sessions.Remove(session.Id);
            SessionCookie.Clear(Response);
            return Task.FromResult(AuthenticateResult.NoResult());
        }
        if (touched) SessionCookie.Write(Response, token);

        var identity = new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, account.Id),
                new Claim(ClaimTypes.Name, account.Name),
                new Claim(AccountManager.SessionClaim, session.Id),
            ], SchemeName);
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName)));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties) =>
        TypedResults.Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Sign in to do this.").ExecuteAsync(Context);

    protected override Task HandleForbiddenAsync(AuthenticationProperties properties) =>
        TypedResults.Problem(statusCode: StatusCodes.Status403Forbidden, title: "Your account can't do this.").ExecuteAsync(Context);
}
