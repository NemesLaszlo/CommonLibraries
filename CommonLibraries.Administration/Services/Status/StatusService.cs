using CommonLibraries.Administration.Models.Status;
using CommonLibraries.Administration.Models.Status.DTOs;
using CommonLibraries.AspNetCore.Filters;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CommonLibraries.Administration.Services.Status;

internal sealed class StatusService(IEnumerable<StatusSourceType> sources, IServiceScopeFactory scopes, ServerName server, TimeProvider clock,
    ILogger<StatusService> log) : IStatusService
{
    // Somebody waits for the page, also when a database or another server does not answer.
    private static readonly TimeSpan longest = TimeSpan.FromSeconds(5);

    public async Task<StatusDTO> ReadAsync(CancellationToken cancelToken)
    {
        var lines = await Task.WhenAll(sources.Select(source => readAsync(source.Type, cancelToken)));
        return new StatusDTO
        {
            Server = server.Value,
            At = clock.GetUtcNow().UtcDateTime,
            Sections =
            [
                .. lines.SelectMany(l => l).GroupBy(l => l.Section).Select(section => new StatusSectionDTO
                {
                    Name = section.Key,
                    Lines = [.. section.Select(toDTO)]
                })
            ]
        };
    }

    private async Task<IReadOnlyList<StatusLine>> readAsync(Type source, CancellationToken cancelToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancelToken);
        limit.CancelAfter(longest);
        try
        {
            // Waiting ends also when a source does not look at its token.
            return await Task.Run(() => readInOwnScopeAsync(source, limit.Token), limit.Token).WaitAsync(limit.Token);
        }
        catch (Exception ex) when (!cancelToken.IsCancellationRequested)
        {
            var problem = limit.IsCancellationRequested ? "Late" : "Failed";
            log.LogWarning(ex, "The status page has no lines of {Source}: {Problem}", source.Name, problem);
            return [StatusLine.Text("Status", "NotAvailable", problem, StatusState.Error) with { Subject = source.Name }];
        }
    }

    /// <summary>The sources run at the same time, and a database context can do only one thing at a time.</summary>
    private async Task<IReadOnlyList<StatusLine>> readInOwnScopeAsync(Type source, CancellationToken cancelToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        return await ((IStatusSource)scope.ServiceProvider.GetRequiredService(source)).GetAsync(cancelToken);
    }

    private static StatusLineDTO toDTO(StatusLine line) => new()
    {
        Name = line.Name,
        Subject = line.Subject,
        // A source of the application may show an address without thinking of the password in it.
        Value = RequestUrlRedactor.EncodeControlCharacters(RequestUrlRedactor.RedactUrlsIn(line.Value)),
        Type = line.Type,
        State = line.State
    };
}
