using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Xunit;

namespace WinFlow.Tests
{
    public class ReviewRegressionTests
    {
        [Fact]
        public async Task AsyncDebouncer_Cancel_InvalidatesInFlightResult_AndDoesNotDisposeTokenPrematurely()
        {
            using var ui = new TestUiThread();
            var dispatcher = ui.CreateDispatcher();
            var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            var results = new List<string>();
            var errors = new List<Exception>();

            using var debouncer = new AsyncDebouncer<string, string>(
                dispatcher,
                TimeSpan.FromMilliseconds(10),
                async (_, ct) =>
                {
                    started.SetResult(true);
                    var value = await release.Task.ConfigureAwait(false);
                    // Registering on the token after Cancel() must not throw ObjectDisposedException (net462 fix).
                    using (ct.Register(() => { })) { }
                    return value;
                },
                r => results.Add(r),
                ex => errors.Add(ex));

            debouncer.Invoke("query-1");
            await started.Task;

            debouncer.Cancel();
            release.SetResult("stale-result");

            await Task.Delay(50);
            dispatcher.Send(() => { });

            Assert.Empty(results);
            Assert.Empty(errors);
        }

        [Fact]
        public void ThrottledProgress_FlushAfterDispose_IsNoOp()
        {
            using var ui = new TestUiThread();
            var dispatcher = ui.CreateDispatcher();
            int count = 0;

            var progress = new ThrottledProgress<int>(dispatcher, _ => Interlocked.Increment(ref count), TimeSpan.FromMilliseconds(50));
            ((IProgress<int>)progress).Report(1);
            progress.Flush();
            progress.Dispose();

            progress.Flush(); // Must not throw or deliver after dispose.
            Assert.Equal(1, count);
        }

        [Fact]
        public void ThrottledProgress_InlineReportOnUiThread_DoesNotHoldLockDuringCallback()
        {
            using var ui = new TestUiThread();
            var dispatcher = ui.CreateDispatcher();
            int count = 0;

            dispatcher.Send(() =>
            {
                ThrottledProgress<int>? progress = null;
                progress = new ThrottledProgress<int>(dispatcher, v =>
                {
                    count++;
                    // Calling Dispose/Report from inside callback on UI thread must not deadlock.
                    if (v == 1)
                        progress!.Dispose();
                }, TimeSpan.Zero);

                ((IProgress<int>)progress).Report(1);
            });

            Assert.Equal(1, count);
        }

        [Fact]
        public void ControlLifetime_DisposesAllTrackedItems_EvenWhenOneThrows()
        {
            using var control = new Panel();
            using var lifetime = ControlLifetime.Attach(control);
            bool remainingDisposed = false;
            bool actionRan = false;

            lifetime.Register(() => actionRan = true);
            lifetime.Track(new DelegateDisposable(() => remainingDisposed = true));
            lifetime.Track(new DelegateDisposable(() => throw new InvalidOperationException("cleanup boom")));

            Assert.Throws<AggregateException>(() => lifetime.End());
            Assert.True(lifetime.Token.IsCancellationRequested);
            Assert.True(remainingDisposed);
            Assert.True(actionRan);
        }

        [Fact]
        public async Task ControlLifetime_ConcurrentEndAndDispose_AlwaysCancelsToken()
        {
            for (int i = 0; i < 20; i++)
            {
                using var control = new Panel();
                var lifetime = ControlLifetime.Attach(control);
                var t1 = Task.Run(() => lifetime.End());
                var t2 = Task.Run(() => lifetime.Dispose());
                await Task.WhenAll(t1, t2);
                Assert.True(lifetime.IsEnded);
                Assert.True(lifetime.Token.IsCancellationRequested);
            }
        }

        private sealed class DelegateDisposable : IDisposable
        {
            private readonly Action _action;
            public DelegateDisposable(Action action) => _action = action;
            public void Dispose() => _action();
        }
    }
}
