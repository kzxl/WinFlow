using System;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace WinFlow.Tests
{
    public class TaskExtensionsTests
    {
        [Fact]
        public async Task WithTimeout_ReturnsResult_WhenCompletesInTime()
        {
            async Task<int> Work()
            {
                await Task.Delay(20);
                return 42;
            }

            int result = await Work().WithTimeout(TimeSpan.FromSeconds(5));
            Assert.Equal(42, result);
        }

        [Fact]
        public async Task WithTimeout_Throws_WhenExceeded()
        {
            async Task<int> Work()
            {
                await Task.Delay(2000);
                return 1;
            }

            await Assert.ThrowsAsync<TimeoutException>(
                () => Work().WithTimeout(TimeSpan.FromMilliseconds(50)));
        }

        [Fact]
        public async Task WithTimeout_CancelsOperation_ViaLinkedToken()
        {
            using var cts = new CancellationTokenSource();
            bool observedCancel = false;

            async Task Work(CancellationToken ct)
            {
                try
                {
                    await Task.Delay(2000, ct);
                }
                catch (OperationCanceledException)
                {
                    observedCancel = true;
                    throw;
                }
            }

            await Assert.ThrowsAsync<TimeoutException>(
                () => Work(cts.Token).WithTimeout(TimeSpan.FromMilliseconds(50), cts));

            // Give the cancelled operation a moment to observe the token.
            await Task.Delay(100);
            Assert.True(observedCancel);
        }

        [Fact]
        public async Task SafeFireAndForget_RoutesExceptionToHandler()
        {
            Exception? captured = null;
            var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

            async Task Faulting()
            {
                await Task.Yield();
                throw new InvalidOperationException("nope");
            }

            Faulting().SafeFireAndForget(ex =>
            {
                captured = ex;
                done.TrySetResult(true);
            });

            await Task.WhenAny(done.Task, Task.Delay(2000));
            Assert.IsType<InvalidOperationException>(captured);
        }

        [Fact]
        public async Task SafeFireAndForget_IgnoresCancellation_ByDefault()
        {
            bool errorCalled = false;

            async Task Cancelled()
            {
                await Task.Yield();
                throw new OperationCanceledException();
            }

            Cancelled().SafeFireAndForget(_ => errorCalled = true);

            await Task.Delay(100);
            Assert.False(errorCalled);
        }
    }
}
