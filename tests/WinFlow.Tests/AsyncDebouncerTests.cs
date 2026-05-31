using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace WinFlow.Tests
{
    public class AsyncDebouncerTests
    {
        [Fact]
        public async Task OnlyLatestInput_Runs_AfterQuietPeriod()
        {
            using var ui = new TestUiThread();
            var dispatcher = ui.CreateDispatcher();

            var ranInputs = new List<string>();
            var results = new List<string>();
            var sync = new object();

            using var debouncer = new AsyncDebouncer<string, string>(
                dispatcher,
                TimeSpan.FromMilliseconds(80),
                async (input, ct) =>
                {
                    lock (sync) ranInputs.Add(input);
                    await Task.Delay(10, ct);
                    return "result:" + input;
                },
                result => { lock (sync) results.Add(result); });

            debouncer.Invoke("a");
            await Task.Delay(10);
            debouncer.Invoke("ab");
            await Task.Delay(10);
            debouncer.Invoke("abc");

            await Task.Delay(300);

            lock (sync)
            {
                Assert.Single(ranInputs);
                Assert.Equal("abc", ranInputs[0]);
                Assert.Single(results);
                Assert.Equal("result:abc", results[0]);
            }
        }

        [Fact]
        public async Task StaleResult_FromSlowEarlierRequest_IsDropped()
        {
            using var ui = new TestUiThread();
            var dispatcher = ui.CreateDispatcher();

            var published = new List<string>();
            var sync = new object();

            // First call is slow (200ms), second is fast (10ms). The fast/newer one must win,
            // and the slow/older one must never overwrite it.
            using var debouncer = new AsyncDebouncer<string, string>(
                dispatcher,
                TimeSpan.FromMilliseconds(20),
                async (input, ct) =>
                {
                    int delay = input == "slow" ? 200 : 10;
                    await Task.Delay(delay, ct);
                    return input;
                },
                result => { lock (sync) published.Add(result); });

            debouncer.Invoke("slow");
            await Task.Delay(40);   // let "slow" pass the debounce window and start running
            debouncer.Invoke("fast");

            await Task.Delay(500);  // wait for both to finish

            lock (sync)
            {
                // "slow" was cancelled/superseded; only "fast" should be published.
                Assert.Contains("fast", published);
                Assert.DoesNotContain("slow", published);
            }
        }

        [Fact]
        public async Task Error_IsRoutedToErrorCallback()
        {
            using var ui = new TestUiThread();
            var dispatcher = ui.CreateDispatcher();

            Exception? captured = null;
            var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

            using var debouncer = new AsyncDebouncer<string, string>(
                dispatcher,
                TimeSpan.FromMilliseconds(20),
                (input, ct) => throw new InvalidOperationException("boom"),
                _ => { },
                onError: ex => { captured = ex; done.TrySetResult(true); });

            debouncer.Invoke("x");
            await Task.WhenAny(done.Task, Task.Delay(2000));

            Assert.IsType<InvalidOperationException>(captured);
        }

        [Fact]
        public async Task Cancel_PreventsPendingRequest()
        {
            using var ui = new TestUiThread();
            var dispatcher = ui.CreateDispatcher();

            int ran = 0;
            using var debouncer = new AsyncDebouncer<string, string>(
                dispatcher,
                TimeSpan.FromMilliseconds(80),
                async (input, ct) => { Interlocked.Increment(ref ran); await Task.Yield(); return input; },
                _ => { });

            debouncer.Invoke("x");
            debouncer.Cancel();

            await Task.Delay(200);
            Assert.Equal(0, ran);
        }
    }
}
