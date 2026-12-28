using CommonLibraries.Core.Services.Request;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Accounts.Middlewares;

/// <summary>Writes the error body of the application where no controller runs, and so none of the filters.</summary>
internal sealed class ErrorResponses(IAccountErrors errors, IOptions<JsonOptions> json)
{
    public async Task WriteAsync(HttpContext context, AccountError error, string message)
    {
        if (context.Response.HasStarted)
            return;
        var exception = errors.Create(error, message);
        var body = exception.BuildDto(context.RequestServices.GetRequiredService<IRequestIdService>().RequestId);
        context.Response.StatusCode = exception.StatusCode;
        await context.Response.WriteAsJsonAsync(body, body.GetType(), json.Value.JsonSerializerOptions, context.RequestAborted);
    }
}
