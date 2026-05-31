using System;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace WinFlow.Tests
{
    public class DebouncerThrottlerTests
    {
        [Fact]
        public async Task Debouncer_OnlyFiresOnceAfterQuietPeriod()
        {
            using var ui = new TestUiThread();
            var dispatcher = ui.CreateDispatcher();

            int fireCount = 0;
            string? lastValue = null;
            using var debouncer = new Debouncer(dispatcher, TimeSpan.FromMilliseconds(80));

            // Rapid-fire 5 invocations; only the last should survive.
            for (int i = 1; i <= 5; i++)
            {
                int captured = i;
                debouncer.Invoke(() =>
                {
                    Interlocked.Increment(ref fireCount);
                    lastValue = "v" + captured;
                });
                await Task.Delay(10);
            }

            await Task.Delay(250);

            Assert.Equal(1, fireCount);
            Assert.Equal("v5", lastValue);
        }

        [Fact]
        public async Task Debouncer_Cancel_PreventsCallback()
        {
            using var ui = new TestUiThread();
            var dispatcher = ui.CreateDispatcher();

            int fireCount = 0;
            using var debouncer = new Debouncer(dispatcher, TimeSpan.FromMilliseconds(80));

            debouncer.Invoke(() => Interlocked.Increment(ref fireCount));
            debouncer.Cancel();

            await Task.Delay(200);

            Assert.Equal(0, fireCount);
        }

        [Fact]
        public async Task Throttler_FiresLeadingThenDropsDuringCooldown()
        {
            using var ui = new TestUiThread();
            var dispatcher = ui.CreateDispatcher();

            int fireCount = 0;
            var throttler = new Throttler(dispatcher, TimeSpan.FromMilliseconds(100));

            bool first = throttler.Invoke(() => Interlocked.Increment(ref fireCount));
            bool second = throttler.Invoke(() => Interlocked.Increment(ref fireCount));
            bool third = throttler.Invoke(() => Interlocked.Increment(ref fireCount));

            Assert.True(first);
            Assert.False(second);
            Assert.False(third);

            await Task.Delay(150); // let cooldown expire
            bool fourth = throttler.Invoke(() => Interlocked.Increment(ref fireCount));
            Assert.True(fourth);

            await Task.Delay(50);
            Assert.Equal(2, fireCount);
        }
    }
}
