using System;
using System.Collections.Generic;
using System.Threading;
using System.Windows.Forms;

namespace WinFlow
{
    /// <summary>
    /// Binds a <see cref="CancellationTokenSource"/> and child <see cref="IDisposable"/>
    /// resources (binders, debouncers, subscriptions) to a <see cref="Control"/> or
    /// <see cref="Form"/> lifetime. Automatically cancels and cleans up once when the control
    /// is disposed or the form closes.
    /// </summary>
    public sealed class ControlLifetime : IDisposable
    {
        private readonly object _lock = new object();
        private readonly object _endLock = new object();
        private readonly Control _owner;
        private readonly Form? _form;
        private readonly CancellationTokenSource _cts = new CancellationTokenSource();
        private readonly CancellationToken _token;
        private readonly List<IDisposable> _disposables = new List<IDisposable>();
        private readonly List<Action> _actions = new List<Action>();
        private int _ended;
        private bool _ctsDisposed;

        private ControlLifetime(Control owner)
        {
            _owner = owner;
            _form = owner as Form;
            _token = _cts.Token;

            if (ControlExtensions.IsControlUnavailable(owner))
            {
                End();
                return;
            }

            owner.Disposed += OnOwnerDisposed;
            if (_form != null)
                _form.FormClosed += OnFormClosed;
        }

        /// <summary>
        /// Creates a lifetime scope bound to <paramref name="owner"/>.
        /// If <paramref name="owner"/> is a <see cref="Form"/>, the lifetime ends on
        /// <see cref="Form.FormClosed"/> or <see cref="System.ComponentModel.Component.Disposed"/>, whichever occurs first.
        /// </summary>
        public static ControlLifetime Attach(Control owner)
        {
            if (owner == null) throw new ArgumentNullException(nameof(owner));
            return new ControlLifetime(owner);
        }

        /// <summary>
        /// Cancellation token that is cancelled when the lifetime ends.
        /// </summary>
        public CancellationToken Token => _token;

        /// <summary>
        /// Returns <see langword="true"/> once the lifetime has ended.
        /// </summary>
        public bool IsEnded => Volatile.Read(ref _ended) != 0;

        /// <summary>
        /// Tracks a disposable resource so it is disposed when the lifetime ends.
        /// If the lifetime has already ended, <paramref name="disposable"/> is disposed immediately.
        /// </summary>
        public T Track<T>(T disposable) where T : IDisposable
        {
            if (disposable == null) throw new ArgumentNullException(nameof(disposable));

            bool disposeNow;
            lock (_lock)
            {
                disposeNow = Volatile.Read(ref _ended) != 0;
                if (!disposeNow)
                    _disposables.Add(disposable);
            }

            if (disposeNow)
                disposable.Dispose();

            return disposable;
        }

        /// <summary>
        /// Registers a cleanup callback to invoke when the lifetime ends.
        /// If the lifetime has already ended, <paramref name="cleanup"/> runs immediately.
        /// </summary>
        public void Register(Action cleanup)
        {
            if (cleanup == null) throw new ArgumentNullException(nameof(cleanup));

            bool runNow;
            lock (_lock)
            {
                runNow = Volatile.Read(ref _ended) != 0;
                if (!runNow)
                    _actions.Add(cleanup);
            }

            if (runNow)
                cleanup();
        }

        /// <summary>
        /// Ends the lifetime immediately: detaches owner events, cancels <see cref="Token"/>,
        /// invokes registered callbacks, and disposes tracked resources (LIFO). Idempotent and
        /// thread-safe. If any callback or disposal throws, remaining cleanups still run and an
        /// <see cref="AggregateException"/> is thrown afterward.
        /// </summary>
        public void End()
        {
            lock (_endLock)
            {
                if (Interlocked.Exchange(ref _ended, 1) != 0)
                    return;

                _owner.Disposed -= OnOwnerDisposed;
                if (_form != null)
                    _form.FormClosed -= OnFormClosed;

                List<IDisposable> disposablesSnapshot;
                List<Action> actionsSnapshot;
                lock (_lock)
                {
                    disposablesSnapshot = new List<IDisposable>(_disposables);
                    actionsSnapshot = new List<Action>(_actions);
                    _disposables.Clear();
                    _actions.Clear();
                }

                List<Exception>? errors = null;

                try
                {
                    if (!_ctsDisposed)
                        _cts.Cancel();
                }
                catch (ObjectDisposedException)
                {
                }
                catch (Exception ex)
                {
                    (errors ??= new List<Exception>()).Add(ex);
                }

                for (int i = actionsSnapshot.Count - 1; i >= 0; i--)
                {
                    try
                    {
                        actionsSnapshot[i]();
                    }
                    catch (Exception ex)
                    {
                        (errors ??= new List<Exception>()).Add(ex);
                    }
                }

                for (int i = disposablesSnapshot.Count - 1; i >= 0; i--)
                {
                    try
                    {
                        disposablesSnapshot[i].Dispose();
                    }
                    catch (Exception ex)
                    {
                        (errors ??= new List<Exception>()).Add(ex);
                    }
                }

                if (errors != null)
                    throw new AggregateException("One or more errors occurred while ending ControlLifetime.", errors);
            }
        }

        private void OnOwnerDisposed(object? sender, EventArgs e) => End();

        private void OnFormClosed(object? sender, FormClosedEventArgs e) => End();

        /// <inheritdoc />
        public void Dispose()
        {
            lock (_endLock)
            {
                try
                {
                    End();
                }
                finally
                {
                    if (!_ctsDisposed)
                    {
                        _ctsDisposed = true;
                        _cts.Dispose();
                    }
                }
            }
        }
    }
}
