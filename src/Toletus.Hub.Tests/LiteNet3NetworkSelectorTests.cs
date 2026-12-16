using System.Net;
using System.Net.NetworkInformation;
using Toletus.Hub.Models;
using Toletus.Hub.DeviceCollectionManager;
using Toletus.Hub.Services;
using Toletus.LiteNet3;
using Xunit;

namespace Toletus.Hub.Tests;

public class LiteNet3NetworkSelectorTests
{
    private static readonly IPAddress BoardIp = IPAddress.Parse("192.168.50.20");

    private static LocalInterface Nic(string name, string ip, string mask = "255.255.255.0",
        NetworkInterfaceType type = NetworkInterfaceType.Ethernet, string description = "Realtek", bool up = true) =>
        new(name, description, type, up, [(IPAddress.Parse(ip), IPAddress.Parse(mask))]);

    [Fact]
    public void Single_interface_in_board_subnet_is_chosen()
    {
        var warnings = new List<string>();

        var chosen = LiteNet3NetworkSelector.Select(BoardIp, [Nic("Ethernet", "192.168.50.5")], warnings.Add);

        Assert.Equal("Ethernet", chosen);
        Assert.Empty(warnings);
    }

    [Fact]
    public void Multiple_interfaces_choose_the_one_in_board_subnet()
    {
        var warnings = new List<string>();
        var interfaces = new[]
        {
            Nic("Wi-Fi", "10.0.0.7", type: NetworkInterfaceType.Wireless80211),
            Nic("VPN", "172.16.0.2", description: "TAP Virtual Adapter"),
            Nic("Cabo", "192.168.50.5")
        };

        var chosen = LiteNet3NetworkSelector.Select(BoardIp, interfaces, warnings.Add);

        Assert.Equal("Cabo", chosen);
        Assert.Empty(warnings);
    }

    [Fact]
    public void Interface_that_is_down_or_virtual_is_ignored()
    {
        var warnings = new List<string>();
        var interfaces = new[]
        {
            Nic("Desligada", "192.168.50.6", up: false),
            Nic("Virtual", "192.168.50.7", description: "Hyper-V Virtual Ethernet")
        };

        var chosen = LiteNet3NetworkSelector.Select(BoardIp, interfaces, warnings.Add);

        Assert.Null(chosen);
        Assert.Single(warnings);
    }

    [Fact]
    public void No_interface_in_board_subnet_returns_null_and_warns()
    {
        var warnings = new List<string>();
        var interfaces = new[] { Nic("Ethernet", "10.0.0.5"), Nic("Wi-Fi", "172.16.0.9", type: NetworkInterfaceType.Wireless80211) };

        var chosen = LiteNet3NetworkSelector.Select(BoardIp, interfaces, warnings.Add);

        Assert.Null(chosen);
        Assert.Contains("192.168.50.20", Assert.Single(warnings));
    }

    [Fact]
    public void Name_that_the_sdk_would_resolve_to_another_interface_returns_null_and_warns()
    {
        var warnings = new List<string>();
        var interfaces = new[] { Nic("Ethernet 2", "10.0.0.5"), Nic("Ethernet", "192.168.50.5") };

        var chosen = LiteNet3NetworkSelector.Select(BoardIp, interfaces, warnings.Add);

        Assert.Null(chosen);
        Assert.Single(warnings);
    }

    [Fact]
    public void Longer_name_listed_first_does_not_conflict_with_shorter_name_in_subnet()
    {
        var warnings = new List<string>();
        var interfaces = new[] { Nic("Ethernet 2", "10.0.0.5"), Nic("Cabo", "192.168.50.5") };

        Assert.Equal("Cabo", LiteNet3NetworkSelector.Select(BoardIp, interfaces, warnings.Add));
        Assert.Empty(warnings);
    }

    [Fact]
    public void Connect_with_null_network_dials_with_the_interface_in_board_subnet()
    {
        const string ip = "192.168.50.20";
        LiteNet3Devices.SetBoard(LiteNet3Board.CreateFromBase(new LiteNet3BoardBase(IPAddress.Parse(ip), false, 51)));
        var dialed = new List<string?>();
        var service = new ControllerService
        {
            DialLiteNet3 = (_, network, _) => { dialed.Add(network); return Task.CompletedTask; },
            LocalInterfaces = () => [Nic("Wi-Fi", "10.0.0.7", type: NetworkInterfaceType.Wireless80211), Nic("Cabo", "192.168.50.5")]
        };

        var response = service.Connect(ip, DeviceType.LiteNet3);

        Assert.True(response.Success);
        Assert.Equal(["Cabo"], dialed);
    }

    [Fact]
    public void Connect_with_explicit_network_keeps_it()
    {
        const string ip = "192.168.50.21";
        LiteNet3Devices.SetBoard(LiteNet3Board.CreateFromBase(new LiteNet3BoardBase(IPAddress.Parse(ip), false, 52)));
        var dialed = new List<string?>();
        var service = new ControllerService
        {
            DialLiteNet3 = (_, network, _) => { dialed.Add(network); return Task.CompletedTask; },
            LocalInterfaces = () => [Nic("Cabo", "192.168.50.5")]
        };

        service.Connect(ip, DeviceType.LiteNet3, "Wi-Fi");

        Assert.Equal(["Wi-Fi"], dialed);
    }
}
