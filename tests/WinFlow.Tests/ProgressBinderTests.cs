using System;
using System.Collections.Generic;
using System.Threading;
using System.Windows.Forms;
using Xunit;

namespace WinFlow.Tests
{
    public class ProgressBinderTests
    {
        [Fact]
        public void ProgressBinder_ClampsPercentAndUpdatesLabel()
        {
            using var ui = new TestUiThread();
            var dispatcher = ui.CreateDispatcher();
            using var bar = new ProgressBar { Minimum = 0, Maximum = 100 };
            using var label = new Label();
            var received = new List<ProgressSnapshot>();

            using var binding = ProgressBinder.Bind(bar, label, s => received.Add(s), TimeSpan.Zero, dispatcher);

            binding.Report(ProgressSnapshot.FromPercent(150, "Over"));
            binding.Flush();
            dispatcher.Send(() => { });

            Assert.Equal(100, bar.Value);
            Assert.Equal("Over", label.Text);
            Assert.NotEqual(ProgressBarStyle.Marquee, bar.Style);
            Assert.NotEmpty(received);

            binding.Report(ProgressSnapshot.FromPercent(42));
            binding.Flush();
            dispatcher.Send(() => { });
            Assert.Equal(42, bar.Value);
            Assert.Equal("Over", label.Text); // null StatusText leaves label unchanged.
        }

        [Fact]
        public void ProgressBinder_IndeterminateSwitchesToMarquee()
        {
            using var ui = new TestUiThread();
            var dispatcher = ui.CreateDispatcher();
            using var bar = new ProgressBar { Minimum = 0, Maximum = 100 };

            using var binding = ProgressBinder.Bind(bar, minInterval: TimeSpan.Zero, dispatcher: dispatcher);
            binding.Report(ProgressSnapshot.Indeterminate("Working"));
            binding.Flush();
            dispatcher.Send(() => { });

            Assert.Equal(ProgressBarStyle.Marquee, bar.Style);

            binding.Report(ProgressSnapshot.FromPercent(25));
            binding.Flush();
            dispatcher.Send(() => { });

            Assert.Equal(ProgressBarStyle.Continuous, bar.Style);
            Assert.Equal(25, bar.Value);
        }

        [Fact]
        public void ProgressBinder_CoalescesHighFrequencyReports()
        {
            using var ui = new TestUiThread();
            var dispatcher = ui.CreateDispatcher();
            int deliveryCount = 0;
            ProgressSnapshot last = default;

            using var binding = ProgressBinder.Bind(
                progressBar: null,
                statusLabel: null,
                callback: s =>
                {
                    Interlocked.Increment(ref deliveryCount);
                    last = s;
                },
                minInterval: TimeSpan.FromMilliseconds(200),
                dispatcher: dispatcher);

            for (int i = 0; i <= 500; i++)
            {
                binding.Report(ProgressSnapshot.FromPercent(i % 101));
            }
            binding.Flush();
            dispatcher.Send(() => { });

            Assert.True(deliveryCount < 50);
            Assert.Equal(500 % 101, last.Percent);
        }

        [Fact]
        public void ProgressBinder_SafeWhenControlsDisposed()
        {
            using var ui = new TestUiThread();
            var dispatcher = ui.CreateDispatcher();
            var bar = new ProgressBar();
            var label = new Label();

            using var binding = ProgressBinder.Bind(bar, label, minInterval: TimeSpan.Zero, dispatcher: dispatcher);
            bar.Dispose();
            label.Dispose();

            binding.Report(ProgressSnapshot.FromPercent(50, "After dispose"));
            binding.Flush();
            dispatcher.Send(() => { }); // Must not throw ObjectDisposedException.
        }

        [Fact]
        public void ProgressBinder_RequiresAtLeastOneTarget()
        {
            using var ui = new TestUiThread();
            var dispatcher = ui.CreateDispatcher();

            Assert.Throws<ArgumentException>(() => ProgressBinder.Bind(null, null, null, dispatcher: dispatcher));
        }

        [Fact]
        public void ProgressSnapshot_EqualityAndFactories()
        {
            var a = ProgressSnapshot.FromPercent(50, "Half");
            var b = new ProgressSnapshot(50, "Half");
            var status = ProgressSnapshot.Status("Only text");

            Assert.Equal(a, b);
            Assert.Equal(a.GetHashCode(), b.GetHashCode());
            Assert.Null(status.Percent);
            Assert.Equal("Only text", status.StatusText);
        }
    }
}
