using System;
using System.Diagnostics;
using System.Threading;

namespace WinFlow
{
    /// <summary>
    /// An <see cref="IProgress{T}"/> implementation that coalesces high-frequency reports
    /// and marshals delivery to the UI thread at a bounded rate.
    /// <para>
    /// A tight loop reporting progress thousands of times per second would otherwise flood
    /// the UI message queue (the classic cause of a "frozen but busy" UI). This reporter
    /// keeps only the latest value and delivers at most once per <c>minInterval</c>, always
    /// flushing the final value so the bar reaches 100%.
    /// </para>
    /// Thread-safe: <see cref="IProgress{T}.Report"/> may be called from any thread.
    /// </summary>
    public sealed class ThrottledProgress<T> : IProgress<T>, IDisposable
    {
        private readonly UiDispatcher _dispatcher;
        private readonly Action<T> _onReport;
        private readonly long _minIntervalTicks;

        private readonly object _gate = new object();
        private T _latest = default!;
        private bool _hasPending;
        private bool _scheduled;
        private long _lastDeliveredTicks;
        private bool _disposed;

        /// <summary>
        /// Creates a throttled progress reporter.
        /// </summary>
        /// <param name="dispatcher">Dispatcher used to marshal callbacks to the UI thread.</param>
        /// <param name="onReport">Callback invoked on the UI thread with the latest value.</param>
        /// <param name="minInterval">
        /// Minimum time between UI deliveries. Defaults to ~50ms (≈20 updates/second),
        /// which is smooth to the eye without overloading the message pump.
        /// </param>
        public ThrottledProgress(UiDispatcher dispatcher, Action<T> onReport, TimeSpan? minInterval = null)
        {
            _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
            _onReport = onReport ?? throw new ArgumentNullException(nameof(onReport));

            var interval = minInterval ?? TimeSpan.FromMilliseconds(50);
            if (interval < TimeSpan.Zero)
                throw new ArgumentOutOfRangeException(nameof(minInterval), "Interval cannot be negative.");

            _minIntervalTicks = (long)(interval.TotalSeconds * Stopwatch.Frequency);
            _lastDeliveredTicks = -_minIntervalTicks; // allow immediate first delivery
        }

        /// <inheritdoc />
        public void Report(T value)
        {
            lock (_gate)
            {
                if (_disposed) return;

                _latest = value;
                _hasPending = true;

                if (_scheduled) return; // a delivery is already queued

                long now = Stopwatch.GetTimestamp();
                long elapsed = now - _lastDeliveredTicks;

                if (elapsed >= _minIntervalTicks)
                {
                    // Enough time has passed: deliver on the next UI turn.
                    _scheduled = true;
                    _dispatcher.Post(Deliver);
                }
                else
                {
                    // Too soon: schedule a single trailing delivery.
                    _scheduled = true;
                    long remainingTicks = _minIntervalTicks - elapsed;
                    var delay = TimeSpan.FromSeconds((double)remainingTicks / Stopwatch.Frequency);
                    ScheduleTrailing(delay);
                }
            }
        }

        /// <summary>
        /// Forces immediate delivery of the latest pending value on the UI thread.
        /// Call at the end of an operation to guarantee the final value is shown.
        /// </summary>
        public void Flush()
        {
            _dispatcher.Send(Deliver);
        }

        private void ScheduleTrailing(TimeSpan delay)
        {
            // Use a one-shot timer thread to respect the interval, then marshal to UI.
            var timer = new Timer(static state => ((ThrottledProgress<T>)state!).OnTrailingElapsed(),
                this, delay, Timeout.InfiniteTimeSpan);
            // The timer keeps itself alive until the callback fires; disposed inside the callback.
            _trailingTimer = timer;
        }

        private Timer? _trailingTimer;

        private void OnTrailingElapsed()
        {
            var t = Interlocked.Exchange(ref _trailingTimer, null);
            t?.Dispose();
            _dispatcher.Post(Deliver);
        }

        private void Deliver()
        {
            T value;
            lock (_gate)
            {
                _scheduled = false;
                if (!_hasPending || _disposed) return;
                value = _latest;
                _hasPending = false;
                _lastDeliveredTicks = Stopwatch.GetTimestamp();
            }

            _onReport(value);
        }

        /// <inheritdoc />
        public void Dispose()
        {
            lock (_gate)
            {
                _disposed = true;
                _hasPending = false;
            }
            Interlocked.Exchange(ref _trailingTimer, null)?.Dispose();
        }
    }
}
