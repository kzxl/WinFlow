using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Xunit;

namespace WinFlow.Tests
{
    public class ControlExtensionsAndAdaptersTests
    {
        private sealed class CustomGridControl : Control { }

        private sealed class RecordingAdapter : IBatchUpdateAdapter
        {
            private readonly Type _targetType;
            public int BeginCount;
            public int EndCount;
            public readonly List<string> Events = new();

            public RecordingAdapter(Type targetType, string tag = "")
            {
                _targetType = targetType;
                Tag = tag;
            }

            public string Tag { get; }

            public bool CanHandle(Control control) => _targetType.IsInstanceOfType(control);

            public void BeginUpdate(Control control)
            {
                Interlocked.Increment(ref BeginCount);
                Events.Add($"begin:{Tag}");
            }

            public void EndUpdate(Control control)
            {
                Interlocked.Increment(ref EndCount);
                Events.Add($"end:{Tag}");
            }
        }

        [Fact]
        public void BatchUpdate_InvokesRegisteredAdapter_AndUnregistersCleanly()
        {
            var adapter = new RecordingAdapter(typeof(CustomGridControl), "custom");
            ControlExtensions.RegisterBatchUpdateAdapter(adapter);
            try
            {
                using var control = new CustomGridControl();
                bool bodyRan = false;

                control.BatchUpdate(_ => bodyRan = true);

                Assert.True(bodyRan);
                Assert.Equal(1, adapter.BeginCount);
                Assert.Equal(1, adapter.EndCount);
                Assert.Equal(new[] { "begin:custom", "end:custom" }, adapter.Events);

                Assert.True(ControlExtensions.UnregisterBatchUpdateAdapter(adapter));
                Assert.False(ControlExtensions.UnregisterBatchUpdateAdapter(adapter));

                control.BatchUpdate(_ => { });
                Assert.Equal(1, adapter.BeginCount);
                Assert.Equal(1, adapter.EndCount);
            }
            finally
            {
                ControlExtensions.UnregisterBatchUpdateAdapter(adapter);
            }
        }

        [Fact]
        public void BatchUpdate_CallsEndUpdate_WhenBodyThrows()
        {
            var adapter = new RecordingAdapter(typeof(CustomGridControl), "throw");
            ControlExtensions.RegisterBatchUpdateAdapter(adapter);
            try
            {
                using var control = new CustomGridControl();

                Assert.Throws<InvalidOperationException>(() =>
                    control.BatchUpdate(_ => throw new InvalidOperationException("boom")));

                Assert.Equal(1, adapter.BeginCount);
                Assert.Equal(1, adapter.EndCount);
            }
            finally
            {
                ControlExtensions.UnregisterBatchUpdateAdapter(adapter);
            }
        }

        [Fact]
        public void BatchUpdate_NewestRegisteredAdapterWins()
        {
            var first = new RecordingAdapter(typeof(CustomGridControl), "first");
            var second = new RecordingAdapter(typeof(CustomGridControl), "second");
            ControlExtensions.RegisterBatchUpdateAdapter(first);
            ControlExtensions.RegisterBatchUpdateAdapter(second);
            try
            {
                using var control = new CustomGridControl();
                control.BatchUpdate(_ => { });

                Assert.Equal(0, first.BeginCount);
                Assert.Equal(1, second.BeginCount);
                Assert.Equal(1, second.EndCount);
            }
            finally
            {
                ControlExtensions.UnregisterBatchUpdateAdapter(first);
                ControlExtensions.UnregisterBatchUpdateAdapter(second);
            }
        }

        [Fact]
        public void RegisterBatchUpdateAdapter_IsIdempotentAndThreadSafe()
        {
            var adapters = new RecordingAdapter[8];
            for (int i = 0; i < adapters.Length; i++)
                adapters[i] = new RecordingAdapter(typeof(CustomGridControl), i.ToString());

            try
            {
                Parallel.For(0, 100, i =>
                {
                    var a = adapters[i % adapters.Length];
                    ControlExtensions.RegisterBatchUpdateAdapter(a);
                    ControlExtensions.RegisterBatchUpdateAdapter(a);
                    using var c = new CustomGridControl();
                    c.BatchUpdate(_ => { });
                    ControlExtensions.UnregisterBatchUpdateAdapter(a);
                });
            }
            finally
            {
                foreach (var a in adapters)
                    ControlExtensions.UnregisterBatchUpdateAdapter(a);
            }
        }

        [Fact]
        public void BatchUpdate_SkipsDisposedControl()
        {
            var control = new ListBox();
            control.Dispose();
            bool ran = false;

            control.BatchUpdate(_ => ran = true);

            Assert.False(ran);
        }

        [Fact]
        public void AddRangeBatched_ListBox_AddsAllItems()
        {
            using var listBox = new ListBox();
            listBox.AddRangeBatched(new object[] { "a", "b", "c" });

            Assert.Equal(3, listBox.Items.Count);
        }

        [Fact]
        public void AddRangeBatched_ListView_AddsAllItems()
        {
            using var listView = new ListView();
            listView.AddRangeBatched(new[] { new ListViewItem("one"), new ListViewItem("two") });

            Assert.Equal(2, listView.Items.Count);
        }

        [Fact]
        public async Task RunDisabledAsync_DisablesDuringExecutionAndRestores()
        {
            using var button = new Button { Enabled = true };
            bool enabledInside = true;

            await button.RunDisabledAsync(async () =>
            {
                enabledInside = button.Enabled;
                await Task.Yield();
            });

            Assert.False(enabledInside);
            Assert.True(button.Enabled);
        }

        [Fact]
        public async Task RunDisabledAsync_RestoresEnabledOnException()
        {
            using var button = new Button { Enabled = true };

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                button.RunDisabledAsync(() => throw new InvalidOperationException("err")));

            Assert.True(button.Enabled);
        }

        [Fact]
        public async Task RunDisabledAsync_DoesNotThrowWhenDisposedMidFlight()
        {
            var button = new Button { Enabled = true };
            var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

            var run = button.RunDisabledAsync(async _ =>
            {
                await gate.Task.ConfigureAwait(true);
            }, CancellationToken.None);

            button.Dispose();
            gate.SetResult(true);

            await run; // Must not throw ObjectDisposedException.
        }

        [Fact]
        public async Task RunDisabledAsync_SkipsAlreadyDisposedControl()
        {
            var button = new Button();
            button.Dispose();
            bool ran = false;

            await button.RunDisabledAsync(() =>
            {
                ran = true;
                return Task.CompletedTask;
            });

            Assert.False(ran);
        }

        [Fact]
        public async Task RunDisabledAsync_PropagatesCancellationToken()
        {
            using var button = new Button { Enabled = true };
            using var cts = new CancellationTokenSource();
            CancellationToken observed = CancellationToken.None;

            await button.RunDisabledAsync(ct =>
            {
                observed = ct;
                return Task.CompletedTask;
            }, cts.Token);

            Assert.Equal(cts.Token, observed);
            Assert.True(button.Enabled);
        }
    }
}
