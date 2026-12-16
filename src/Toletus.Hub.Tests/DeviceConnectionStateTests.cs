using System.Net;
using Toletus.Hub.DeviceCollectionManager;
using Toletus.Hub.Models;
using Toletus.Hub.Services;
using Toletus.Hub.Services.NotificationsServices.Base;
using Toletus.LiteNet1;
using Toletus.LiteNet2;
using Toletus.LiteNet3;
using Xunit;

namespace Toletus.Hub.Tests;

/// <summary>
/// "device is not in connected" com a catraca operando: o guard lia um snapshot do cache
/// Devices (capturado no Connect) em vez do board vivo. Para LiteNet2 a fonte de verdade
/// passa a ser o board.
/// </summary>
public class DeviceConnectionStateTests : IDisposable
{
    private readonly LoopbackServer _server = new();

    private sealed class Probe : NotificationBaseService
    {
        public static Device Refresh(Device device) => RefreshDeviceConnectionState(device);
    }

    public DeviceConnectionStateTests() => LiteNet2Devices.Clear();

    private static LiteNet3Board ConnectedLiteNet3(string ip) =>
        LiteNet3Board.CreateFromBase(new LiteNet3BoardBase(IPAddress.Parse(ip), true, 40));

    public void Dispose()
    {
        LiteNet2Devices.Clear();
        _server.Dispose();
    }

    [Fact]
    public void LiteNet2_connection_state_comes_from_live_board_not_stale_cache()
    {
        const string ip = "127.0.0.30";
        var board = new LiteNet2Board(IPAddress.Parse(ip), "S30", 30) { ConnectPort = _server.Port };
        board.Connect();
        Assert.True(board.Connected);

        LiteNet2Devices.SetBoards(new List<LiteNet2Board> { board });

        // Cache Devices vazio (é exatamente o cenário do "already connected" com Data nulo).
        var device = new Device { Ip = ip, Type = DeviceType.LiteNet2, SerialNumber = "S30" };

        var refreshed = Probe.Refresh(device);

        Assert.True(refreshed.Connected); // antes vinha false e o comando era recusado
    }

    [Fact]
    public void LiteNet2_disconnected_board_reports_disconnected()
    {
        const string ip = "127.0.0.31";
        var board = new LiteNet2Board(IPAddress.Parse(ip), "S31", 31); // nunca conectado
        LiteNet2Devices.SetBoards(new List<LiteNet2Board> { board });

        var device = new Device { Ip = ip, Type = DeviceType.LiteNet2, SerialNumber = "S31" };

        Assert.False(Probe.Refresh(device).Connected);
    }

    [Fact]
    public void LiteNet3_connection_state_comes_from_live_board_not_stale_cache()
    {
        const string ip = "127.0.0.40";
        LiteNet3Devices.SetBoard(ConnectedLiteNet3(ip));

        var device = new Device { Ip = ip, Type = DeviceType.LiteNet3, Connected = false };

        Assert.True(Probe.Refresh(device).Connected);
    }

    [Fact]
    public void LiteNet1_not_started_board_reports_disconnected_even_if_snapshot_says_connected()
    {
        const string ip = "127.0.0.41";
        LiteNet1Devices.SetBoards([new LiteNet(new Controlador(), 41, ip, 1001, new byte[6])]);

        var device = new Device { Ip = ip, Type = DeviceType.LiteNet1, Connected = true };

        Assert.False(Probe.Refresh(device).Connected);
    }

    [Fact]
    public void LiteNet3_reported_connected_by_udp_still_dials()
    {
        const string ip = "127.0.0.42";
        LiteNet3Devices.SetBoard(ConnectedLiteNet3(ip));
        var dialed = new List<string>();
        var service = new ControllerService { DialLiteNet3 = (_, network, _) => { dialed.Add(network); return Task.CompletedTask; } };

        var response = service.Connect(ip, DeviceType.LiteNet3, "net");

        Assert.True(response.Success);
        Assert.Equal(["net"], dialed);
        var device = Device.AsDevice(response.Data!);
        Assert.NotNull(device);
        Assert.Equal(ip, device!.Ip);
    }

    [Fact]
    public void LiteNet3_unknown_board_does_not_dial()
    {
        var dialed = false;
        var service = new ControllerService { DialLiteNet3 = (_, _, _) => { dialed = true; return Task.CompletedTask; } };

        var response = service.Connect("127.0.0.99", DeviceType.LiteNet3, "net");

        Assert.False(response.Success);
        Assert.False(dialed);
    }
}
