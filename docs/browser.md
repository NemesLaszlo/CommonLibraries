# Security headers, CORS and frontend

## Security headers

```csharp
builder.Services.Common().AddSecurityHeaders(builder.Configuration);
app.Common().UseSecurityHeaders(); // first, so the responses of everything after it have them
```

```json
"SecurityHeaders": {
  "StrictTransportSecurity": { "Enabled": true, "MaxAge": "365.00:00:00", "IncludeSubdomains": true },
  "ContentSecurityPolicy": { "Enabled": true, "Value": "default-src 'self'; script-src 'nonce-{nonce}'" },
  "Frame": { "Enabled": true, "Value": "SameOrigin" },
  "ReferrerPolicy": { "Enabled": true, "Value": "no-referrer" },
  "PermissionsPolicy": { "Enabled": true }
}
```

Each header is off until you enable it, except `X-Content-Type-Options: nosniff`. `Strict-Transport-Security` is sent over
HTTPS only. Responses of an exception handler have the headers too. For an error that nothing handles, the server sends an
empty response without them, so add `UseExceptionHandler` when you have more than controllers.

The settings can also be made in code:
`AddSecurityHeaders(settings => ...)`. Kestrel's `Server` header is turned off.

`{nonce}` becomes a new random value for each request. The page gets it from the `HttpContext`:

```html
@using CommonLibraries
<script nonce="@Context.Items[SecurityHeadersHelpers.NonceItemKey]">...</script>
```

`UseSecurityHeaders(context => ...)` takes settings that depend on the request.

## CORS

```csharp
builder.Services.Common().AddCors(cors => cors.SetDefault(builder.Configuration));
app.UseRouting();
app.Common().UseCors(); // after routing, before authentication
```

```json
"HttpSettings": {
  "Cors": {
    "AllowOrigins": [ "https://app.example.com" ],
    "AllowMethods": [ "GET", "PUT" ],
    "AllowHeaders": [ "content-type" ],
    "AllowCredentials": true,
    "MaxAgeSeconds": 3600
  }
}
```

Nothing is allowed until `AllowOrigins` is set. `*` allows every site, but then without credentials, whatever
`AllowCredentials` says. `*` also works for methods and headers, with and without credentials.

ASP.NET Core's own CORS policies are fixed at the start. A handler decides for each request, for example from a list in the
database:

```csharp
using CommonLibraries.AspNetCore.Cors;
using CommonLibraries.AspNetCore.Cors.Settings;
using Microsoft.AspNetCore.Cors.Infrastructure;

public class PartnerApiAttribute : Attribute, ICorsMetadata { }

public class PartnerCorsHandler(StoreDbContext db) : CorsHandler<PartnerApiAttribute>
{
    public override async Task<CorsHeaders> Process(HttpContext context, CorsHeaders defaultSettings) =>
        new() { AllowOrigins = await db.Partners.Select(p => p.Origin).ToArrayAsync(), AllowMethods = ["PUT"], AllowHeaders = ["content-type"] };
}

cors.AddCustomHandler<PartnerCorsHandler, PartnerApiAttribute>();
```

The rules of a handler replace the default ones, which it gets as `defaultSettings`.

The attribute needs `ICorsMetadata`, an empty interface of ASP.NET Core. Without it, preflight requests do not find the
endpoint and get the default rules.

## Hosting a built frontend

```csharp
using CommonLibraries.AspNetCore.Frontend;

builder.Services.Common().AddFrontend(frontend =>
{
    frontend.RootFolder = "Frontend";            // wwwroot/Frontend, with an index.html
    frontend.CacheFor = TimeSpan.FromDays(30);
    frontend.ExtraFrontendSettings = [new ExtraFrontendSettings { UrlPrefix = "admin", RootFolder = "Admin" }];
});
app.Common().UseFrontend();
// after the controllers: routes inside the frontends, such as /books/5
app.MapFrontendFallback();
```

- If the build left compressed files next to the originals (`main.js.br`, `.gz`, `.zstd`), the smallest one that the browser
  accepts is sent.
- `index.html` is checked on every load, the other files are kept for `CacheFor`. Builds that put a hash into file names
  fit this.
- The files are listed once at the start. Files that are added later are not served.
- `MapFrontendFallback` answers unknown paths with the page of their frontend, so its own router can show the view. Unknown
  paths that look like a file stay 404.
- An extra frontend is at `/admin/`, and `/admin` leads there. For its routes, its page needs `<base href="/admin/">`.

## Reading a request body twice

```csharp
using CommonLibraries.AspNetCore.RequestBuffering;

app.UseRouting();
app.Common().UseRequestBuffering();

[HttpPost, EnableRequestBuffering]
public async Task Post(Order order)
{
    Request.Body.Position = 0; // the body is there again, for example to check a signature
}
```

## API documents

With Swashbuckle or another tool that uses API Explorer, `SwaggerDocumentConvention` sorts controllers into documents:

```csharp
using CommonLibraries.AspNetCore.Swagger;

builder.Services.AddControllers(options => options.Conventions.Add(new SwaggerDocumentConvention("main")));

[CustomSwaggerDocument("partners")]
public class PartnersController : ControllerBase
```
