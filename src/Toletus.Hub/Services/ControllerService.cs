using System.Collections.Concurrent;
using Toletus.Hub.DeviceCollectionManager;
using Toletus.Hub.Models;
using Toletus.LiteNet1;
using Toletus.LiteNet2;
using Toletus.LiteNet3;

namespace Toletus.Hub.Services;

public class ControllerService
{
    private const string NotFoundMessage = "Device not found. Try discover.";
    private const string AlreadyConnected = "Device is already connected";
    private const string ConnectAbandoned = "Connect abandoned or superseded by a newer attempt";
    private const string NotConnected = "Device is not connected";

    private readonly ConcurrentDictionary<string, CancellationTokenSource> _liteNet3Attempts = new();

    internal Func<LiteNet3Board, string, CancellationToken, Task> DialLiteNet3 { get; set; } =
        (board, network, cancellationToken) => board.ConnectAsync(network, cancellationToken);

    internal Func<IReadOnlyList<LocalInterface>> LocalInterfaces { get; set; } = LiteNet3NetworkSelector.ReadLocalInterfaces;
    internal Action<string> Warn { get; set; } = message => Console.WriteLine($"[ControllerService] {message}");

    public DeviceResponse Connect(string ip, DeviceType type, string? network = null, CancellationToken cancellationToken = default)
    {
        return type switch
        {
            DeviceType.LiteNet1 => ConnectLiteNet1(LiteNet1Devices.Get(ip)),
            DeviceType.LiteNet2 => ConnectLiteNet2(LiteNet2Devices.Get(ip)),
            DeviceType.LiteNet3 => ConnectLiteNet3(LiteNet3Devices.Get(ip), network, cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, null)
        };
    }

    public DeviceResponse ConnectSerialPort(string? portName = null)
    {
        var board = LiteNet3Board.CreateToSerialPort();
        
        board.ConnectSerialPort(portName); 
        
        LiteNet3Devices.SetBoard(board);
        
        return new DeviceResponse(Device.CreateFrom(board));
    }

    private DeviceResponse ConnectLiteNet1(LiteNet? board)
    {
        if (board == null)
            return new DeviceResponse(success: false, NotFoundMessage);

        if (board.Iniciada)
            return new DeviceResponse(success: false, AlreadyConnected, Device.CreateFrom(board));

        board.Iniciar();

        return new DeviceResponse(Device.CreateFrom(board));
    }

    private DeviceResponse ConnectLiteNet2(LiteNet2Board? board)
    {
        if (board == null)
            return new DeviceResponse(success: false, NotFoundMessage);

        if (board.Connected)
            return new DeviceResponse(success: false, AlreadyConnected, Device.CreateFrom(board));

        board.Connect();

        return new DeviceResponse(Device.CreateFrom(board));
    }

    private DeviceResponse ConnectLiteNet3(LiteNet3Board? board, string? network, CancellationToken cancellationToken)
    {
        if (board == null)
            return new DeviceResponse(success: false, NotFoundMessage);

        var key = board.Ip.ToString();
        var attempt = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

        _liteNet3Attempts.AddOrUpdate(key, attempt, (_, old) =>
        {
            TryCancel(old);
            return attempt;
        });

        try
        {
            DialLiteNet3(board, string.IsNullOrEmpty(network) ? ResolveNetwork(board) : network, attempt.Token)
                .GetAwaiter().GetResult();
        }
        catch (OperationCanceledException)
        {
            return new DeviceResponse(success: false, ConnectAbandoned, Device.CreateFrom(board));
        }
        finally
        {
            _liteNet3Attempts.TryRemove(new KeyValuePair<string, CancellationTokenSource>(key, attempt));
            attempt.Dispose();
        }

        return new DeviceResponse(Device.CreateFrom(board));
    }

    private static void TryCancel(CancellationTokenSource source)
    {
        try
        {
            source.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }
    }

    private string? ResolveNetwork(LiteNet3Board board)
    {
        try
        {
            return LiteNet3NetworkSelector.Select(board.Ip, LocalInterfaces(), Warn);
        }
        catch (Exception e)
        {
            Warn($"Falha ao escolher a interface local para {board.Ip}: {e.Message}");
            return null;
        }
    }

    public DeviceResponse Disconnect(string ip, DeviceType type)
    {
        return type switch
        {
            DeviceType.LiteNet1 => DisconnectLiteNet1(LiteNet1Devices.Get(ip)),
            DeviceType.LiteNet2 => DisconnectLiteNet2(LiteNet2Devices.Get(ip)),
            DeviceType.LiteNet3 => DisconnectLiteNet3(LiteNet3Devices.Get(ip)),
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, null)
        };
    }

    private DeviceResponse DisconnectLiteNet1(LiteNet? board)
    {
        switch (board)
        {
            case null:
                return new DeviceResponse(success: false, NotFoundMessage);
            case { Iniciada: false }:
                return new DeviceResponse(success: false, message: NotConnected);
            default:
                board!.Encerrar();

                return new DeviceResponse(Device.CreateFrom(board));
        }
    }

    private DeviceResponse DisconnectLiteNet2(LiteNet2Board? board)
    {
        switch (board)
        {
            case null:
                return new DeviceResponse(success: false, NotFoundMessage);
            case { Connected: false }:
                return new DeviceResponse(success: false, message: NotConnected);
            default:
                board!.Close();

                return new DeviceResponse(Device.CreateFrom(board));
        }
    }

    private DeviceResponse DisconnectLiteNet3(LiteNet3Board? board)
    {
        switch (board)
        {
            case null:
                return new DeviceResponse(success: false, NotFoundMessage);
            case { Connected: false }:
                return new DeviceResponse(success: false, message: NotConnected);
            default:
            {
                board!.Close();
                LiteNet3Devices.RemoveBoard(board);
            }

                return new DeviceResponse(Device.CreateFrom(board));
        }
    }
}
