using System;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace WinFlow.Tests
{
    public class AsyncCommandTests
    {
        [Fact]
        public async Task ExecuteAsync_IgnoresReentrantCalls()
        {
            int executionCount = 0;
            var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

            var command = new AsyncCommand(async _ =>
            {
                Interlocked.Increment(ref executionCount);
                await gate.Task.ConfigureAwait(false);
            });

            var first = command.ExecuteAsync();
            // Second call while first is still running must be ignored.
            var second = command.ExecuteAsync();
            await second; // returns immediately

            Assert.True(command.IsRunning);
            Assert.Equal(1, executionCount);

            gate.SetResult(true);
            await first;

            Assert.False(command.IsRunning);
            Assert.Equal(1, executionCount);
        }

        [Fact]
        public async Task ExecuteAsync_CanRunAgainAfterCompletion()
        {
            int executionCount = 0;
            var command = new AsyncCommand(async _ =>
            {
                Interlocked.Increment(ref executionCount);
                await Task.Yield();
            });

            await command.ExecuteAsync();
            await command.ExecuteAsync();

            Assert.Equal(2, executionCount);
        }

        [Fact]
        public async Task CanExecuteChanged_RaisedOnStartAndCompletion()
        {
            int changeCount = 0;
            var command = new AsyncCommand(async _ => await Task.Yield());
            command.CanExecuteChanged += (_, _) => Interlocked.Increment(ref changeCount);

            await command.ExecuteAsync();

            // Once when entering running state, once when leaving.
            Assert.Equal(2, changeCount);
        }

        [Fact]
        public async Task Cancel_CancelsRunningOperation()
        {
            bool canceledObserved = false;
            var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

            var command = new AsyncCommand(async token =>
            {
                started.SetResult(true);
                try
                {
                    await Task.Delay(Timeout.Infinite, token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    canceledObserved = true;
                    throw;
                }
            });

            var run = command.ExecuteAsync();
            await started.Task;
            command.Cancel();
            await run;

            Assert.True(canceledObserved);
            Assert.False(command.IsRunning);
        }

        [Fact]
        public async Task Error_EventReceivesException()
        {
            Exception? captured = null;
            var command = new AsyncCommand(_ => throw new InvalidOperationException("fail"));
            command.Error += (_, e) => captured = e.Exception;

            await command.ExecuteAsync();

            Assert.IsType<InvalidOperationException>(captured);
        }

        [Fact]
        public async Task Error_WithoutHandler_Rethrows()
        {
            var command = new AsyncCommand(_ => throw new InvalidOperationException("fail"));

            await Assert.ThrowsAsync<InvalidOperationException>(() => command.ExecuteAsync());
        }
    }
}
