using CommonLibraries.AspNetCore.RequestBuffering;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace CommonLibraries;

public partial class CommonInitBuilder
{
    /// <summary>
    /// Lets endpoints with <see cref="EnableRequestBufferingAttribute"/> read the request body more than once. Goes after
    /// <c>UseRouting</c>.
    /// </summary>
    public void UseRequestBuffering() =>
        builder.Use((context, next) =>
        {
            if (context.GetEndpoint()?.Metadata.GetMetadata<EnableRequestBufferingAttribute>() != null)
                context.Request.EnableBuffering();
            return next(context);
        });
}
