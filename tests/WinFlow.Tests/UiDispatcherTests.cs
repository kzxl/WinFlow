using System;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace WinFlow.Tests
{
    public class UiDispatcherTests
    {
        [Fact]
        public void IsOnUiThread_IsTrueOnlyOnCapturedThread()
        {
            using var ui = new TestUiThread();
            var dispatcher = ui.CreateDispatcher();

            Assert.False(dispatcher.IsOnUiThread); // test thread is not the UI thread

            bool onUi = false;
            dispatcher.Send(() => onUi = dispatcher.IsOnUiThread);
            Assert.True(onUi);
        }

        [Fact]
        public async Task InvokeAsync_RunsActionOnUiThread()
        {
            using var ui = new TestUiThread();
            var dispatcher = ui.CreateDispatcher();

            int runThreadId = -1;
            await dispatcher.InvokeAsync(() => runThreadId = Thread.CurrentThread.ManagedThreadId);

            Assert.Equal(ui.ManagedThreadId, runThreadId);
        }

        [Fact]
        public async Task InvokeAsync_WithResult_ReturnsValue()
        {
            using var ui = new TestUiThread();
            var dispatcher = ui.CreateDispatcher();

            int result = await dispatcher.InvokeAsync(() => 21 * 2);

            Assert.Equal(42, result);
        }

        [Fact]
        public async Task InvokeAsync_PropagatesException()
        {
            using var ui = new TestUiThread();
            var dispatcher = ui.CreateDispatcher();

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                dispatcher.InvokeAsync(() => throw new InvalidOperationException("boom")));
        }

        [Fact]
        public void Capture_WithoutContext_Throws()
        {
            var original = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(null);
            try
            {
                Assert.Throws<InvalidOperationException>(() => UiDispatcher.Capture());
            }
            finally
            {
                SynchronizationContext.SetSynchronizationContext(original);
            }
        }
    }
}
