using System;
using System.Threading;
using System.Windows.Forms;

namespace WinFlow
{
    /// <summary>
    /// Immutable snapshot describing progress percentage and/or status text.
    /// </summary>
    public readonly struct ProgressSnapshot : IEquatable<ProgressSnapshot>
    {
        /// <summary>Initializes a new <see cref="ProgressSnapshot"/>.</summary>
        public ProgressSnapshot(int? percent, string? statusText = null)
        {
            Percent = percent;
            StatusText = statusText;
        }

        /// <summary>Optional completion percentage (typically 0..100). <see langword="null"/> leaves the bar unchanged.</summary>
        public int? Percent { get; }

        /// <summary>Optional status message. <see langword="null"/> leaves the label unchanged.</summary>
        public string? StatusText { get; }

        /// <summary>Creates a percentage snapshot with optional status text.</summary>
        public static ProgressSnapshot FromPercent(int percent, string? statusText = null)
            => new ProgressSnapshot(percent, statusText);

        /// <summary>Creates a snapshot indicating indeterminate progress.</summary>
        public static ProgressSnapshot Indeterminate(string? statusText = null)
            => new ProgressSnapshot(-1, statusText);

        /// <summary>Creates a text-only status snapshot that leaves the progress bar unchanged.</summary>
        public static ProgressSnapshot Status(string statusText)
            => new ProgressSnapshot(null, statusText);

        /// <inheritdoc />
        public bool Equals(ProgressSnapshot other)
            => Percent == other.Percent && string.Equals(StatusText, other.StatusText, StringComparison.Ordinal);

        /// <inheritdoc />
        public override bool Equals(object? obj)
            => obj is ProgressSnapshot other && Equals(other);

        /// <inheritdoc />
        public override int GetHashCode()
        {
            unchecked
            {
                int hash = 17;
                hash = hash * 31 + (Percent?.GetHashCode() ?? 0);
                hash = hash * 31 + (StatusText != null ? StringComparer.Ordinal.GetHashCode(StatusText) : 0);
                return hash;
            }
        }
    }

    /// <summary>
    /// Active binding created by <see cref="ProgressBinder.Bind"/>. Implements
    /// <see cref="IProgress{T}"/> so it can be passed directly into background operations.
    /// </summary>
    public sealed class ProgressBinding : IProgress<ProgressSnapshot>, IDisposable
    {
        private readonly ProgressBar? _progressBar;
        private readonly Label? _statusLabel;
        private readonly Action<ProgressSnapshot>? _callback;
        private readonly ThrottledProgress<ProgressSnapshot> _throttled;
        private int _disposed;

        internal ProgressBinding(
            ProgressBar? progressBar,
            Label? statusLabel,
            Action<ProgressSnapshot>? callback,
            TimeSpan minInterval,
            UiDispatcher dispatcher)
        {
            _progressBar = progressBar;
            _statusLabel = statusLabel;
            _callback = callback;
            _throttled = new ThrottledProgress<ProgressSnapshot>(dispatcher, ApplySnapshot, minInterval);
        }

        /// <summary>
        /// Reports a progress snapshot. Safe to call at high frequency from any thread.
        /// </summary>
        public void Report(ProgressSnapshot value)
        {
            if (Volatile.Read(ref _disposed) != 0)
                return;

            ((IProgress<ProgressSnapshot>)_throttled).Report(value);
        }

        /// <summary>
        /// Forces any pending coalesced snapshot to be delivered immediately.
        /// </summary>
        public void Flush()
        {
            if (Volatile.Read(ref _disposed) != 0)
                return;

            _throttled.Flush();
        }

        private void ApplySnapshot(ProgressSnapshot snapshot)
        {
            if (Volatile.Read(ref _disposed) != 0)
                return;

            if (_progressBar != null && !ControlExtensions.IsControlUnavailable(_progressBar) && snapshot.Percent.HasValue)
            {
                int raw = snapshot.Percent.Value;
                if (raw < 0)
                {
                    if (_progressBar.Style != ProgressBarStyle.Marquee)
                        _progressBar.Style = ProgressBarStyle.Marquee;
                }
                else
                {
                    if (_progressBar.Style == ProgressBarStyle.Marquee)
                        _progressBar.Style = ProgressBarStyle.Continuous;

                    int min = _progressBar.Minimum;
                    int max = _progressBar.Maximum;
                    int clamped = raw < min ? min : (raw > max ? max : raw);
                    _progressBar.Value = clamped;
                }
            }

            if (_statusLabel != null && !ControlExtensions.IsControlUnavailable(_statusLabel) && snapshot.StatusText != null)
            {
                _statusLabel.Text = snapshot.StatusText;
            }

            _callback?.Invoke(snapshot);
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
                return;

            _throttled.Dispose();
        }
    }

    /// <summary>
    /// Factory helpers for binding throttled progress updates safely to WinForms
    /// <see cref="ProgressBar"/> and <see cref="Label"/> controls.
    /// </summary>
    public static class ProgressBinder
    {
        /// <summary>
        /// Binds throttled, UI-thread-marshalled <see cref="ProgressSnapshot"/> updates to an
        /// optional <see cref="ProgressBar"/>, <see cref="Label"/>, and/or callback.
        /// </summary>
        public static ProgressBinding Bind(
            ProgressBar? progressBar,
            Label? statusLabel = null,
            Action<ProgressSnapshot>? callback = null,
            TimeSpan? minInterval = null,
            UiDispatcher? dispatcher = null)
        {
            if (progressBar == null && statusLabel == null && callback == null)
                throw new ArgumentException("At least one target (progressBar, statusLabel, or callback) must be provided.");

            UiDispatcher targetDispatcher = dispatcher ?? UiDispatcher.Capture();
            TimeSpan interval = minInterval ?? TimeSpan.FromMilliseconds(50);

            return new ProgressBinding(progressBar, statusLabel, callback, interval, targetDispatcher);
        }
    }
}
