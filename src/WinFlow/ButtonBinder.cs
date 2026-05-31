using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace WinFlow
{
    /// <summary>
    /// Binds an <see cref="AsyncCommand"/> to a <see cref="Button"/> (or any
    /// <see cref="ButtonBase"/>), wiring click handling, auto-disable while running,
    /// optional busy text, and an optional separate cancel button.
    /// </summary>
    public sealed class ButtonBinder : IDisposable
    {
        private readonly ButtonBase _button;
        private readonly AsyncCommand _command;
        private readonly string? _originalText;
        private readonly string? _busyText;
        private readonly Button? _cancelButton;
        private bool _disposed;

        private ButtonBinder(
            ButtonBase button,
            AsyncCommand command,
            string? busyText,
            Button? cancelButton)
        {
            _button = button;
            _command = command;
            _busyText = busyText;
            _cancelButton = cancelButton;
            _originalText = busyText != null ? button.Text : null;

            _button.Click += OnClick;
            _command.CanExecuteChanged += OnCanExecuteChanged;

            if (_cancelButton != null)
            {
                _cancelButton.Click += OnCancelClick;
                _cancelButton.Enabled = false;
            }
        }

        /// <summary>
        /// Binds <paramref name="command"/> to <paramref name="button"/>.
        /// </summary>
        /// <param name="button">The button that triggers the command.</param>
        /// <param name="command">The command to execute on click.</param>
        /// <param name="busyText">Optional text to show on the button while running.</param>
        /// <param name="cancelButton">
        /// Optional button that cancels the running command; enabled only while running.
        /// </param>
        public static ButtonBinder Bind(
            ButtonBase button,
            AsyncCommand command,
            string? busyText = null,
            Button? cancelButton = null)
        {
            if (button == null) throw new ArgumentNullException(nameof(button));
            if (command == null) throw new ArgumentNullException(nameof(command));

            return new ButtonBinder(button, command, busyText, cancelButton);
        }

        private async void OnClick(object? sender, EventArgs e)
        {
            // async void is appropriate here: this is a top-level UI event handler.
            await _command.ExecuteAsync().ConfigureAwait(true);
        }

        private void OnCancelClick(object? sender, EventArgs e) => _command.Cancel();

        private void OnCanExecuteChanged(object? sender, EventArgs e)
        {
            bool canExecute = _command.CanExecute;
            _button.Enabled = canExecute;

            if (_busyText != null)
            {
                _button.Text = canExecute ? (_originalText ?? _button.Text) : _busyText;
            }

            if (_cancelButton != null)
            {
                _cancelButton.Enabled = !canExecute && _command.SupportsCancellation;
            }
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            _button.Click -= OnClick;
            _command.CanExecuteChanged -= OnCanExecuteChanged;
            if (_cancelButton != null)
            {
                _cancelButton.Click -= OnCancelClick;
            }
        }
    }

    /// <summary>
    /// Helpers for running work off the UI thread with the correct pattern for the workload.
    /// </summary>
    public static class BackgroundWork
    {
        /// <summary>
        /// Runs CPU-bound work on a thread-pool thread. Use for computation, parsing, etc.
        /// (For I/O-bound work, prefer the native <c>...Async</c> API directly and just
        /// <c>await</c> it; wrapping I/O in <see cref="Task.Run(Func{Task})"/> wastes a thread.)
        /// </summary>
        public static Task<T> RunCpuBound<T>(Func<CancellationToken, T> work, CancellationToken cancellationToken = default)
        {
            if (work == null) throw new ArgumentNullException(nameof(work));
            return Task.Run(() => work(cancellationToken), cancellationToken);
        }

        /// <summary>
        /// Runs CPU-bound work on a thread-pool thread.
        /// </summary>
        public static Task RunCpuBound(Action<CancellationToken> work, CancellationToken cancellationToken = default)
        {
            if (work == null) throw new ArgumentNullException(nameof(work));
            return Task.Run(() => work(cancellationToken), cancellationToken);
        }
    }
}
