using System;
using System.Threading;
using System.Threading.Tasks;

namespace WinFlow
{
    /// <summary>
    /// A re-entrancy-safe wrapper around an asynchronous operation, designed for
    /// button clicks and similar one-shot UI triggers.
    /// <para>
    /// While the operation is running, <see cref="IsRunning"/> is <c>true</c> and further
    /// calls to <see cref="ExecuteAsync"/> are ignored (preventing the classic
    /// "user clicks the button twice" double-execution bug). The command exposes a
    /// <see cref="CancellationToken"/> and a <see cref="Cancel"/> method, and raises
    /// <see cref="CanExecuteChanged"/> so you can enable/disable controls.
    /// </para>
    /// All events are raised on the thread that calls <see cref="ExecuteAsync"/> /
    /// <see cref="Cancel"/>; when driven from UI event handlers that is the UI thread.
    /// </summary>
    public sealed class AsyncCommand
    {
        private readonly Func<CancellationToken, Task> _execute;
        private readonly bool _supportsCancellation;

        private CancellationTokenSource? _cts;
        private int _running; // 0 = idle, 1 = running (Interlocked guarded)

        /// <summary>
        /// Creates an async command.
        /// </summary>
        /// <param name="execute">The asynchronous work to run. Receives a cancellation token.</param>
        /// <param name="supportsCancellation">
        /// When true, <see cref="Cancel"/> cancels the running operation via the token.
        /// </param>
        public AsyncCommand(Func<CancellationToken, Task> execute, bool supportsCancellation = true)
        {
            _execute = execute ?? throw new ArgumentNullException(nameof(execute));
            _supportsCancellation = supportsCancellation;
        }

        /// <summary>Convenience overload for work that does not observe cancellation.</summary>
        public AsyncCommand(Func<Task> execute)
            : this(_ => (execute ?? throw new ArgumentNullException(nameof(execute)))(), supportsCancellation: false)
        {
        }

        /// <summary>True while the operation is executing.</summary>
        public bool IsRunning => Volatile.Read(ref _running) == 1;

        /// <summary>True when the command can currently be executed (i.e. not already running).</summary>
        public bool CanExecute => !IsRunning;

        /// <summary>True if this command was created with cancellation support.</summary>
        public bool SupportsCancellation => _supportsCancellation;

        /// <summary>
        /// Raised when <see cref="CanExecute"/> may have changed (on start and on completion).
        /// Hook this to toggle button enabled state, spinners, etc.
        /// </summary>
        public event EventHandler? CanExecuteChanged;

        /// <summary>
        /// Raised if the operation throws. If no handler is attached, the exception is rethrown
        /// on the calling context so it is not silently swallowed.
        /// </summary>
        public event EventHandler<AsyncCommandErrorEventArgs>? Error;

        /// <summary>
        /// Executes the operation if it is not already running. Returns immediately (without
        /// starting) if a previous execution is still in progress.
        /// </summary>
        public async Task ExecuteAsync()
        {
            // Atomically transition idle -> running. If already running, bail out.
            if (Interlocked.CompareExchange(ref _running, 1, 0) != 0)
            {
                return;
            }

            _cts = _supportsCancellation ? new CancellationTokenSource() : null;
            RaiseCanExecuteChanged();

            try
            {
                var token = _cts?.Token ?? CancellationToken.None;
                await _execute(token).ConfigureAwait(true);
            }
            catch (OperationCanceledException)
            {
                // Cancellation is a normal, expected outcome; swallow quietly.
            }
            catch (Exception ex)
            {
                var handler = Error;
                if (handler != null)
                {
                    handler(this, new AsyncCommandErrorEventArgs(ex));
                }
                else
                {
                    // No handler: don't swallow. Surface it.
                    throw;
                }
            }
            finally
            {
                _cts?.Dispose();
                _cts = null;
                Volatile.Write(ref _running, 0);
                RaiseCanExecuteChanged();
            }
        }

        /// <summary>
        /// Requests cancellation of the running operation. No-op if not running or if the
        /// command was created without cancellation support.
        /// </summary>
        public void Cancel()
        {
            try
            {
                _cts?.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // Completed between the IsRunning check and Cancel; ignore.
            }
        }

        private void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Carries the exception raised by an <see cref="AsyncCommand"/>.</summary>
    public sealed class AsyncCommandErrorEventArgs : EventArgs
    {
        /// <summary>Creates the event args.</summary>
        public AsyncCommandErrorEventArgs(Exception exception)
        {
            Exception = exception ?? throw new ArgumentNullException(nameof(exception));
        }

        /// <summary>The exception thrown by the command's operation.</summary>
        public Exception Exception { get; }
    }
}
