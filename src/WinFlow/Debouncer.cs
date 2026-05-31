using System;
using System.Threading;

namespace WinFlow
{
    /// <summary>
    /// Delays invoking an action until a quiet period has elapsed since the last trigger.
    /// <para>
    /// Ideal for "search as you type": every keystroke calls <see cref="Invoke"/>, but the
    /// callback only fires once the user pauses for <c>delay</c>. The callback is marshalled
    /// to the UI thread via the supplied <see cref="UiDispatcher"/>.
    /// </para>
    /// Thread-safe and reusable. Dispose to cancel any pending callback.
    /// </summary>
    public sealed class Debouncer : IDisposable
    {
        private readonly UiDispatcher _dispatcher;
        private readonly TimeSpan _delay;
        private readonly object _gate = new object();
        private Timer? _timer;
        private Action? _pending;
        private bool _disposed;

        /// <summary>Creates a debouncer that marshals callbacks through <paramref name="dispatcher"/>.</summary>
        public Debouncer(UiDispatcher dispatcher, TimeSpan delay)
        {
            _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
            if (delay < TimeSpan.Zero)
                throw new ArgumentOutOfRangeException(nameof(delay), "Delay cannot be negative.");
            _delay = delay;
        }

        /// <summary>
        /// (Re)starts the debounce window with the given action. Only the most recent action
        /// survives; previous pending actions are discarded.
        /// </summary>
        public void Invoke(Action action)
        {
            if (action == null) throw new ArgumentNullException(nameof(action));

            lock (_gate)
            {
                if (_disposed) return;
                _pending = action;

                if (_timer == null)
                {
                    _timer = new Timer(OnElapsed, null, _delay, Timeout.InfiniteTimeSpan);
                }
                else
                {
                    _timer.Change(_delay, Timeout.InfiniteTimeSpan);
                }
            }
        }

        /// <summary>Cancels any pending callback without invoking it.</summary>
        public void Cancel()
        {
            lock (_gate)
            {
                _pending = null;
                _timer?.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            }
        }

        private void OnElapsed(object? _)
        {
            Action? action;
            lock (_gate)
            {
                if (_disposed) return;
                action = _pending;
                _pending = null;
            }

            if (action != null)
            {
                _dispatcher.Post(action);
            }
        }

        /// <inheritdoc />
        public void Dispose()
        {
            lock (_gate)
            {
                _disposed = true;
                _pending = null;
                _timer?.Dispose();
                _timer = null;
            }
        }
    }

    /// <summary>
    /// Rate-limits an action to fire at most once per interval (leading edge), ignoring
    /// triggers that arrive during the cooldown. Useful for resize/scroll handlers.
    /// </summary>
    public sealed class Throttler
    {
        private readonly UiDispatcher _dispatcher;
        private readonly long _intervalTicks;
        private long _lastRunTicks;

        /// <summary>Creates a throttler that marshals callbacks through <paramref name="dispatcher"/>.</summary>
        public Throttler(UiDispatcher dispatcher, TimeSpan interval)
        {
            _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
            if (interval < TimeSpan.Zero)
                throw new ArgumentOutOfRangeException(nameof(interval), "Interval cannot be negative.");

            _intervalTicks = (long)(interval.TotalSeconds * System.Diagnostics.Stopwatch.Frequency);
            _lastRunTicks = -_intervalTicks;
        }

        /// <summary>
        /// Invokes the action immediately if the cooldown has elapsed; otherwise drops the call.
        /// Returns true if the action was scheduled.
        /// </summary>
        public bool Invoke(Action action)
        {
            if (action == null) throw new ArgumentNullException(nameof(action));

            long now = System.Diagnostics.Stopwatch.GetTimestamp();
            long previous = Interlocked.Read(ref _lastRunTicks);

            if (now - previous < _intervalTicks)
                return false;

            // Claim this slot atomically; if another thread won, drop.
            if (Interlocked.CompareExchange(ref _lastRunTicks, now, previous) != previous)
                return false;

            _dispatcher.Post(action);
            return true;
        }
    }
}
