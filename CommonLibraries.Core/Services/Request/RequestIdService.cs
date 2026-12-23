using Microsoft.AspNetCore.Http;

namespace CommonLibraries.Core.Services.Request;

/// <inheritdoc cref="IRequestIdService" />
public class RequestIdService(IHttpContextAccessor http) : IRequestIdService
{
    private readonly string _ownId = Guid.NewGuid().ToString();

    /// <inheritdoc />
    public string RequestId => http.HttpContext?.TraceIdentifier ?? _ownId;
}
