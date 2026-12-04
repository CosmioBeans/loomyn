using System.Globalization;
using Hub.Core.Accounts;
using Hub.Server.Accounts;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Hub.Server.Api;

public sealed record SetupBody(string? Code, string? Name, string? Password);

public sealed record SignInBody(string? Name, string? Password);

public sealed record ResetCodeBody(string? Name);

public sealed record ResetBody(string? Name, string? Code, string? Password);

public sealed record PasswordChangeBody(string? CurrentPassword, string? Password);

public sealed record NewAccountBody(string? Name, string? Password);

public sealed record AccountView(string Id, string Name, DateTimeOffset Created, DateTimeOffset? PasswordChanged)
{
    public static AccountView Of(Account a)
    {
        ArgumentNullException.ThrowIfNull(a);
        return new(a.Id, a.Name, a.Created, a.PasswordChanged);
    }
}

public sealed record SessionView(string Id, string AccountId, string AccountName, string Device, DateTimeOffset Created,
    DateTimeOffset LastUsed, bool Current);

/// <summary>
/// Whether this browser is signed in, and what the dashboard needs before it is: whether the hub still
/// needs its first account, and whether the light can be controlled without signing in.
/// </summary>
public sealed record SessionInfo(bool SignedIn, bool SetupNeeded, bool LightControlOpen, AccountView? Account, string? SessionId);

/// <summary>
/// Accounts and sign-in (decision 0015). Open: the session (who am I, sign in, sign out), the first
/// account with the setup code, and reset codes. Signed in: your password, people, and sessions.
/// </summary>
public static class AccountEndpoints
{
    public static IEndpointRouteBuilder MapAccountApi(this IEndpointRouteBuilder app)
    {
        var session = app.MapGroup("/api/session").AllowAnonymous();

        session.MapGet("/", (HttpContext http, AccountManager manager, IConfiguration config) => Info(http, manager, config));

        // Sign in: { "name": "Alex", "password": "..." }
        session.MapPost("/", async (SignInBody body, HttpContext http, AccountManager manager, IConfiguration config, CancellationToken ct) =>
            Answer(await manager.SignInAsync(body.Name, body.Password, Client.Of(http), ct), http, config));

        // Sign out this browser; also clears a cookie that no longer works.
        session.MapDelete("/", (HttpContext http, AccountManager manager) =>
        {
            manager.SignOut(http.User);
            SessionCookie.Clear(http.Response);
            return TypedResults.NoContent();
        });

        // The first account: { "code": "4827-1953-0644", "name": "Alex", "password": "..." }, the code from the hub's log.
        app.MapPost("/api/setup", async (SetupBody body, HttpContext http, AccountManager manager, IConfiguration config, CancellationToken ct) =>
            Answer(await manager.SetUpAsync(body.Code, body.Name, body.Password, Client.Of(http), ct), http, config, created: true))
            .AllowAnonymous();

        // Forgot password: { "name": "Alex" } writes a reset code to the hub's log; then
        // { "name": "Alex", "code": "...", "password": "..." } to /complete sets the new one.
        var reset = app.MapGroup("/api/password-reset").AllowAnonymous();
        reset.MapPost("/", (ResetCodeBody body, HttpContext http, AccountManager manager) =>
            manager.AskForResetCode(body.Name, Client.Of(http)) is { } throttled
                ? (IResult)TooMany(http, throttled)
                : TypedResults.Accepted((string?)null, new { detail = "If that account exists, a reset code is in the hub's log now. It works for 15 minutes." }));
        reset.MapPost("/complete", async (ResetBody body, HttpContext http, AccountManager manager, IConfiguration config, CancellationToken ct) =>
            Answer(await manager.ResetAsync(body.Name, body.Code, body.Password, Client.Of(http), ct), http, config));

        // ---- Signed in ----

        // Your own password: { "currentPassword": "...", "password": "..." }. Your other sessions are signed out.
        app.MapPut("/api/account/password", async (PasswordChangeBody body, HttpContext http, AccountManager manager, IConfiguration config,
            CancellationToken ct) =>
        {
            if (manager.Me(http.User) is not var (me, current)) return Unauthorized();
            return Answer(await manager.ChangePasswordAsync(me, current, body.CurrentPassword, body.Password, Client.Of(http), ct),
                http, config);
        });

        var accounts = app.MapGroup("/api/accounts");
        accounts.MapGet("/", (AccountStore store) => store.Current.Accounts.Select(AccountView.Of));
        accounts.MapPost("/", async (NewAccountBody body, HttpContext http, AccountManager manager, CancellationToken ct) =>
        {
            if (manager.Me(http.User) is not var (me, _)) return Unauthorized();
            return From(await manager.AddAsync(me, body.Name, body.Password, ct),
                added => TypedResults.Created($"/api/accounts/{added.Account.Id}", AccountView.Of(added.Account)));
        });
        accounts.MapDelete("/{id}", async (string id, HttpContext http, AccountManager manager, CancellationToken ct) =>
        {
            if (manager.Me(http.User) is not var (me, _)) return Unauthorized();
            var result = await manager.RemoveAsync(me, id, ct);
            if (result is AccountsChanged && string.Equals(id, me.Id, StringComparison.OrdinalIgnoreCase)) SessionCookie.Clear(http.Response);
            return From(result, _ => TypedResults.NoContent());
        });

        var sessions = app.MapGroup("/api/sessions");
        sessions.MapGet("/", (HttpContext http, AccountManager manager, SessionStore store, AccountStore people) =>
        {
            var currentId = manager.Me(http.User)?.Session.Id;
            return store.All().Select(s => new SessionView(s.Id, s.AccountId, people.Current.Find(s.AccountId)?.Name ?? s.AccountId,
                s.Device, s.Created, s.LastUsed, s.Id == currentId));
        });
        sessions.MapDelete("/{id}", (string id, HttpContext http, AccountManager manager) =>
        {
            if (manager.Me(http.User) is not var (me, current)) return Unauthorized();
            if (manager.EndSession(me, id) is null) return ApiResults.NotFound("session", id);
            if (id == current.Id) SessionCookie.Clear(http.Response);
            return TypedResults.NoContent();
        });

        return app;
    }

    private static SessionInfo Info(HttpContext http, AccountManager manager, IConfiguration config)
    {
        var open = !Policies.LightControlNeedsSignIn(config);
        return manager.Me(http.User) is var (account, session)
            ? new SessionInfo(true, false, open, AccountView.Of(account), session.Id)
            : new SessionInfo(false, manager.SetupNeeded, open, null, null);
    }

    private static IResult Answer(SignInResult result, HttpContext http, IConfiguration config, bool created = false)
    {
        switch (result)
        {
            case SignedIn signedIn:
                SessionCookie.Write(http.Response, signedIn.Token);
                var info = new SessionInfo(true, false, !Policies.LightControlNeedsSignIn(config), AccountView.Of(signedIn.Account), signedIn.Session.Id);
                return created ? TypedResults.Created("/api/session", info) : TypedResults.Ok(info);
            case PasswordUpdated:
                return TypedResults.NoContent();
            case SignInRefused refused:
                return TypedResults.ValidationProblem(new Dictionary<string, string[]> { [refused.Field] = [refused.Message] });
            case SignInDenied denied:
                return TypedResults.Problem(statusCode: StatusCodes.Status401Unauthorized, title: denied.Message);
            case SignInConflict conflict:
                return TypedResults.Problem(statusCode: StatusCodes.Status409Conflict, title: conflict.Message);
            case SignInThrottled throttled:
                return TooMany(http, throttled);
            default:
                throw new InvalidOperationException($"Unexpected sign-in result {result.GetType().Name}.");
        }
    }

    private static IResult From(AccountEdit result, Func<AccountsChanged, IResult> ok) => result switch
    {
        AccountsChanged changed => ok(changed),
        AccountRefused refused => TypedResults.ValidationProblem(new Dictionary<string, string[]> { [refused.Field] = [refused.Message] }),
        AccountConflict conflict => TypedResults.Problem(statusCode: StatusCodes.Status409Conflict, title: conflict.Message),
        AccountMissing missing => ApiResults.NotFound("account", missing.Id),
        _ => throw new InvalidOperationException($"Unexpected account edit {result.GetType().Name}."),
    };

    private static ProblemHttpResult TooMany(HttpContext http, SignInThrottled throttled)
    {
        var seconds = Math.Max(1, (int)Math.Ceiling(throttled.RetryAfter.TotalSeconds));
        http.Response.Headers.RetryAfter = seconds.ToString(CultureInfo.InvariantCulture);
        return TypedResults.Problem(statusCode: StatusCodes.Status429TooManyRequests, title: "Too many tries.",
            detail: seconds < 120
                ? $"Try again in {seconds.ToString(CultureInfo.InvariantCulture)} seconds."
                : $"Try again in {((seconds + 59) / 60).ToString(CultureInfo.InvariantCulture)} minutes.",
            extensions: new Dictionary<string, object?> { ["retryAfter"] = seconds });
    }

    // A signed-in request whose session ended a moment ago.
    private static ProblemHttpResult Unauthorized() =>
        TypedResults.Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Sign in to do this.");
}
