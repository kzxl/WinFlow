using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace WinFlow.Tests
{
    public class ThrottledProgressTests
    {
        [Fact]
        public async Task Report_CoalescesRapidUpdates()
        {
            using var ui = new TestUiThread();
            var dispatcher = ui.CreateDispatcher();

            var received = new List<int>();
            var sync = new object();

            using var progress = new ThrottledProgress<int>(
                dispatcher,
                value => { lock (sync) received.Add(value); },
                TimeSpan.FromMilliseconds(50));

            // Fire a burst far faster than the 50ms interval.
            for (int i = 1; i <= 1000; i++)
            {
                ((IProgress<int>)progress).Report(i);
            }

            // Wait long enough for the trailing delivery to fire.
            await Task.Delay(200);
            progress.Flush();

            lock (sync)
            {
                // Must be far fewer than 1000 deliveries (coalesced)...
                Assert.True(received.Count < 50, $"Expected heavy coalescing, got {received.Count} deliveries.");
                // ...and the final value must be present.
                Assert.Equal(1000, received[received.Count - 1]);
            }
        }

        [Fact]
        public async Task Report_DeliveredOnUiThread()
        {
            using var ui = new TestUiThread();
            var dispatcher = ui.CreateDispatcher();

            int deliveryThreadId = -1;
            var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

            using var progress = new ThrottledProgress<int>(
                dispatcher,
                _ =>
                {
                    deliveryThreadId = Thread.CurrentThread.ManagedThreadId;
                    done.TrySetResult(true);
                });

            ((IProgress<int>)progress).Report(1);
            await Task.WhenAny(done.Task, Task.Delay(2000));

            Assert.Equal(ui.ManagedThreadId, deliveryThreadId);
        }

        [Fact]
        public void Flush_DeliversFinalValueSynchronously()
        {
            using var ui = new TestUiThread();
            var dispatcher = ui.CreateDispatcher();

            int last = -1;
            using var progress = new ThrottledProgress<int>(
                dispatcher,
                value => last = value,
                TimeSpan.FromSeconds(10)); // long interval so only Flush delivers

            ((IProgress<int>)progress).Report(7);
            ((IProgress<int>)progress).Report(8);
            progress.Flush();

            Assert.Equal(8, last);
        }
    }
}
