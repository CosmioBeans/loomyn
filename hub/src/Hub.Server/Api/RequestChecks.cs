using System.Collections.Concurrent;
using System.Net.Http.Headers;
using Hub.Core.Devices;
using Hub.Server.Accounts;
using Microsoft.AspNetCore.Http.Features;

namespace Hub.Server.Api;

/// <summary>
/// Checks every request passes before anything else (decision 0015):
/// <list type="bullet">
/// <item>The host name: an IP address, <c>localhost</c>, a name only the home network resolves
/// (<see cref="LocalNetwork.LocalSuffixes"/>), or one listed in <c>Hub:AllowedHosts</c>. This stops DNS
/// rebinding, where a page on another site reaches the hub through a name of its own.</item>
/// <item>A change to the API (any method but GET, HEAD and OPTIONS): refused when a browser says it
/// comes from another site, and taken as JSON only, so a plain HTML form elsewhere can't send one.</item>
/// </list>
/// </summary>
internal sealed class RequestChecks
{
    private const int MaxWarnedHosts = 100;

    private readonly RequestDelegate _next;
    private readonly ILogger<RequestChecks> _log;
    private readonly HostPattern[] _allowed;
    private readonly ConcurrentDictionary<string, byte> _warned = new(StringComparer.OrdinalIgnoreCase);

    public RequestChecks(RequestDelegate next, IConfiguration config, ILogger<RequestChecks> log)
    {
        ArgumentNullException.ThrowIfNull(config);
        _next = next;
        _log = log;
        _allowed = [.. AllowedHosts(config).Select(HostPattern.Parse)];
    }

    public async Task InvokeAsync(HttpContext http)
    {
        var request = http.Request;
        var host = request.Host.Host;
        if (!Accepts(host))
        {
            if (_warned.Count < MaxWarnedHosts && _warned.TryAdd(host, 0)) _log.HostRefused(host);
            http.Response.StatusCode = StatusCodes.Status400BadRequest;
            http.Response.ContentType = "text/plain; charset=utf-8";
            http.Response.Headers.XContentTypeOptions = "nosniff";
            await http.Response.WriteAsync(
                $"This hub doesn't answer to the name \"{host}\". Open it by its IP address, or add the name to Hub:AllowedHosts.");
            return;
        }

        if (IsChange(request.Method) && request.Path.StartsWithSegments("/api"))
        {
            if (FromAnotherSite(request) is { } origin)
            {
                _log.CrossSiteRefused(request.Method, request.Path, origin.Length <= 200 ? origin : origin[..200]);
                await TypedResults.Problem(statusCode: StatusCodes.Status403Forbidden, title: "Requests from other sites are refused.")
                    .ExecuteAsync(http);
                return;
            }
            if (HasBody(http) && !IsJson(request.ContentType))
            {
                await TypedResults.Problem(statusCode: StatusCodes.Status415UnsupportedMediaType, title: "Send JSON.",
                    detail: "Changes take a JSON body (Content-Type: application/json).").ExecuteAsync(http);
                return;
            }
        }

        await _next(http);
    }

    /// <summary>Whether the hub answers to this host name (without its port).</summary>
    public bool Accepts(string host)
    {
        if (host.Length == 0) return false;
        if (LocalNetwork.ParseLiteral(host) is not null) return true;
        var name = host.TrimEnd('.');
        if (name.Equals("localhost", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase))
            return true;
        return LocalNetwork.IsLocalName(name) || _allowed.Any(p => p.Matches(name));
    }

    // Hub:AllowedHosts as a list, or as one string separated by ; or , (like ASP.NET's AllowedHosts).
    private static IEnumerable<string> AllowedHosts(IConfiguration config)
    {
        var section = config.GetSection("Hub:AllowedHosts");
        var values = section.Value is { } one ? [one] : section.GetChildren().Select(c => c.Value ?? "");
        return values
            .SelectMany(v => v.Split([';', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Where(v => v.Length > 0);
    }

    private static bool IsChange(string method) =>
        !(HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method));

    // The Origin's host must be the request's own; without an Origin, Sec-Fetch-Site must not say
    // cross-site. Ports aren't compared: a proxy that adds HTTPS changes the port but not the name.
    // Tools that send neither (curl, scripts) aren't browsers and pass.
    private static string? FromAnotherSite(HttpRequest request)
    {
        var origin = request.Headers.Origin.ToString();
        if (origin.Length > 0)
        {
            return Uri.TryCreate(origin, UriKind.Absolute, out var uri)
                && string.Equals(uri.Host.Trim('[', ']'), request.Host.Host.Trim('[', ']'), StringComparison.OrdinalIgnoreCase)
                ? null
                : origin;
        }
        return string.Equals(request.Headers["Sec-Fetch-Site"], "cross-site", StringComparison.OrdinalIgnoreCase)
            ? "Sec-Fetch-Site: cross-site"
            : null;
    }

    private static bool HasBody(HttpContext http) =>
        http.Request.ContentLength > 0
        || (http.Request.ContentLength is null && http.Features.Get<IHttpRequestBodyDetectionFeature>() is { CanHaveBody: true });

    private static bool IsJson(string? contentType) =>
        MediaTypeHeaderValue.TryParse(contentType, out var media) && media.MediaType is { } type
        && (type.Equals("application/json", StringComparison.OrdinalIgnoreCase) || type.EndsWith("+json", StringComparison.OrdinalIgnoreCase));

    // "hub.example.com", or "*.example.com" for any name under it.
    private sealed record HostPattern(string Name, bool Subdomains)
    {
        public static HostPattern Parse(string value) =>
            value.StartsWith("*.", StringComparison.Ordinal) ? new(value[1..], true) : new(value.TrimEnd('.'), false);

        public bool Matches(string host) =>
            Subdomains ? host.EndsWith(Name, StringComparison.OrdinalIgnoreCase) && host.Length > Name.Length
                : host.Equals(Name, StringComparison.OrdinalIgnoreCase);
    }
}
