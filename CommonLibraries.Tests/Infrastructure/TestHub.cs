using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace CommonLibraries.Tests.Infrastructure;

[Authorize]
public class TestHub : Hub
{
    public string Echo(string text) => text;

    [Authorize(nameof(TestPermission.SuperAdmin))]
    public string ForAdministrators() => "in";
}
