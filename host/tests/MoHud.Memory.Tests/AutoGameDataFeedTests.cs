using MoHud.Contracts;
using MoHud.Memory.Feeds;
using System.Threading.Channels;
using Xunit;

namespace MoHud.Memory.Tests;

public class AutoGameDataFeedTests
{
    private sealed class Probe(string mode, int pid, ChannelWriter<int> events) : IGameDataFeed
    {
        public string Mode => mode;
        public int SampleIntervalMs { get; set; }
        public event Action<HudSnapshot>? SnapshotProduced;
        public Task StartAsync(CancellationToken ct)
        {
            SnapshotProduced?.Invoke(new HudSnapshot { Pid = pid });
            return Task.CompletedTask;
        }
        public Task StopAsync()
        {
            SnapshotProduced?.Invoke(new HudSnapshot { Pid = 999 });
            events.TryWrite(-pid);
            return Task.CompletedTask;
        }
        public ValueTask DisposeAsync() => new(StopAsync());
    }

    [Fact]
    public async Task SwitchesWithoutRestartAndDisposesPreviousBeforePublishing()
    {
        var events = Channel.CreateUnbounded<int>();
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        string? path = null;
        var auto = new AutoGameDataFeed(() => new Probe("real", 1, events.Writer),
            dir => new Probe("vera", dir == "a" ? 2 : 3, events.Writer))
        { DetectVera = () => Volatile.Read(ref path) };
        auto.SnapshotProduced += snap => events.Writer.TryWrite(snap.Pid);
        async Task Expect(params int[] ids)
        {
            foreach (int id in ids) Assert.Equal(id, await events.Reader.ReadAsync(stop.Token));
        }
        await auto.StartAsync(stop.Token);
        await Expect(0, 1);
        Volatile.Write(ref path, "a");
        await Expect(-1, 0, 2);
        Assert.Equal("vera", auto.Mode);
        Volatile.Write(ref path, "b");
        await Expect(-2, 0, 3);
        Volatile.Write(ref path, null);
        await Expect(-3, 0, 1);
        Assert.Equal("real", auto.Mode);
        await auto.DisposeAsync();
        await Expect(-1);
    }
}
