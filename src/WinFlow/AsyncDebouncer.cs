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
        private long _debounceSequence;
        private long _generation;             // increments per accepted request AND on Cancel()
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
                long seq = ++_debounceSequence;

                _timer?.Dispose();
                var timer = new Timer(OnTimerElapsed, seq, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
                _timer = timer;
                timer.Change(_delay, Timeout.InfiniteTimeSpan);
            }
        }

        /// <summary>Cancels any pending and in-flight request without delivering a result.</summary>
        public void Cancel()
        {
            CancellationTokenSource? toCancel;
            lock (_gate)
            {
                _hasPending = false;
                _debounceSequence++;
                _generation++; // Invalidate any already-running operation even if it ignores cancellation.
                _timer?.Dispose();
                _timer = null;
                toCancel = _inFlightCts;
                _inFlightCts = null;
            }

            CancelQuietly(toCancel);
        }

        private void OnTimerElapsed(object? state)
        {
            long callbackSeq = state is long s ? s : -1;
            TInput input;
            long generation;
            CancellationTokenSource nextCts;
            CancellationTokenSource? previousCts;
            CancellationToken token;

            lock (_gate)
            {
                if (_disposed || !_hasPending || callbackSeq != _debounceSequence) return;

                input = _pendingInput;
                _hasPending = false;
                _timer?.Dispose();
                _timer = null;

                previousCts = _inFlightCts;
                nextCts = new CancellationTokenSource();
                _inFlightCts = nextCts;
                token = nextCts.Token;
                generation = ++_generation;
            }

            // Cancel previous CTS without disposing it; its own RunAsync finally owns disposal
            // so CancellationToken.Register never throws ObjectDisposedException on net462.
            CancelQuietly(previousCts);

            _ = RunAsync(input, generation, nextCts, token);
        }

        private async Task RunAsync(TInput input, long generation, CancellationTokenSource ownCts, CancellationToken token)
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
                    // Re-check on the UI thread in case a newer request or Cancel() occurred meanwhile.
                    lock (_gate)
                    {
                        if (_disposed || generation != _generation) return;
                    }
                    _onResult(result);
                });
            }
            catch (OperationCanceledException)
            {
                // Superseded by a newer request or Cancel(); ignore.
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
            finally
            {
                lock (_gate)
                {
                    if (ReferenceEquals(_inFlightCts, ownCts))
                        _inFlightCts = null;
                }
                ownCts.Dispose();
            }
        }

        private static void CancelQuietly(CancellationTokenSource? cts)
        {
            if (cts == null) return;
            try
            {
                cts.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // Already completed and disposed by its RunAsync finally block.
            }
        }

        /// <inheritdoc />
        public void Dispose()
        {
            CancellationTokenSource? toCancel;
            lock (_gate)
            {
                if (_disposed) return;
                _disposed = true;
                _hasPending = false;
                _debounceSequence++;
                _generation++;
                _timer?.Dispose();
                _timer = null;
                toCancel = _inFlightCts;
                _inFlightCts = null;
            }

            CancelQuietly(toCancel);
        }
    }
}
