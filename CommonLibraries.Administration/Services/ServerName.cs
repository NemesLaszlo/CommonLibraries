using CommonLibraries.Administration.Models.Audit;
using CommonLibraries.Administration.Settings;
using CommonLibraries.AspNetCore.Services.LogHelperService;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Administration.Services;

/// <summary>
/// The name of this server, so that people can tell which one of several wrote an entry or a log file. That of a command ends with
/// <c>-command</c>.
/// </summary>
internal sealed class ServerName(IOptions<ServerSettings> settings)
{
    public string Value { get; } = LogServer.OfProcess(
        settings.Value.ServerName is { Length: > 0 } name ? name : Environment.MachineName.Cut(AuditEntry.ServerLength), AuditEntry.ServerLength);
}
