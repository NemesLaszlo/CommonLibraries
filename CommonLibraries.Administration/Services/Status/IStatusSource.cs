using CommonLibraries.Administration.Models.Status;

namespace CommonLibraries.Administration.Services.Status;

/// <summary>
/// Gives lines of the status page, about the server that is asked. Added with <see cref="AdministrationBuilder.AddStatus{TSource}"/>. It
/// may use the services of a request.
/// </summary>
public interface IStatusSource
{
    /// <summary>
    /// The lines, in the order of the page. All sources are asked at the same time, each with a scope of its own. One that fails, or takes
    /// longer than five seconds, has a line that says so.
    /// </summary>
    Task<IReadOnlyList<StatusLine>> GetAsync(CancellationToken cancelToken);
}
