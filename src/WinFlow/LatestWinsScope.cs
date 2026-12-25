using System;
using System.Threading;
using System.Threading.Tasks;

namespace WinFlow
{
    /// <summary>
    /// Solves master-detail, tab-switch, and manual-refresh async races: starting a new
    /// operation cancels the previous in-flight operation and stamps the new one with a
    /// monotonically increasing generation number so stale results are always discarded.
    /// </summary>
    public sealed class LatestWinsScope : IDisposable
    {
        private readonly object _lock = new object();
        private CancellationTokenSource? _activeCts;
        private long _generation;
        private bool _disposed;

        /// <summary>
        /// Gets the most recently issued generation number (0 before the first <see cref="Begin"/>).
        /// </summary>
        public long CurrentGeneration
        {
            get
            {
                lock (_lock)
                {
                    return _generation;
                }
            }
        }

        /// <summary>
        /// Returns <see langword="true"/> if <paramref name="generation"/> matches the latest
        /// operation and this scope has not been disposed.
        /// </summary>
        public bool IsLatest(long generation)
        {
            lock (_lock)
            {
                return !_disposed && generation == _generation;
            }
        }

        /// <summary>
        /// Cancels any previous in-flight operation and starts a new generation, returning a
        /// <see cref="Lease"/> holding its <see cref="CancellationToken"/> and generation number.
        /// </summary>
        public Lease Begin(CancellationToken outerToken = default)
        {
            CancellationTokenSource? previous;
            CancellationTokenSource next;
            long generation;

            lock (_lock)
            {
                if (_disposed)
                    throw new ObjectDisposedException(nameof(LatestWinsScope));

                previous = _activeCts;
                next = outerToken.CanBeCanceled
                    ? CancellationTokenSource.CreateLinkedTokenSource(outerToken)
                    : new CancellationTokenSource();
                _activeCts = next;
                generation = ++_generation;
            }

            CancelQuietly(previous);
            return new Lease(this, next, generation);
        }

        /// <summary>
        /// Cancels the currently active operation, if any, without starting a new one.
        /// </summary>
        public void CancelCurrent()
        {
            CancellationTokenSource? active;
            lock (_lock)
            {
                active = _activeCts;
                _activeCts = null;
                if (!_disposed)
                    _generation++;
            }

            CancelQuietly(active);
        }

        /// <summary>
        /// Runs <paramref name="operation"/> as the latest generation. Any
        /// <see cref="OperationCanceledException"/> thrown because the operation was superseded
        /// is swallowed; non-cancellation exceptions propagate.
        /// </summary>
        public async Task RunAsync(
            Func<CancellationToken, Task> operation,
            CancellationToken outerToken = default)
        {
            if (operation == null) throw new ArgumentNullException(nameof(operation));

            using var lease = Begin(outerToken);
            try
            {
                await operation(lease.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!IsLatest(lease.Generation) || lease.Token.IsCancellationRequested)
            {
                // Expected when superseded or explicitly cancelled.
            }
        }

        /// <summary>
        /// Runs <paramref name="operation"/> as the latest generation and invokes
        /// <paramref name="onLatest"/> only if this operation is still the latest generation when
        /// it completes. If <paramref name="dispatcher"/> is provided, the generation check is
        /// repeated on the UI thread to prevent out-of-order overwrites.
        /// </summary>
        public async Task<bool> RunAsync<T>(
            Func<CancellationToken, Task<T>> operation,
            Action<T> onLatest,
            UiDispatcher? dispatcher = null,
            CancellationToken outerToken = default)
        {
            if (operation == null) throw new ArgumentNullException(nameof(operation));
            if (onLatest == null) throw new ArgumentNullException(nameof(onLatest));

            using var lease = Begin(outerToken);
            T result;
            try
            {
                result = await operation(lease.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!IsLatest(lease.Generation) || lease.Token.IsCancellationRequested)
            {
                return false;
            }

            if (!IsLatest(lease.Generation))
                return false;

            if (dispatcher != null)
            {
                bool applied = false;
                await dispatcher.InvokeAsync(() =>
                {
                    if (IsLatest(lease.Generation))
                    {
                        onLatest(result);
                        applied = true;
                    }
                }).ConfigureAwait(false);
                return applied;
            }

            onLatest(result);
            return true;
        }

        /// <inheritdoc />
        public void Dispose()
        {
            CancellationTokenSource? active;
            lock (_lock)
            {
                if (_disposed)
                    return;

                _disposed = true;
                active = _activeCts;
                _activeCts = null;
                _generation++;
            }

            CancelQuietly(active);
        }

        private void Release(CancellationTokenSource cts)
        {
            bool shouldDispose;
            lock (_lock)
            {
                if (ReferenceEquals(_activeCts, cts))
                {
                    _activeCts = null;
                }
                shouldDispose = true;
            }

            if (shouldDispose)
                cts.Dispose();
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
                // Already completed and disposed by its lease.
            }
        }

        /// <summary>
        /// Represents a single active generation issued by <see cref="LatestWinsScope.Begin"/>.
        /// </summary>
        public sealed class Lease : IDisposable
        {
            private readonly LatestWinsScope _scope;
            private readonly CancellationTokenSource _cts;
            private int _disposed;

            internal Lease(LatestWinsScope scope, CancellationTokenSource cts, long generation)
            {
                _scope = scope;
                _cts = cts;
                Token = cts.Token;
                Generation = generation;
            }

            /// <summary>The cancellation token for this generation.</summary>
            public CancellationToken Token { get; }

            /// <summary>The monotonically increasing generation number.</summary>
            public long Generation { get; }

            /// <summary>Returns <see langword="true"/> while this lease remains the latest generation.</summary>
            public bool IsLatest => _scope.IsLatest(Generation);

            /// <inheritdoc />
            public void Dispose()
            {
                if (Interlocked.Exchange(ref _disposed, 1) != 0)
                    return;

                _scope.Release(_cts);
            }
        }
    }
}
