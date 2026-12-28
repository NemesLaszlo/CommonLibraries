using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace CommonLibraries.Tests.Accounts.Login.OAuth;

/// <summary>
/// Answers the application in place of Microsoft, Google or Okta, whatever address it asks. It does what the server in compose.yaml
/// cannot: other names of the issuer, tenants, and wrong answers.
/// </summary>
internal sealed class StandInProvider : HttpMessageHandler
{
    public const string UsualCode = "code-that-no-log-has";
    public const string AccessToken = "token-that-no-log-has";
    public const string AppId = "app";
    public const string AppSecret = "secret-that-no-log-has";

    private RsaSecurityKey _key = newKey(Guid.NewGuid().ToString());
    private readonly ConcurrentQueue<string> _asked = new();
    private string _nonce = "";
    private string _challenge = "";
    private string _redirect = "";

    /// <summary>The code that the browser brings back.</summary>
    public string Code { get; set; } = UsualCode;

    /// <summary>The issuer in the description.</summary>
    public required string Issuer { get; set; }

    /// <summary>What the token says, with <c>iss</c>.</summary>
    public Dictionary<string, object> Token { get; } = new() { ["sub"] = "ada-1" };

    /// <summary>What the address for more information says.</summary>
    public Dictionary<string, object> UserInfo { get; } = new() { ["sub"] = "ada-1" };

    /// <summary>The clock of the provider.</summary>
    public DateTime Now { get; set; } = DateTime.UtcNow;

    /// <summary>True to sign the token with another key than the one that the provider shows.</summary>
    public bool SignsWrongly { get; set; }

    /// <summary>The nonce of the token; that of the login when null.</summary>
    public string? Nonce { get; set; }

    /// <summary>Answers instead of the provider when it returns something, for a part of an address.</summary>
    public Func<string, Task<HttpResponseMessage?>> Instead { get; set; } = _ => Task.FromResult<HttpResponseMessage?>(null);

    /// <summary>The addresses that the application asked.</summary>
    public string[] Asked => [.. _asked];

    /// <summary>Does what a person does at the provider, and returns the address that the browser is sent back to.</summary>
    public string SignIn(Uri address, string? error = null)
    {
        var query = QueryHelpers.ParseQuery(address.Query);
        _nonce = query["nonce"]!;
        _challenge = query["code_challenge"]!;
        _redirect = query["redirect_uri"]!;
        return QueryHelpers.AddQueryString(_redirect, new Dictionary<string, string?>
        {
            ["code"] = error == null ? Code : null,
            ["error"] = error,
            ["error_description"] = error == null ? null : "What the provider says.\r\nIn two lines.",
            ["state"] = query["state"]
        });
    }

    /// <summary>Signs with a new key from now on, as every provider does from time to time.</summary>
    public void ChangeKey() => _key = newKey(Guid.NewGuid().ToString());

    /// <summary>Signs with the key of another one, as if both were the same provider.</summary>
    public void ShareKeyOf(StandInProvider other) => _key = other._key;

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        AnswerAsync(request, cancellationToken);

    public async Task<HttpResponseMessage> AnswerAsync(HttpRequestMessage request, CancellationToken cancelToken)
    {
        var address = request.RequestUri!.AbsoluteUri;
        _asked.Enqueue(address);
        if (await Instead(address).WaitAsync(cancelToken) is { } other)
            return other;
        return request.RequestUri.AbsolutePath switch
        {
            var path when path.EndsWith("/.well-known/openid-configuration", StringComparison.Ordinal) => json(new
            {
                issuer = Issuer,
                authorization_endpoint = "https://provider.example.com/authorize",
                token_endpoint = "https://provider.example.com/token",
                userinfo_endpoint = "https://provider.example.com/userinfo",
                jwks_uri = "https://provider.example.com/keys"
            }),
            "/keys" => json(new { keys = new[] { publicKey() } }),
            "/token" => await tokenAsync(request, cancelToken),
            "/userinfo" when request.Headers.Authorization?.Parameter == AccessToken => json(UserInfo),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound)
        };
    }

    public static HttpResponseMessage Error(string code, HttpStatusCode status = HttpStatusCode.BadRequest) =>
        json(new { error = code, error_description = "What the provider says." }, status);

    private async Task<HttpResponseMessage> tokenAsync(HttpRequestMessage request, CancellationToken cancelToken)
    {
        var form = QueryHelpers.ParseQuery(await request.Content!.ReadAsStringAsync(cancelToken));
        if (form["client_id"] != AppId || form["client_secret"] != AppSecret)
            return Error("invalid_client", HttpStatusCode.Unauthorized);
        var challenge = Base64UrlEncoder.Encode(SHA256.HashData(Encoding.ASCII.GetBytes(form["code_verifier"].ToString())));
        if (form["code"] != Code || form["redirect_uri"] != _redirect || challenge != _challenge)
            return Error("invalid_grant");
        return json(new { access_token = AccessToken, token_type = "Bearer", expires_in = 3600, id_token = createToken() });
    }

    private string createToken() => new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
    {
        Issuer = Token.TryGetValue("iss", out var issuer) ? (string)issuer : Issuer,
        Audience = Token.TryGetValue("aud", out var audience) ? (string)audience : AppId,
        IssuedAt = Now,
        NotBefore = Now,
        Expires = Now.AddHours(1),
        Claims = new Dictionary<string, object>(Token.Where(c => c.Key is not ("iss" or "aud"))) { ["nonce"] = Nonce ?? _nonce },
        SigningCredentials = new SigningCredentials(SignsWrongly ? newKey(_key.KeyId) : _key, SecurityAlgorithms.RsaSha256)
        {
            // Its cache goes by the id of the key, which is the same for the right key and a wrong one.
            CryptoProviderFactory = new CryptoProviderFactory { CacheSignatureProviders = false }
        }
    });

    private object publicKey()
    {
        var key = _key.Rsa.ExportParameters(false);
        return new { kty = "RSA", use = "sig", kid = _key.KeyId, n = Base64UrlEncoder.Encode(key.Modulus), e = Base64UrlEncoder.Encode(key.Exponent) };
    }

    private static RsaSecurityKey newKey(string id) => new(RSA.Create(2048)) { KeyId = id };

    private static HttpResponseMessage json(object body, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = JsonContent.Create(body) };
}
