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
        private long _timerSeq;
        private Timer? _trailingTimer;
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
            bool postNow = false;

            lock (_gate)
            {
                if (_disposed) return;

                _latest = value;
                _hasPending = true;

                if (_scheduled) return;

                long now = Stopwatch.GetTimestamp();
                long elapsed = now - _lastDeliveredTicks;

                if (elapsed >= _minIntervalTicks)
                {
                    _scheduled = true;
                    postNow = true;
                }
                else
                {
                    _scheduled = true;
                    long remainingTicks = _minIntervalTicks - elapsed;
                    var delay = TimeSpan.FromSeconds((double)remainingTicks / Stopwatch.Frequency);
                    ScheduleTrailing_NoLock(delay);
                }
            }

            // Never invoke _dispatcher.Post while holding _gate (prevents lock inversion when called inline on UI thread).
            if (postNow)
            {
                _dispatcher.Post(Deliver);
            }
        }

        /// <summary>
        /// Forces immediate delivery of the latest pending value on the UI thread.
        /// Call at the end of an operation to guarantee the final value is shown.
        /// </summary>
        public void Flush()
        {
            lock (_gate)
            {
                if (_disposed) return;
                CancelTrailingTimer_NoLock();
            }

            _dispatcher.Send(Deliver);
        }

        private void ScheduleTrailing_NoLock(TimeSpan delay)
        {
            CancelTrailingTimer_NoLock();
            long seq = ++_timerSeq;
            var timer = new Timer(OnTrailingElapsed, seq, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            _trailingTimer = timer;
            timer.Change(delay, Timeout.InfiniteTimeSpan);
        }

        private void CancelTrailingTimer_NoLock()
        {
            _timerSeq++;
            var timer = _trailingTimer;
            _trailingTimer = null;
            timer?.Dispose();
        }

        private void OnTrailingElapsed(object? state)
        {
            long seq = state is long s ? s : -1;
            bool shouldPost = false;

            lock (_gate)
            {
                if (_disposed || seq != _timerSeq) return;
                _trailingTimer?.Dispose();
                _trailingTimer = null;
                shouldPost = true;
            }

            if (shouldPost)
            {
                _dispatcher.Post(Deliver);
            }
        }

        private void Deliver()
        {
            T value;
            lock (_gate)
            {
                CancelTrailingTimer_NoLock();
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
                if (_disposed) return;
                _disposed = true;
                _hasPending = false;
                _scheduled = false;
                CancelTrailingTimer_NoLock();
            }
        }
    }
}
