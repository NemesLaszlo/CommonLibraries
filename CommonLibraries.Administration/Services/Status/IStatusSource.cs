using CommonLibraries.Administration.Models.Status;

namespace CommonLibraries.Administration.Services.Status;

/// <summary>
/// Gives lines of the status page, about the server that is asked. Added with <see cref="AdministrationBuilder.AddStatus{TSource}"/>. It
/// may use the services of a request.
/// </summary>
public interface IStatusSource
{
    /// <summary>The lines, in the order of the page. A source that is slow or fails does not stop the others.</summary>
    Task<IReadOnlyList<StatusLine>> GetAsync(CancellationToken cancelToken);
}
