using System;
using System.Threading;
using System.Threading.Tasks;

namespace WinFlow
{
    /// <summary>
    /// Extensions for working with <see cref="Task"/> safely from UI code.
    /// </summary>
    public static class TaskExtensions
    {
        /// <summary>
        /// Awaits a task without forcing the caller to do so, while ensuring exceptions are not
        /// silently lost. This is the safe alternative to discarding a task or using
        /// <c>async void</c>: faults are routed to <paramref name="onError"/> (or rethrown on the
        /// thread pool if no handler is given) instead of vanishing.
        /// <para>
        /// Cancellation (<see cref="OperationCanceledException"/>) is ignored by default.
        /// </para>
        /// </summary>
        public static void SafeFireAndForget(
            this Task task,
            Action<Exception>? onError = null,
            bool ignoreCancellation = true)
        {
            if (task == null) throw new ArgumentNullException(nameof(task));
            _ = AwaitAndReport(task, onError, ignoreCancellation);
        }

        private static async Task AwaitAndReport(Task task, Action<Exception>? onError, bool ignoreCancellation)
        {
            try
            {
                await task.ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ignoreCancellation)
            {
                // Intentionally ignored.
            }
            catch (Exception ex)
            {
                if (onError != null)
                {
                    onError(ex);
                }
                else
                {
                    // No handler: surface on the thread pool so it isn't swallowed.
                    ThreadPool.QueueUserWorkItem(_ =>
                        throw new InvalidOperationException(
                            "Unhandled exception in SafeFireAndForget task.", ex));
                }
            }
        }

        /// <summary>
        /// Returns a task that completes with the original result, or throws
        /// <see cref="TimeoutException"/> if <paramref name="timeout"/> elapses first.
        /// The underlying operation is cancelled when the timeout fires if it observes
        /// the linked token; pass <paramref name="linkedToken"/> for cooperative cancellation.
        /// </summary>
        public static async Task<T> WithTimeout<T>(
            this Task<T> task,
            TimeSpan timeout,
            CancellationTokenSource? linkedToken = null)
        {
            if (task == null) throw new ArgumentNullException(nameof(task));

            using var delayCts = new CancellationTokenSource();
            var delayTask = Task.Delay(timeout, delayCts.Token);

            var winner = await Task.WhenAny(task, delayTask).ConfigureAwait(false);
            if (winner == task)
            {
                delayCts.Cancel(); // stop the timer
                return await task.ConfigureAwait(false);
            }

            // Timed out: request cancellation of the operation if a source was provided.
            linkedToken?.Cancel();
            throw new TimeoutException($"Operation timed out after {timeout.TotalMilliseconds:0} ms.");
        }

        /// <summary>
        /// Non-generic <see cref="WithTimeout{T}"/>.
        /// </summary>
        public static async Task WithTimeout(
            this Task task,
            TimeSpan timeout,
            CancellationTokenSource? linkedToken = null)
        {
            if (task == null) throw new ArgumentNullException(nameof(task));

            using var delayCts = new CancellationTokenSource();
            var delayTask = Task.Delay(timeout, delayCts.Token);

            var winner = await Task.WhenAny(task, delayTask).ConfigureAwait(false);
            if (winner == task)
            {
                delayCts.Cancel();
                await task.ConfigureAwait(false);
                return;
            }

            linkedToken?.Cancel();
            throw new TimeoutException($"Operation timed out after {timeout.TotalMilliseconds:0} ms.");
        }
    }
}
