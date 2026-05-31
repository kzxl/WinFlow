using System;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace WinFlow
{
    /// <summary>
    /// Marshals work onto the Windows Forms UI thread safely and cheaply.
    /// <para>
    /// Capture an instance once on the UI thread (typically in your main form constructor)
    /// via <see cref="Capture"/>, then call <see cref="Post"/> / <see cref="InvokeAsync(Action)"/>
    /// from any thread. Unlike <see cref="Control.Invoke(Delegate)"/>, this does not require a
    /// live handle on a specific control and routes through the captured
    /// <see cref="SynchronizationContext"/>, so it keeps working across handle recreation.
    /// </para>
    /// </summary>
    public sealed class UiDispatcher
    {
        private readonly SynchronizationContext _context;
        private readonly int _threadId;

        private UiDispatcher(SynchronizationContext context, int threadId)
        {
            _context = context;
            _threadId = threadId;
        }

        /// <summary>
        /// Captures the dispatcher for the current thread. Must be called on the UI thread
        /// (one with a <see cref="WindowsFormsSynchronizationContext"/> installed, i.e. after the
        /// first Form/Control is created or after <see cref="Application.Run()"/> starts).
        /// </summary>
        /// <exception cref="InvalidOperationException">
        /// Thrown when no <see cref="SynchronizationContext"/> is available on the current thread.
        /// </exception>
        public static UiDispatcher Capture()
        {
            var ctx = SynchronizationContext.Current;
            if (ctx == null)
            {
                throw new InvalidOperationException(
                    "No SynchronizationContext on the current thread. Call UiDispatcher.Capture() " +
                    "on the UI thread after a Form/Control has been created.");
            }

            return new UiDispatcher(ctx, Thread.CurrentThread.ManagedThreadId);
        }

        /// <summary>
        /// Creates a dispatcher bound to the given control's synchronization context.
        /// Useful in unit tests or when you already hold a control reference.
        /// </summary>
        public static UiDispatcher ForControl(Control control)
        {
            if (control == null) throw new ArgumentNullException(nameof(control));

            // Force handle creation so a context exists, then capture from the control's thread.
            var ctx = SynchronizationContext.Current;
            if (ctx != null && !control.InvokeRequired)
            {
                return new UiDispatcher(ctx, Thread.CurrentThread.ManagedThreadId);
            }

            UiDispatcher? captured = null;
            control.Invoke((Action)(() =>
            {
                var inner = SynchronizationContext.Current
                            ?? throw new InvalidOperationException(
                                "Control's thread has no SynchronizationContext.");
                captured = new UiDispatcher(inner, Thread.CurrentThread.ManagedThreadId);
            }));
            return captured!;
        }

        /// <summary>
        /// True when the calling thread is the captured UI thread.
        /// </summary>
        public bool IsOnUiThread => Thread.CurrentThread.ManagedThreadId == _threadId;

        /// <summary>
        /// Posts the action to the UI thread without waiting (fire-and-forget).
        /// If already on the UI thread, runs inline to avoid a needless message round-trip.
        /// </summary>
        public void Post(Action action)
        {
            if (action == null) throw new ArgumentNullException(nameof(action));

            if (IsOnUiThread)
            {
                action();
                return;
            }

            _context.Post(static state => ((Action)state!)(), action);
        }

        /// <summary>
        /// Sends the action to the UI thread and blocks until it completes.
        /// Avoid calling this from the UI thread of a different context to prevent deadlocks;
        /// when already on the UI thread it runs inline.
        /// </summary>
        public void Send(Action action)
        {
            if (action == null) throw new ArgumentNullException(nameof(action));

            if (IsOnUiThread)
            {
                action();
                return;
            }

            _context.Send(static state => ((Action)state!)(), action);
        }

        /// <summary>
        /// Runs the action on the UI thread and returns a task that completes when it has run.
        /// Exceptions thrown by the action are captured into the returned task.
        /// </summary>
        public Task InvokeAsync(Action action)
        {
            if (action == null) throw new ArgumentNullException(nameof(action));

            if (IsOnUiThread)
            {
                try
                {
                    action();
                    return Task.CompletedTask;
                }
                catch (Exception ex)
                {
                    return Task.FromException(ex);
                }
            }

            var tcs = new TaskCompletionSource<object?>(
                TaskCreationOptions.RunContinuationsAsynchronously);

            _context.Post(_ =>
            {
                try
                {
                    action();
                    tcs.SetResult(null);
                }
                catch (Exception ex)
                {
                    tcs.SetException(ex);
                }
            }, null);

            return tcs.Task;
        }

        /// <summary>
        /// Runs the function on the UI thread and returns its result via a task.
        /// </summary>
        public Task<T> InvokeAsync<T>(Func<T> func)
        {
            if (func == null) throw new ArgumentNullException(nameof(func));

            if (IsOnUiThread)
            {
                try
                {
                    return Task.FromResult(func());
                }
                catch (Exception ex)
                {
                    return Task.FromException<T>(ex);
                }
            }

            var tcs = new TaskCompletionSource<T>(
                TaskCreationOptions.RunContinuationsAsynchronously);

            _context.Post(_ =>
            {
                try
                {
                    tcs.SetResult(func());
                }
                catch (Exception ex)
                {
                    tcs.SetException(ex);
                }
            }, null);

            return tcs.Task;
        }
    }
}
