using System;
using System.Threading;
using System.Windows.Forms;

namespace WinFlow
{
    /// <summary>
    /// Binds an <see cref="AsyncCommand"/> to any <see cref="Control"/> (not restricted to
    /// <see cref="ButtonBase"/>), allowing third-party buttons (such as custom or themed
    /// button controls) to wire click handling, auto-disable while running, optional busy text,
    /// optional cancel control, disposal safety, and automatic cleanup on control disposal.
    /// </summary>
    public sealed class ControlTriggerBinder : IDisposable
    {
        private readonly Control _trigger;
        private readonly AsyncCommand _command;
        private readonly string? _originalText;
        private readonly string? _busyText;
        private readonly Control? _cancelControl;
        private int _disposed;

        private ControlTriggerBinder(
            Control trigger,
            AsyncCommand command,
            string? busyText,
            Control? cancelControl)
        {
            _trigger = trigger;
            _command = command;
            _busyText = busyText;
            _cancelControl = cancelControl;
            _originalText = busyText != null && !ControlExtensions.IsControlUnavailable(trigger)
                ? trigger.Text
                : null;

            _trigger.Click += OnClick;
            _trigger.Disposed += OnTriggerDisposed;
            _command.CanExecuteChanged += OnCanExecuteChanged;

            if (_cancelControl != null)
            {
                _cancelControl.Click += OnCancelClick;
                _cancelControl.Disposed += OnCancelDisposed;
                if (!ControlExtensions.IsControlUnavailable(_cancelControl))
                    _cancelControl.Enabled = false;
            }
        }

        /// <summary>
        /// Gets whether this binder has been disposed (either explicitly or automatically when
        /// the bound trigger control was disposed).
        /// </summary>
        public bool IsDisposed => Volatile.Read(ref _disposed) != 0;

        /// <summary>
        /// Binds <paramref name="command"/> to any <see cref="Control"/> trigger.
        /// </summary>
        /// <param name="trigger">The control whose <see cref="Control.Click"/> event executes the command.</param>
        /// <param name="command">The command to execute.</param>
        /// <param name="busyText">Optional text to display on <paramref name="trigger"/> while running.</param>
        /// <param name="cancelControl">Optional control that cancels the running command; enabled only while running.</param>
        public static ControlTriggerBinder Bind(
            Control trigger,
            AsyncCommand command,
            string? busyText = null,
            Control? cancelControl = null)
        {
            if (trigger == null) throw new ArgumentNullException(nameof(trigger));
            if (command == null) throw new ArgumentNullException(nameof(command));

            return new ControlTriggerBinder(trigger, command, busyText, cancelControl);
        }

        private async void OnClick(object? sender, EventArgs e)
        {
            if (IsDisposed || ControlExtensions.IsControlUnavailable(_trigger))
                return;

            // async void is appropriate here: this is a top-level UI event handler.
            await _command.ExecuteAsync().ConfigureAwait(true);
        }

        private void OnCancelClick(object? sender, EventArgs e)
        {
            if (IsDisposed)
                return;

            _command.Cancel();
        }

        private void OnTriggerDisposed(object? sender, EventArgs e) => Dispose();

        private void OnCancelDisposed(object? sender, EventArgs e)
        {
            if (_cancelControl != null)
            {
                _cancelControl.Click -= OnCancelClick;
                _cancelControl.Disposed -= OnCancelDisposed;
            }
        }

        private void OnCanExecuteChanged(object? sender, EventArgs e)
        {
            if (IsDisposed)
                return;

            bool canExecute = _command.CanExecute;

            if (!ControlExtensions.IsControlUnavailable(_trigger))
            {
                _trigger.Enabled = canExecute;
                if (_busyText != null)
                {
                    _trigger.Text = canExecute ? (_originalText ?? _trigger.Text) : _busyText;
                }
            }

            if (_cancelControl != null && !ControlExtensions.IsControlUnavailable(_cancelControl))
            {
                _cancelControl.Enabled = !canExecute && _command.SupportsCancellation;
            }
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
                return;

            _trigger.Click -= OnClick;
            _trigger.Disposed -= OnTriggerDisposed;
            _command.CanExecuteChanged -= OnCanExecuteChanged;

            if (_cancelControl != null)
            {
                _cancelControl.Click -= OnCancelClick;
                _cancelControl.Disposed -= OnCancelDisposed;
            }
        }
    }
}
