using CommonLibraries.Accounts.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace CommonLibraries.Tests.Infrastructure;

/// <summary>Everybody may connect, but not call everything.</summary>
public class OpenHub : Hub
{
    [Authorize]
    public string ForMembers() => "in";

    [Authorize, AllowIncompleteProfile]
    public string ForNewMembers() => "in";
}
