using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Hub.Server.Accounts;
using Hub.Server.Api;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Mvc.Testing.Handlers;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Serilog.Core;

namespace Hub.Server.Tests;

/// <summary>
/// Sign-in end to end (decision 0015), on a hub that starts with no accounts and no lamps. Each
/// browser is an HttpClient with its own cookies.
/// </summary>
[Collection("hub")]
public sealed class AccountApiTests : IAsyncDisposable
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private const string Password = "a password of my own";

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "hub-tests", Guid.NewGuid().ToString("N"));
    private readonly LogCapture _log = new();
    private readonly TestClock _clock = new();
    private readonly List<HttpClient> _clients = [];
    private WebApplicationFactory<Program> _factory;

    public AccountApiTests() => _factory = Start();

    private string StateDir => Path.Combine(_dir, "state");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private WebApplicationFactory<Program> Start() =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(host =>
        {
            host.UseSetting("Hub:StateDirectory", StateDir);
            host.UseSetting("Hub:BulbConfigPath", "");
            host.UseSetting("Hub:LogFiles", "false");
            host.UseSetting("Hub:AllowedHosts", "hub.example.com; *.home.example");
            host.ConfigureTestServices(services =>
            {
                services.AddSingleton<ILogEventSink>(_log);
                services.AddSingleton<TimeProvider>(_clock);
            });
        });

    public async ValueTask DisposeAsync()
    {
        foreach (var client in _clients) client.Dispose();
        await _factory.DisposeAsync();
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    // A browser: its own cookies, kept across requests (and across a restart, given the same jar).
    private HttpClient Browser(CookieContainer? cookies = null)
    {
        var client = _factory.CreateDefaultClient(new CookieContainerHandler(cookies ?? new CookieContainer()));
        _clients.Add(client);
        return client;
    }

    private static Task<HttpResponseMessage> Send(HttpClient client, HttpMethod method, string path, object? body = null) =>
        client.SendAsync(new HttpRequestMessage(method, path) { Content = body is null ? null : JsonContent.Create(body, options: Json) }, Ct);

    private static async Task<SessionInfo> Session(HttpClient client) =>
        (await client.GetFromJsonAsync<SessionInfo>("/api/session", Json, Ct))!;

    private static async Task<JsonElement> Problem(HttpResponseMessage response, HttpStatusCode expected)
    {
        Assert.Equal(expected, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }

    private static async Task<string> RefusedField(HttpResponseMessage response) =>
        Assert.Single((await Problem(response, HttpStatusCode.BadRequest)).GetProperty("errors").EnumerateObject()).Name;

    private string SetupCode => _log.Last("No account yet", "Code") ?? throw new InvalidOperationException("No setup code was logged.");

    // The first account, "Alex", signed in on a new browser.
    private async Task<HttpClient> SetUp(string name = "Alex")
    {
        var browser = Browser();
        var response = await Send(browser, HttpMethod.Post, "/api/setup", new { code = SetupCode, name, password = Password });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return browser;
    }

    private async Task<HttpClient> SignIn(string name, string password)
    {
        var browser = Browser();
        Assert.Equal(HttpStatusCode.OK, (await Send(browser, HttpMethod.Post, "/api/session", new { name, password })).StatusCode);
        return browser;
    }

    // ---------------------------------------------------------------- first run

    [Fact]
    public async Task A_new_hub_needs_the_setup_code_from_its_log_for_the_first_account()
    {
        var browser = Browser();
        var before = await Session(browser);
        Assert.Equal((false, true, true), (before.SignedIn, before.SetupNeeded, before.LightControlOpen));
        Assert.Matches(@"^\d{4}-\d{4}-\d{4}$", SetupCode);

        Assert.Equal("code", await RefusedField(await Send(browser, HttpMethod.Post, "/api/setup",
            new { code = "0000-0000-0000", name = "Alex", password = Password })));
        Assert.Equal("password", await RefusedField(await Send(browser, HttpMethod.Post, "/api/setup",
            new { code = SetupCode, name = "Alex", password = "" })));

        // Typed without dashes is fine.
        var created = await Send(browser, HttpMethod.Post, "/api/setup",
            new { code = SetupCode.Replace("-", "", StringComparison.Ordinal), name = " Alex ", password = Password });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var cookie = Assert.Single(created.Headers.GetValues("Set-Cookie"));
        Assert.StartsWith("loomyn-session=", cookie, StringComparison.Ordinal);
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("path=/", cookie, StringComparison.OrdinalIgnoreCase);

        var after = await Session(browser);
        Assert.Equal((true, false, "Alex"), (after.SignedIn, after.SetupNeeded, after.Account?.Name));

        // Once there's an account, the code is used up.
        await Problem(await Send(Browser(), HttpMethod.Post, "/api/setup", new { code = SetupCode, name = "Sam", password = Password }),
            HttpStatusCode.Conflict);

        // Only hashes on disk, and neither the password nor the session token in the log.
        var token = cookie.Split(';')[0]["loomyn-session=".Length..];
        var files = string.Concat(Directory.GetFiles(StateDir, "*.json").Select(File.ReadAllText));
        Assert.DoesNotContain(Password, files, StringComparison.Ordinal);
        Assert.DoesNotContain(token, files, StringComparison.Ordinal);
        Assert.DoesNotContain(Password, _log.All(), StringComparison.Ordinal);
        Assert.DoesNotContain(token, _log.All(), StringComparison.Ordinal);
        Assert.Contains("pbkdf2-sha256", File.ReadAllText(Path.Combine(StateDir, "accounts.json")), StringComparison.Ordinal);
    }

    // ---------------------------------------------------------------- what needs a sign-in

    [Fact]
    public void Exactly_these_endpoints_are_open_without_signing_in()
    {
        var open = _factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(e => e.Metadata.GetMetadata<IAllowAnonymous>() is not null
                || e.Metadata.GetOrderedMetadata<IAuthorizeData>().Any(a => a.Policy == Policies.LightControl))
            .Select(e => $"{string.Join('|', e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? ["*"])} {e.RoutePattern.RawText}")
            .Order(StringComparer.Ordinal);

        Assert.Equal(
            [
                "* /api/{**path}",
                "* /healthz",
                "DELETE /api/session/",
                "GET /api/events",
                "GET /api/home",
                "GET /api/lamps/",
                "GET /api/lamps/{id}",
                "GET /api/session/",
                "GET|HEAD {*path:nonfile}",
                "POST /api/lamps/command",
                "POST /api/lamps/{id}/command",
                "POST /api/lamps/{id}/identify",
                "POST /api/password-reset/",
                "POST /api/password-reset/complete",
                "POST /api/scenes/{id}/activate",
                "POST /api/session/",
                "POST /api/setup",
            ],
            open);
    }

    [Fact]
    public async Task Changes_need_a_signed_in_person_and_light_control_can_too()
    {
        await SetUp();
        var stranger = Browser();

        var refused = await Problem(await Send(stranger, HttpMethod.Post, "/api/rooms", new { name = "Office" }), HttpStatusCode.Unauthorized);
        Assert.Equal("Sign in to do this.", refused.GetProperty("title").GetString());
        await Problem(await Send(stranger, HttpMethod.Get, "/api/devices"), HttpStatusCode.Unauthorized);
        await Problem(await Send(stranger, HttpMethod.Get, "/api/accounts"), HttpStatusCode.Unauthorized);
        Assert.Equal(HttpStatusCode.OK, (await Send(stranger, HttpMethod.Get, "/api/home")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Send(stranger, HttpMethod.Get, "/api/lamps")).StatusCode);
        await Problem(await Send(stranger, HttpMethod.Post, "/api/lamps/lamp-z/identify"), HttpStatusCode.NotFound);

        // The setting "Ask for sign-in for light control too".
        _factory.Services.GetRequiredService<IConfiguration>()["Hub:SignInForLightControl"] = "true";
        Assert.False((await Session(stranger)).LightControlOpen);
        await Problem(await Send(stranger, HttpMethod.Get, "/api/home"), HttpStatusCode.Unauthorized);
        await Problem(await Send(stranger, HttpMethod.Post, "/api/lamps/command", new { all = true, command = new { power = false } }),
            HttpStatusCode.Unauthorized);
        Assert.Equal(HttpStatusCode.OK, (await Send(await SignIn("alex", Password), HttpMethod.Get, "/api/home")).StatusCode);
    }

    // ---------------------------------------------------------------- signing in and out

    [Fact]
    public async Task Signing_in_and_out()
    {
        var alex = await SetUp();
        Assert.Equal(HttpStatusCode.NoContent, (await Send(alex, HttpMethod.Delete, "/api/session")).StatusCode);
        Assert.False((await Session(alex)).SignedIn);
        await Problem(await Send(alex, HttpMethod.Post, "/api/rooms", new { name = "Office" }), HttpStatusCode.Unauthorized);

        var wrong = await Problem(await Send(alex, HttpMethod.Post, "/api/session", new { name = "Alex", password = "nope" }),
            HttpStatusCode.Unauthorized);
        Assert.Equal("That name and password don't match an account.", wrong.GetProperty("title").GetString());
        await Problem(await Send(alex, HttpMethod.Post, "/api/session", new { name = "Nobody", password = Password }), HttpStatusCode.Unauthorized);

        // Names ignore case and spaces around them; passwords don't.
        var back = await SignIn(" ALEX ", Password);
        Assert.Equal(HttpStatusCode.Created, (await Send(back, HttpMethod.Post, "/api/rooms", new { name = "Office" })).StatusCode);
        await Problem(await Send(Browser(), HttpMethod.Post, "/api/session", new { name = "Alex", password = Password.ToUpperInvariant() }),
            HttpStatusCode.Unauthorized);

        Assert.Contains(_log.Events, e => e.MessageTemplate.Text.StartsWith("Sign-in from {Address} failed", StringComparison.Ordinal));
        Assert.DoesNotContain("Nobody", _log.All(), StringComparison.Ordinal);   // a mistyped password could be in the name
    }

    [Fact]
    public async Task A_session_survives_a_restart()
    {
        var cookies = new CookieContainer();
        var browser = Browser(cookies);
        await Send(browser, HttpMethod.Post, "/api/setup", new { code = SetupCode, name = "Alex", password = Password });

        foreach (var client in _clients) client.Dispose();
        _clients.Clear();
        await _factory.DisposeAsync();
        _factory = Start();

        Assert.True((await Session(Browser(cookies))).SignedIn);
        Assert.DoesNotContain("No account yet", _log.All()[_log.All().LastIndexOf("Accounts loaded", StringComparison.Ordinal)..],
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_session_ends_after_90_days_unused_and_is_renewed_while_used()
    {
        var alex = await SetUp();
        _clock.Advance(TimeSpan.FromDays(60));
        var renewed = await Send(alex, HttpMethod.Get, "/api/session");
        Assert.Contains(renewed.Headers.GetValues("Set-Cookie"), c => c.StartsWith("loomyn-session=", StringComparison.Ordinal));

        _clock.Advance(TimeSpan.FromDays(89));
        Assert.True((await Session(alex)).SignedIn);
        _clock.Advance(TimeSpan.FromDays(91));
        Assert.False((await Session(alex)).SignedIn);
    }

    [Fact]
    public async Task Failed_sign_ins_slow_down_and_then_let_up()
    {
        await SetUp();
        var guesser = Browser();
        for (var i = 0; i < SignInThrottle.Burst; i++)
            await Problem(await Send(guesser, HttpMethod.Post, "/api/session", new { name = "Alex", password = $"guess {i}" }),
                HttpStatusCode.Unauthorized);

        var slowed = await Send(guesser, HttpMethod.Post, "/api/session", new { name = "Alex", password = Password });
        var problem = await Problem(slowed, (HttpStatusCode)429);
        Assert.Equal("30", slowed.Headers.GetValues("Retry-After").Single());
        Assert.Equal(30, problem.GetProperty("retryAfter").GetInt32());

        _clock.Advance(SignInThrottle.Refill);
        Assert.Equal(HttpStatusCode.OK, (await Send(guesser, HttpMethod.Post, "/api/session", new { name = "Alex", password = Password })).StatusCode);
    }

    // ---------------------------------------------------------------- forgotten passwords

    [Fact]
    public async Task A_reset_code_from_the_log_sets_a_new_password_and_signs_everyone_out()
    {
        var phone = await SetUp();
        var laptop = Browser();

        var asked = await Send(laptop, HttpMethod.Post, "/api/password-reset", new { name = "alex" });
        Assert.Equal(HttpStatusCode.Accepted, asked.StatusCode);
        var code = _log.Last("Password reset code", "Code")!;
        Assert.Matches(@"^\d{4}-\d{4}-\d{4}$", code);

        // An unknown name gets the same answer, and no code.
        Assert.Equal(HttpStatusCode.Accepted, (await Send(laptop, HttpMethod.Post, "/api/password-reset", new { name = "Sam" })).StatusCode);
        Assert.Equal(code, _log.Last("Password reset code", "Code"));

        Assert.Equal("code", await RefusedField(await Send(laptop, HttpMethod.Post, "/api/password-reset/complete",
            new { name = "Alex", code = "1111-2222-3333", password = "new one" })));
        var reset = await Send(laptop, HttpMethod.Post, "/api/password-reset/complete", new { name = "Alex", code, password = "new one" });
        Assert.Equal(HttpStatusCode.OK, reset.StatusCode);

        Assert.True((await Session(laptop)).SignedIn);
        Assert.False((await Session(phone)).SignedIn);
        await SignIn("Alex", "new one");

        // Used once.
        Assert.Equal("code", await RefusedField(await Send(Browser(), HttpMethod.Post, "/api/password-reset/complete",
            new { name = "Alex", code, password = "another" })));
    }

    [Fact]
    public async Task A_reset_code_runs_out_after_15_minutes()
    {
        await SetUp();
        var browser = Browser();
        await Send(browser, HttpMethod.Post, "/api/password-reset", new { name = "Alex" });
        var code = _log.Last("Password reset code", "Code")!;

        _clock.Advance(AccountManager.ResetCodeLifetime);
        Assert.Equal("code", await RefusedField(await Send(browser, HttpMethod.Post, "/api/password-reset/complete",
            new { name = "Alex", code, password = "new one" })));
    }

    // ---------------------------------------------------------------- people and sessions

    [Fact]
    public async Task Changing_your_password_signs_out_your_other_sessions()
    {
        var phone = await SetUp();
        var laptop = await SignIn("Alex", Password);

        Assert.Equal("currentPassword", await RefusedField(await Send(phone, HttpMethod.Put, "/api/account/password",
            new { currentPassword = "wrong", password = "new one" })));
        Assert.Equal(HttpStatusCode.NoContent, (await Send(phone, HttpMethod.Put, "/api/account/password",
            new { currentPassword = Password, password = "new one" })).StatusCode);

        Assert.True((await Session(phone)).SignedIn);
        Assert.False((await Session(laptop)).SignedIn);
        await SignIn("Alex", "new one");
    }

    [Fact]
    public async Task People_can_be_added_and_removed_with_their_sessions()
    {
        var alex = await SetUp();
        var added = await Send(alex, HttpMethod.Post, "/api/accounts", new { name = "Sam", password = "sam's own" });
        Assert.Equal(HttpStatusCode.Created, added.StatusCode);
        Assert.Equal("/api/accounts/sam", added.Headers.Location?.OriginalString);
        Assert.Equal("name", await RefusedField(await Send(alex, HttpMethod.Post, "/api/accounts", new { name = "sam", password = "x" })));

        var sam = await SignIn("Sam", "sam's own");
        var people = await alex.GetFromJsonAsync<AccountView[]>("/api/accounts", Json, Ct);
        Assert.Equal(["Alex", "Sam"], people!.Select(p => p.Name));

        var sessions = (await alex.GetFromJsonAsync<SessionView[]>("/api/sessions", Json, Ct))!;
        Assert.Equal(2, sessions.Length);
        Assert.Equal("Alex", Assert.Single(sessions, s => s.Current).AccountName);

        Assert.Equal(HttpStatusCode.NoContent, (await Send(alex, HttpMethod.Delete, "/api/accounts/sam")).StatusCode);
        Assert.False((await Session(sam)).SignedIn);
        await Problem(await Send(alex, HttpMethod.Delete, "/api/accounts/alex"), HttpStatusCode.Conflict);   // the last one stays
        await Problem(await Send(alex, HttpMethod.Delete, "/api/accounts/sam"), HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Any_session_can_be_signed_out_from_the_list()
    {
        var phone = await SetUp();
        var laptop = await SignIn("Alex", Password);
        var laptopId = (await Session(laptop)).SessionId!;

        Assert.Equal(HttpStatusCode.NoContent, (await Send(phone, HttpMethod.Delete, $"/api/sessions/{laptopId}")).StatusCode);
        Assert.False((await Session(laptop)).SignedIn);
        await Problem(await Send(phone, HttpMethod.Delete, $"/api/sessions/{laptopId}"), HttpStatusCode.NotFound);
    }

    // ---------------------------------------------------------------- requests from elsewhere

    [Theory]
    [InlineData("192.168.1.10", true)]
    [InlineData("[fd00::1]", true)]
    [InlineData("localhost", true)]
    [InlineData("loomyn-1a2b3c.local", true)]
    [InlineData("hub.lan", true)]
    [InlineData("hub.home.arpa", true)]
    [InlineData("hub.example.com", true)]        // in Hub:AllowedHosts
    [InlineData("lights.home.example", true)]    // *.home.example
    [InlineData("home.example", false)]
    [InlineData("attacker.example", false)]
    [InlineData("192.168.1.10.nip.io", false)]
    public async Task Only_local_and_listed_host_names_are_answered(string host, bool answered)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/session");
        request.Headers.Host = host;
        var response = await Browser().SendAsync(request, Ct);

        Assert.Equal(answered ? HttpStatusCode.OK : HttpStatusCode.BadRequest, response.StatusCode);
        if (!answered) Assert.Contains("doesn't answer to the name", await response.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Changes_from_another_site_or_not_in_JSON_are_refused()
    {
        var alex = await SetUp();

        using var crossSite = new HttpRequestMessage(HttpMethod.Post, "/api/rooms") { Content = JsonContent.Create(new { name = "Office" }) };
        crossSite.Headers.Add("Origin", "http://attacker.example");
        await Problem(await alex.SendAsync(crossSite, Ct), HttpStatusCode.Forbidden);

        using var fetchMetadata = new HttpRequestMessage(HttpMethod.Post, "/api/lamps/command") { Content = JsonContent.Create(new { all = true }) };
        fetchMetadata.Headers.Add("Sec-Fetch-Site", "cross-site");
        await Problem(await Browser().SendAsync(fetchMetadata, Ct), HttpStatusCode.Forbidden);

        using var form = new HttpRequestMessage(HttpMethod.Post, "/api/session")
        {
            Content = new StringContent("name=Alex&password=x", Encoding.UTF8, "application/x-www-form-urlencoded"),
        };
        await Problem(await Browser().SendAsync(form, Ct), HttpStatusCode.UnsupportedMediaType);

        // The dashboard's own requests carry its origin.
        using var sameSite = new HttpRequestMessage(HttpMethod.Post, "/api/rooms") { Content = JsonContent.Create(new { name = "Office" }) };
        sameSite.Headers.Add("Origin", "http://localhost");
        Assert.Equal(HttpStatusCode.Created, (await alex.SendAsync(sameSite, Ct)).StatusCode);
        Assert.Contains(_log.Events, e => e.MessageTemplate.Text.StartsWith("Refused a {Method}", StringComparison.Ordinal));
    }

    [Fact]
    public void Data_Protection_keys_are_kept_in_the_state_folder()
    {
        _factory.Services.GetRequiredService<IDataProtectionProvider>().CreateProtector("test").Protect("x");
        Assert.NotEmpty(Directory.GetFiles(Path.Combine(StateDir, "keys"), "key-*.xml"));
    }
}
