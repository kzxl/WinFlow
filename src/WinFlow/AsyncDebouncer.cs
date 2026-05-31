using System;
using System.Threading;
using System.Threading.Tasks;

namespace WinFlow
{
    /// <summary>
    /// Debounces an asynchronous, parameterized operation (typically search-as-you-type)
    /// and guarantees three things that a naive implementation gets wrong:
    /// <list type="number">
    ///   <item>Only the latest request runs after a quiet period (debounce).</item>
    ///   <item>The previous in-flight request is cancelled when a new one starts.</item>
    ///   <item>A slow earlier request can never overwrite the result of a newer one
    ///         (stale-result / out-of-order protection).</item>
    /// </list>
    /// The success and error callbacks are marshalled to the UI thread.
    /// </summary>
    /// <typeparam name="TInput">Type of the query input (e.g. the search text).</typeparam>
    /// <typeparam name="TResult">Type of the operation result.</typeparam>
    public sealed class AsyncDebouncer<TInput, TResult> : IDisposable
    {
        private readonly UiDispatcher _dispatcher;
        private readonly TimeSpan _delay;
        private readonly Func<TInput, CancellationToken, Task<TResult>> _operation;
        private readonly Action<TResult> _onResult;
        private readonly Action<Exception>? _onError;

        private readonly object _gate = new object();
        private Timer? _timer;
        private TInput _pendingInput = default!;
        private bool _hasPending;
        private long _generation;             // increments per accepted request
        private CancellationTokenSource? _inFlightCts;
        private bool _disposed;

        /// <summary>Creates an async debouncer.</summary>
        /// <param name="dispatcher">Dispatcher used to marshal callbacks to the UI thread.</param>
        /// <param name="delay">Quiet period before the operation runs.</param>
        /// <param name="operation">The async operation; receives the input and a cancellation token.</param>
        /// <param name="onResult">Invoked on the UI thread with the result of the latest request only.</param>
        /// <param name="onError">Optional; invoked on the UI thread if the latest request faults.</param>
        public AsyncDebouncer(
            UiDispatcher dispatcher,
            TimeSpan delay,
            Func<TInput, CancellationToken, Task<TResult>> operation,
            Action<TResult> onResult,
            Action<Exception>? onError = null)
        {
            _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
            _operation = operation ?? throw new ArgumentNullException(nameof(operation));
            _onResult = onResult ?? throw new ArgumentNullException(nameof(onResult));
            _onError = onError;
            if (delay < TimeSpan.Zero)
                throw new ArgumentOutOfRangeException(nameof(delay), "Delay cannot be negative.");
            _delay = delay;
        }

        /// <summary>
        /// Queues a request with the given input. Restarts the debounce window; only the most
        /// recent input survives.
        /// </summary>
        public void Invoke(TInput input)
        {
            lock (_gate)
            {
                if (_disposed) return;
                _pendingInput = input;
                _hasPending = true;

                if (_timer == null)
                    _timer = new Timer(OnTimerElapsed, null, _delay, Timeout.InfiniteTimeSpan);
                else
                    _timer.Change(_delay, Timeout.InfiniteTimeSpan);
            }
        }

        /// <summary>Cancels any pending and in-flight request without delivering a result.</summary>
        public void Cancel()
        {
            lock (_gate)
            {
                _hasPending = false;
                _timer?.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
                CancelInFlight_NoLock();
            }
        }

        private void OnTimerElapsed(object? _)
        {
            TInput input;
            long generation;
            CancellationToken token;

            lock (_gate)
            {
                if (_disposed || !_hasPending) return;

                input = _pendingInput;
                _hasPending = false;

                // Cancel whatever was running and start a fresh generation.
                CancelInFlight_NoLock();
                _inFlightCts = new CancellationTokenSource();
                token = _inFlightCts.Token;
                generation = ++_generation;
            }

            // Run outside the lock.
            _ = RunAsync(input, generation, token);
        }

        private async Task RunAsync(TInput input, long generation, CancellationToken token)
        {
            try
            {
                TResult result = await _operation(input, token).ConfigureAwait(false);

                if (token.IsCancellationRequested) return;

                // Stale-result guard: only the most recent generation may publish.
                lock (_gate)
                {
                    if (_disposed || generation != _generation) return;
                }

                _dispatcher.Post(() =>
                {
                    // Re-check on the UI thread in case a newer request started meanwhile.
                    lock (_gate)
                    {
                        if (_disposed || generation != _generation) return;
                    }
                    _onResult(result);
                });
            }
            catch (OperationCanceledException)
            {
                // Superseded by a newer request; ignore.
            }
            catch (Exception ex)
            {
                lock (_gate)
                {
                    if (_disposed || generation != _generation) return;
                }

                if (_onError != null)
                {
                    _dispatcher.Post(() =>
                    {
                        lock (_gate)
                        {
                            if (_disposed || generation != _generation) return;
                        }
                        _onError(ex);
                    });
                }
            }
        }

        private void CancelInFlight_NoLock()
        {
            var cts = _inFlightCts;
            _inFlightCts = null;
            if (cts != null)
            {
                try { cts.Cancel(); } catch (ObjectDisposedException) { }
                cts.Dispose();
            }
        }

        /// <inheritdoc />
        public void Dispose()
        {
            lock (_gate)
            {
                if (_disposed) return;
                _disposed = true;
                _hasPending = false;
                _timer?.Dispose();
                _timer = null;
                CancelInFlight_NoLock();
            }
        }
    }
}
