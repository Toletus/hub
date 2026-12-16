using Xunit;
using System.Net;
using Toletus.Hub.DeviceCollectionManager;
using Toletus.Hub.Models;
using Toletus.Hub.Services;
using Toletus.LiteNet3;

namespace Toletus.Hub.Tests;

public class LiteNet3OverlappingConnectTests
{
    private static string Register(string ip, int id)
    {
        LiteNet3Devices.SetBoard(LiteNet3Board.CreateFromBase(new LiteNet3BoardBase(IPAddress.Parse(ip), false, id)));
        return ip;
    }

    [Fact]
    public async Task Caller_cancellation_ends_the_wait_without_closing_the_board()
    {
        var ip = Register("192.168.60.10", 61);
        var started = new TaskCompletionSource();
        var service = new ControllerService
        {
            LocalInterfaces = () => [],
            Warn = _ => { },
            DialLiteNet3 = async (_, _, token) =>
            {
                started.SetResult();
                await Task.Delay(Timeout.Infinite, token);
            }
        };
        using var cts = new CancellationTokenSource();

        var call = Task.Run(() => service.Connect(ip, DeviceType.LiteNet3, null, cts.Token));
        await started.Task;
        cts.Cancel();
        var response = await call.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.False(response.Success);
    }

    [Fact]
    public async Task Newer_attempt_cancels_only_the_older_one()
    {
        var ip = Register("192.168.60.11", 62);
        var tokens = new List<CancellationToken>();
        var firstStarted = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        var calls = 0;
        var service = new ControllerService
        {
            LocalInterfaces = () => [],
            Warn = _ => { },
            DialLiteNet3 = async (_, _, token) =>
            {
                var n = Interlocked.Increment(ref calls);
                lock (tokens) tokens.Add(token);
                if (n == 1)
                {
                    firstStarted.SetResult();
                    await Task.Delay(Timeout.Infinite, token);
                }
                else
                {
                    await release.Task;
                }
            }
        };

        var first = Task.Run(() => service.Connect(ip, DeviceType.LiteNet3));
        await firstStarted.Task;
        var second = Task.Run(() => service.Connect(ip, DeviceType.LiteNet3));

        var firstResponse = await first.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.False(firstResponse.Success);
        Assert.False(second.IsCompleted);
        lock (tokens)
        {
            Assert.True(tokens[0].IsCancellationRequested);
            Assert.False(tokens[1].IsCancellationRequested);
        }

        release.SetResult();
        var secondResponse = await second.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(secondResponse.Success);
    }
}
