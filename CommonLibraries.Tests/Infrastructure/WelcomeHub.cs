using CommonLibraries.Accounts.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace CommonLibraries.Tests.Infrastructure;

/// <summary>For people who are still filling in their profile.</summary>
[AllowIncompleteProfile]
public class WelcomeHub : Hub
{
    [Authorize]
    public string ForMembers() => "in";
}
