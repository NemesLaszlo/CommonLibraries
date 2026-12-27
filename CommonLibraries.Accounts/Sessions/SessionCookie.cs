using CommonLibraries.Accounts.Requests;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;

namespace CommonLibraries.Accounts.Sessions;

/// <summary>
/// The session cookie. It has the name of the application, because browsers send the cookies of one port to all others of the
/// host. On HTTPS the name begins with <c>__Host-</c>: browsers then accept it only from this very host, so a neighbor such as
/// <c>other.example.com</c> cannot set it.
/// </summary>
internal sealed class SessionCookie(ApplicationName application, PublicAddress address) : ICookieManager
{
    /// <summary>True when the request has the cookie, valid or not.</summary>
    public bool IsIn(HttpRequest request) => request.Cookies.ContainsKey(nameFor(request));

    public string? GetRequestCookie(HttpContext context, string key) => context.Request.Cookies[nameFor(context.Request)];

    public void AppendResponseCookie(HttpContext context, string key, string? value, CookieOptions options) =>
        context.Response.Cookies.Append(nameFor(context.Request), value ?? "", forAddress(context.Request, options));

    public void DeleteCookie(HttpContext context, string key, CookieOptions options) =>
        context.Response.Cookies.Delete(nameFor(context.Request), forAddress(context.Request, options));

    private string nameFor(HttpRequest request) => $"{(address.IsHttps(request) ? "__Host-" : "")}{application.Value.ToLowerInvariant()}-session";

    private CookieOptions forAddress(HttpRequest request, CookieOptions options)
    {
        // The proxy may speak HTTP to the application, so the address counts and not the connection.
        options.Secure = address.IsHttps(request);
        return options;
    }
}

/// <summary>The name that the application registered with.</summary>
internal sealed record ApplicationName
{
    /// <exception cref="ArgumentException">The name cannot be part of a cookie's name.</exception>
    public ApplicationName(string value)
    {
        if (string.IsNullOrEmpty(value) || !value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.') || value.StartsWith('_'))
            throw new ArgumentException($"The application's name '{value}' can have letters, digits, '-', '_' and '.', and does not start with '_'.");
        Value = value;
    }

    public string Value { get; }
}
