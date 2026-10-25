using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Logging.Abstractions;
using OpenIPC.Viewer.Core.Video;
using OpenIPC.Viewer.Video;
using OpenIPC.Viewer.Video.Pipeline;

namespace OpenIPC.Viewer.Video.Tests;

public sealed class VideoSessionIntegrationTests
{
    private static IVideoEngine NewEngine() => new FfmpegVideoEngine(NullLoggerFactory.Instance);

    [SkippableFact]
    public async Task DisposeInterruptsBlockedRtspHandshake()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;

        var session = new FfmpegVideoSession(
            VideoSessionOptions.Default(new Uri($"rtsp://127.0.0.1:{port}/blocked")) with
            {
                AutoReconnect = false,
                HwAccel = HwAccelHint.None,
            },
            hwFactory: null,
            NullLogger<FfmpegVideoSession>.Instance);

        try
        {
            await session.StartAsync(CancellationToken.None);
        }
        catch (Exception ex) when (ex is NotSupportedException or DllNotFoundException)
        {
            Skip.If(true, $"FFmpeg native libraries unavailable: {ex.Message}");
        }

        using var accepted = await listener.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(3));
        var stopwatch = Stopwatch.StartNew();

        await session.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(3));

        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(3),
            $"Blocked FFmpeg worker took {stopwatch.Elapsed} to stop");
        Assert.Equal(SessionState.Idle, session.State);
    }

    [SkippableFact]
    public async Task SessionReachesPlaying_AndReceivesFrames()
    {
        Skip.IfNot(MediaMtxFixture.IsReachable(),
            "MediaMTX not running on localhost:8554 — start tools/mediamtx/docker-compose.yml first.");

        await using var session = NewEngine().CreateSession(
            VideoSessionOptions.Default(new Uri(MediaMtxFixture.TestStreamUri)));

        var playing = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var sub = session.StateChanged.Subscribe(s =>
        {
            if (s == SessionState.Playing) playing.TrySetResult(true);
            if (s == SessionState.Failed) playing.TrySetException(new Exception(session.LastError ?? "failed"));
        });

        await session.StartAsync(CancellationToken.None);

        var reachedPlaying = await Task.WhenAny(playing.Task, Task.Delay(TimeSpan.FromSeconds(15)));
        Assert.True(reachedPlaying == playing.Task, "Session never reached Playing within 15s");

        var collected = 0;
        var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var frameSub = session.Frames.Subscribe(_ =>
        {
            if (Interlocked.Increment(ref collected) >= 30)
                done.TrySetResult(true);
        });

        var got30 = await Task.WhenAny(done.Task, Task.Delay(TimeSpan.FromSeconds(10)));
        Assert.True(got30 == done.Task, $"Only got {collected} frames in 10s, expected 30");
    }
}
