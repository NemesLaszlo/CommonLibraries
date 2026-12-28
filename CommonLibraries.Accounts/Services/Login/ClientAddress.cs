using System.Net;
using System.Net.Sockets;
using CommonLibraries.Accounts.Database;
using Microsoft.AspNetCore.Http;

namespace CommonLibraries.Accounts.Services.Login;

/// <summary>What counts as one client for the limits.</summary>
internal static class ClientAddress
{
    /// <summary>The hash of the address that a request comes from.</summary>
    public static string? HashOf(HttpContext context) => HashOf(context.Connection.RemoteIpAddress);

    /// <summary>
    /// The hash of the address. For IPv6 it is that of the /48 network, because one customer often has that many addresses. Null
    /// without an address, as on a Unix socket: all such requests are one client.
    /// </summary>
    public static string? HashOf(IPAddress? address)
    {
        if (address == null)
            return null;
        // A server that listens for both versions of IP gets the older addresses inside newer ones, all of them in one /48 network.
        if (address.IsIPv4MappedToIPv6)
            address = address.MapToIPv4();
        if (address.AddressFamily == AddressFamily.InterNetworkV6)
            address = new IPAddress([.. address.GetAddressBytes().Take(6), .. new byte[10]]);
        return Sha256Hex.Of(address.ToString());
    }
}
