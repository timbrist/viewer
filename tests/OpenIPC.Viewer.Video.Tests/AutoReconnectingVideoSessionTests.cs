using System.Reactive.Subjects;
using Microsoft.Extensions.Logging.Abstractions;
using OpenIPC.Viewer.Core.Video;
using OpenIPC.Viewer.Video.Pipeline;

namespace OpenIPC.Viewer.Video.Tests;

public sealed class AutoReconnectingVideoSessionTests
{
    [Fact]
    public async Task DoesNotCreateReplacementUntilPreviousSessionHasStopped()
    {
        var first = new ControllableSession();
        var second = new ControllableSession();
        var created = 0;

        await using var session = new AutoReconnectingVideoSession(
            () => Interlocked.Increment(ref created) == 1 ? first : second,
            NullLogger<AutoReconnectingVideoSession>.Instance);

        await session.StartAsync(CancellationToken.None);
        await WaitUntilAsync(() => first.Started);

        first.Fail("stream stalled");
        await first.DisposeStarted.Task.WaitAsync(TimeSpan.FromSeconds(2));

        await Task.Delay(TimeSpan.FromMilliseconds(1200));
        Assert.Equal(1, Volatile.Read(ref created));

        first.AllowDispose();
        await WaitUntilAsync(() => Volatile.Read(ref created) == 2, TimeSpan.FromSeconds(4));
        Assert.True(second.Started);
        second.AllowDispose();
    }

    [Fact]
    public async Task StopsReconnectLoopWhenPreviousSessionCannotStop()
    {
        var first = new ControllableSession { DisposeError = new TimeoutException("worker still alive") };
        var created = 0;

        await using var session = new AutoReconnectingVideoSession(
            () =>
            {
                Interlocked.Increment(ref created);
                return first;
            },
            NullLogger<AutoReconnectingVideoSession>.Instance);

        await session.StartAsync(CancellationToken.None);
        await WaitUntilAsync(() => first.Started);

        first.Fail("stream stalled");
        await WaitUntilAsync(() => session.State == SessionState.Failed);
        await Task.Delay(TimeSpan.FromMilliseconds(1200));

        Assert.Equal(1, Volatile.Read(ref created));
        Assert.Equal("worker still alive", session.LastError);

        // The wrapper intentionally retains the failed inner session. Make its
        // second, final disposal succeed so test cleanup can complete.
        first.DisposeError = null;
        first.AllowDispose();
    }

    private static async Task WaitUntilAsync(Func<bool> condition, TimeSpan? timeout = null)
    {
        using var cts = new CancellationTokenSource(timeout ?? TimeSpan.FromSeconds(2));
        while (!condition())
            await Task.Delay(10, cts.Token);
    }

    private sealed class ControllableSession : IVideoSession
    {
        private readonly Subject<SessionState> _states = new();
        private readonly Subject<VideoFrame> _frames = new();
        private readonly Subject<AudioFrame> _audio = new();
        private readonly Subject<SessionTelemetry> _telemetry = new();
        private readonly TaskCompletionSource _allowDispose = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public bool Started { get; private set; }
        public Exception? DisposeError { get; set; }
        public TaskCompletionSource DisposeStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public SessionState State { get; private set; } = SessionState.Idle;
        public string? LastError { get; private set; }
        public IObservable<SessionState> StateChanged => _states;
        public IObservable<VideoFrame> Frames => _frames;
        public IObservable<AudioFrame> AudioFrames => _audio;
        public IObservable<SessionTelemetry> Telemetry => _telemetry;

        public Task StartAsync(CancellationToken ct)
        {
            Started = true;
            State = SessionState.Playing;
            _states.OnNext(State);
            return Task.CompletedTask;
        }

        public void Fail(string error)
        {
            LastError = error;
            State = SessionState.Failed;
            _states.OnNext(State);
        }

        public void AllowDispose() => _allowDispose.TrySetResult();

        public async ValueTask DisposeAsync()
        {
            DisposeStarted.TrySetResult();
            if (DisposeError is { } error)
                throw error;
            await _allowDispose.Task.ConfigureAwait(false);
        }

        public Task<byte[]> SnapshotAsync(SnapshotFormat format, CancellationToken ct) =>
            Task.FromResult(Array.Empty<byte>());

        public void SetAudioEnabled(bool enabled) { }
        public void PauseDecode() { }
        public void Resume() { }
    }
}
