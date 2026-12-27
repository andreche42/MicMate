using MicMate.Core;
using Xunit;

namespace MicMate.Tests;

public class PhoneSessionTests
{
    private sealed class FakeSink : IAudioSink
    {
        public AudioBuffer? Buffer;
        public bool Disposed;
        public bool Failed;
        public int SampleRate => 48000;
        public bool HasFailed => Failed;
        public void Start(AudioBuffer buffer) => Buffer = buffer;
        public void Dispose() => Disposed = true;
    }

    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 500 && !condition(); i++) await Task.Delay(10);
        Assert.True(condition());
    }

    private static PhoneSession Session(FakePhone phone, FakeSink? sink = null) =>
        new(phone, "app.apk", 1, () => sink is null ? [] : [sink]) { PollInterval = TimeSpan.FromMilliseconds(20) };

    [Fact]
    public async Task InstallsOpensAndStreams()
    {
        using var phone = new FakePhone();
        using var stop = new CancellationTokenSource();
        var sink = new FakeSink();
        var session = Session(phone, sink);
        var run = session.RunAsync(stop.Token);

        await Until(() => sink.Buffer?.BufferedSamples > 0 && session.Level > 0.4);
        Assert.Equal(Stage.Connected, session.Stage);
        Assert.Equal(new Hello(48000, 0xFF336699, "Ale's Pixel"), session.Phone);
        Assert.Equal((1, 1), (phone.Installs, phone.Launches));

        await session.SendAsync(Command.Mute, 1);
        await Until(() => session.Muted);
        await session.SendAsync(Command.UseMic, 8);
        await session.SendAsync(Command.ReduceNoise, 1);
        await Until(() => session.PhoneSettings is { Mic: 8, ReduceNoise: true, AutoVolume: null });

        await stop.CancelAsync();
        await run;
        Assert.True(sink.Disposed);
    }

    [Fact]
    public async Task ChangesAndRecoversOutputsWithoutDroppingThePhone()
    {
        using var phone = new FakePhone { Version = 1 };
        using var stop = new CancellationTokenSource();
        var opened = new List<FakeSink>();
        var session = new PhoneSession(phone, "app.apk", 1, () =>
        {
            opened.Add(new FakeSink());
            return [opened[^1]];
        }) { PollInterval = TimeSpan.FromMilliseconds(20) };
        var stages = new List<Stage>();
        session.StageChanged += stages.Add;
        var run = session.RunAsync(stop.Token);
        await Until(() => session.Stage == Stage.Connected);

        session.ReopenOutputs();
        await Until(() => opened.Count == 2 && opened[1].Buffer?.BufferedSamples > 0);
        Assert.True(opened[0].Disposed);

        opened[1].Failed = true; // the headphones were unplugged
        await Until(() => opened.Count == 3 && opened[2].Buffer?.BufferedSamples > 0);
        Assert.Equal(Stage.Connected, Assert.Single(stages));
        await stop.CancelAsync();
        await run;
    }

    [Fact]
    public async Task ReconnectsAfterTheCableIsPulled()
    {
        using var phone = new FakePhone { Version = 1 };
        using var stop = new CancellationTokenSource();
        var session = Session(phone, new FakeSink());
        var run = session.RunAsync(stop.Token);
        await Until(() => session.Stage == Stage.Connected);

        phone.Phone = Phone.None;
        phone.Client!.Close();
        await Until(() => session.Stage == Stage.NoPhone);

        phone.Phone = new Phone(PhoneState.Ready, "R58");
        await Until(() => session.Stage == Stage.Connected);
        Assert.Equal(0, phone.Installs);
        await stop.CancelAsync();
        await run;
    }

    [Fact]
    public async Task WaitsWithoutReopeningAnAppTheUserClosed()
    {
        using var phone = new FakePhone { Version = 1, AppOpen = false };
        using var stop = new CancellationTokenSource();
        var session = Session(phone);
        var run = session.RunAsync(stop.Token);
        await Until(() => session.Stage == Stage.WaitingForApp);
        await Task.Delay(200);
        Assert.Equal(1, phone.Launches);

        session.Retry();
        await Until(() => phone.Launches == 2);
        await stop.CancelAsync();
        await run;
    }

    [Fact]
    public async Task ReopensAnAppThatUpdatedItselfAndNeverDowngradesIt()
    {
        using var phone = new FakePhone { Version = 1 };
        using var stop = new CancellationTokenSource();
        var session = Session(phone);
        var run = session.RunAsync(stop.Token);
        await Until(() => session.Stage == Stage.Connected);

        phone.AppOpen = false;
        phone.Version = 2;
        phone.Client!.Close();
        await Until(() => phone.Launches == 2);
        phone.AppOpen = true;
        await Until(() => session.Stage == Stage.Connected);
        Assert.Equal(0, phone.Installs);
        await stop.CancelAsync();
        await run;
    }

    [Fact]
    public async Task SaysWhenThePcIsTheOneToUpdate()
    {
        using var phone = new FakePhone { Version = 9, ProtocolVersion = (byte)'2' };
        using var stop = new CancellationTokenSource();
        var session = Session(phone);
        var run = session.RunAsync(stop.Token);
        await Until(() => session.Stage == Stage.PcOutdated);
        Assert.Equal(0, phone.Installs);
        await stop.CancelAsync();
        await run;
    }

    [Fact]
    public async Task ARefusedInstallIsNotRepeatedUntilRetry()
    {
        using var phone = new FakePhone { InstallResult = InstallResult.BlockedByPhone };
        using var stop = new CancellationTokenSource();
        var session = Session(phone);
        var run = session.RunAsync(stop.Token);
        await Until(() => session.Stage == Stage.InstallBlocked);
        await Task.Delay(200);
        Assert.Equal(1, phone.Installs);

        phone.InstallResult = InstallResult.Ok;
        session.Retry();
        await Until(() => session.Stage == Stage.Connected);
        await stop.CancelAsync();
        await run;
    }
}
