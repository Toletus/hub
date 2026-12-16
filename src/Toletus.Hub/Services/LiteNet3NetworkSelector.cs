using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace Toletus.Hub.Services;

internal sealed record LocalInterface(
    string Name,
    string Description,
    NetworkInterfaceType Type,
    bool IsUp,
    IReadOnlyList<(IPAddress Address, IPAddress Mask)> Addresses);

internal static class LiteNet3NetworkSelector
{
    public static string? Select(IPAddress boardIp, IReadOnlyList<LocalInterface> interfaces, Action<string> warn)
    {
        var usable = interfaces.Where(IsUsableBySdk).ToList();

        var matches = usable
            .Where(i => i.Addresses.Any(a => SameSubnet(boardIp, a.Address, a.Mask)))
            .ToList();

        if (matches.Count == 0)
        {
            warn($"Nenhuma interface local na sub-rede da placa {boardIp}; mantendo a escolha padrão do SDK.");
            return null;
        }

        var chosen = matches[0];
        var resolvedBySdk = usable.First(i => i.Name.Contains(chosen.Name, StringComparison.OrdinalIgnoreCase));

        if (!ReferenceEquals(resolvedBySdk, chosen))
        {
            warn($"O nome da interface '{chosen.Name}' também casa com '{resolvedBySdk.Name}' no SDK; mantendo a escolha padrão.");
            return null;
        }

        return chosen.Name;
    }

    public static IReadOnlyList<LocalInterface> ReadLocalInterfaces()
    {
        return NetworkInterface.GetAllNetworkInterfaces()
            .Select(ni => new LocalInterface(
                ni.Name,
                ni.Description,
                ni.NetworkInterfaceType,
                ni.OperationalStatus == OperationalStatus.Up,
                ni.GetIPProperties().UnicastAddresses
                    .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork && a.IPv4Mask != null)
                    .Select(a => (a.Address, a.IPv4Mask))
                    .ToList()))
            .ToList();
    }

    private static bool IsUsableBySdk(LocalInterface i) =>
        i.IsUp
        && !i.Description.Contains("Virtual")
        && i.Type is NetworkInterfaceType.Ethernet or NetworkInterfaceType.Wireless80211;

    private static bool SameSubnet(IPAddress a, IPAddress b, IPAddress mask)
    {
        var x = a.GetAddressBytes();
        var y = b.GetAddressBytes();
        var m = mask.GetAddressBytes();

        if (x.Length != 4 || y.Length != 4 || m.Length != 4)
            return false;

        for (var k = 0; k < 4; k++)
            if ((x[k] & m[k]) != (y[k] & m[k]))
                return false;

        return true;
    }
}
