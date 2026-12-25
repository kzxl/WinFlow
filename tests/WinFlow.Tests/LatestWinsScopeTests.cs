using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace WinFlow.Tests
{
    public class LatestWinsScopeTests
    {
        [Fact]
        public void Begin_SupersedesPreviousLeaseAndCancelsToken()
        {
            using var scope = new LatestWinsScope();

            using var first = scope.Begin();
            Assert.True(first.IsLatest);
            Assert.False(first.Token.IsCancellationRequested);

            using var second = scope.Begin();
            Assert.False(first.IsLatest);
            Assert.True(first.Token.IsCancellationRequested);
            Assert.True(second.IsLatest);
            Assert.False(second.Token.IsCancellationRequested);
            Assert.True(second.Generation > first.Generation);
        }

        [Fact]
        public async Task RunAsync_DiscardsStaleResultThatIgnoresCancellation()
        {
            using var scope = new LatestWinsScope();
            var applied = new List<string>();
            var firstGate = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            var secondGate = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);

            var firstTask = scope.RunAsync(
                _ => firstGate.Task,
                r => applied.Add(r));

            var secondTask = scope.RunAsync(
                _ => secondGate.Task,
                r => applied.Add(r));

            secondGate.SetResult("second");
            Assert.True(await secondTask);

            firstGate.SetResult("first-stale");
            Assert.False(await firstTask);

            Assert.Equal(new[] { "second" }, applied);
        }

        [Fact]
        public async Task RunAsync_SwallowsCancellationWhenSuperseded()
        {
            using var scope = new LatestWinsScope();
            var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

            var firstTask = scope.RunAsync(async ct =>
            {
                started.SetResult(true);
                await Task.Delay(Timeout.Infinite, ct).ConfigureAwait(false);
                return "never";
            }, _ => throw new InvalidOperationException("Should not apply stale result"));

            await started.Task;
            scope.CancelCurrent();

            Assert.False(await firstTask);
        }

        [Fact]
        public async Task RunAsync_PropagatesNonCancellationException()
        {
            using var scope = new LatestWinsScope();

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                scope.RunAsync(async _ =>
                {
                    await Task.Yield();
                    throw new InvalidOperationException("boom");
                }));
        }

        [Fact]
        public async Task RunAsync_WithDispatcher_AppliesOnUiThread()
        {
            using var ui = new TestUiThread();
            var dispatcher = ui.CreateDispatcher();
            using var scope = new LatestWinsScope();
            int observedThread = -1;
            string? observedValue = null;

            bool applied = await scope.RunAsync(
                async _ =>
                {
                    await Task.Yield();
                    return "ok";
                },
                value =>
                {
                    observedThread = Thread.CurrentThread.ManagedThreadId;
                    observedValue = value;
                },
                dispatcher: dispatcher);

            Assert.True(applied);
            Assert.Equal(ui.ManagedThreadId, observedThread);
            Assert.Equal("ok", observedValue);
        }

        [Fact]
        public void Dispose_CancelsActiveOperationAndThrowsOnNewBegin()
        {
            var scope = new LatestWinsScope();
            using var lease = scope.Begin();

            scope.Dispose();

            Assert.True(lease.Token.IsCancellationRequested);
            Assert.Throws<ObjectDisposedException>(() => scope.Begin());
        }
    }
}
