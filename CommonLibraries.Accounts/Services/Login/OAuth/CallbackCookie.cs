using Microsoft.AspNetCore.Http;

namespace CommonLibraries.Accounts.Services.Login.OAuth;

/// <summary>
/// A cookie that connects the way to the provider with the way back. Browsers send it to the callback address only, as they see that
/// address: a proxy can cut off a part of the path, and can speak HTTP to the application.
/// </summary>
internal sealed class CallbackCookie : CookieBuilder
{
    private readonly PublicAddress _address;
    private readonly PathString _callback;

    public CallbackCookie(PublicAddress address, PathString callback, string name, TimeSpan expiration)
    {
        _address = address;
        _callback = callback;
        Name = name;
        Expiration = expiration;
        HttpOnly = true;
        IsEssential = true;
        // The way back is a link from the site of the provider. With Strict, browsers would leave the cookie out.
        SameSite = SameSiteMode.Lax;
    }

    public override CookieOptions Build(HttpContext context, DateTimeOffset expiresFrom)
    {
        var options = base.Build(context, expiresFrom);
        options.Path = new Uri(_address.Of(context.Request) + _callback).AbsolutePath;
        options.Secure = _address.IsHttps(context.Request);
        return options;
    }
}
