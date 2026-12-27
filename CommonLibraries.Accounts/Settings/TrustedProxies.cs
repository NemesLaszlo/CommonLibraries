using System.Net;
using System.Net.Sockets;
using IPNetwork = System.Net.IPNetwork;

namespace CommonLibraries.Accounts.Settings;

/// <summary>The proxies of <see cref="LoginSettings.TrustedProxies"/>.</summary>
internal sealed class TrustedProxies
{
    public TrustedProxies(IEnumerable<string> proxies)
    {
        foreach (var proxy in proxies)
            if (!TryParse(proxy, out var address, out var network))
                throw new FormatException($"'{proxy}' is neither an address nor a range.");
            else if (address != null)
                Addresses.Add(address);
            else
                Networks.Add(network);
    }

    public List<IPAddress> Addresses { get; } = [];

    public List<IPNetwork> Networks { get; } = [];

    /// <summary>True for a trusted proxy. A connection without an address, such as a Unix socket, is none.</summary>
    public bool Contains(IPAddress? sender)
    {
        // A server that listens for both versions of IP gets the older addresses inside newer ones.
        var address = sender is { IsIPv4MappedToIPv6: true } ? sender.MapToIPv4() : sender;
        return address != null && (Addresses.Contains(address) || Networks.Any(n => n.Contains(address)));
    }

    /// <summary>Reads an address, or else a range such as <c>10.20.30.0/28</c>.</summary>
    public static bool TryParse(string text, out IPAddress? address, out IPNetwork network)
    {
        network = default;
        // .NET also takes "10" for an address, and reads it as 0.0.0.10.
        if (IPAddress.TryParse(text, out address) && (address.AddressFamily == AddressFamily.InterNetworkV6 || text.Count(c => c == '.') == 3))
            return true;
        address = null;
        return IPNetwork.TryParse(text, out network);
    }
}
