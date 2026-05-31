using System;
using System.Collections.Concurrent;
using System.Threading;

namespace WinFlow.Tests
{
    /// <summary>
    /// A single-threaded <see cref="SynchronizationContext"/> backed by a dedicated pump thread,
    /// used to simulate the WinForms UI thread in tests without a real message loop.
    /// </summary>
    internal sealed class TestUiThread : IDisposable
    {
        private readonly BlockingCollection<(SendOrPostCallback cb, object? state)> _queue = new();
        private readonly Thread _thread;
        private readonly Context _context;

        public TestUiThread()
        {
            using var ready = new ManualResetEventSlim(false);
            _context = new Context(_queue);

            _thread = new Thread(() =>
            {
                SynchronizationContext.SetSynchronizationContext(_context);
                ManagedThreadId = Thread.CurrentThread.ManagedThreadId;
                ready.Set();
                foreach (var (cb, state) in _queue.GetConsumingEnumerable())
                {
                    cb(state);
                }
            })
            {
                IsBackground = true,
                Name = "TestUiThread"
            };
            _thread.Start();
            ready.Wait();
        }

        public int ManagedThreadId { get; private set; }

        /// <summary>Runs a delegate on the UI thread and captures a dispatcher from there.</summary>
        public UiDispatcher CreateDispatcher()
        {
            UiDispatcher? dispatcher = null;
            using var done = new ManualResetEventSlim(false);
            _context.Post(_ =>
            {
                dispatcher = UiDispatcher.Capture();
                done.Set();
            }, null);
            done.Wait();
            return dispatcher!;
        }

        public void Dispose()
        {
            _queue.CompleteAdding();
            _thread.Join(TimeSpan.FromSeconds(5));
            _queue.Dispose();
        }

        private sealed class Context : SynchronizationContext
        {
            private readonly BlockingCollection<(SendOrPostCallback, object?)> _queue;

            public Context(BlockingCollection<(SendOrPostCallback, object?)> queue) => _queue = queue;

            public override void Post(SendOrPostCallback d, object? state)
            {
                if (!_queue.IsAddingCompleted)
                    _queue.Add((d, state));
            }

            public override void Send(SendOrPostCallback d, object? state)
            {
                using var done = new ManualResetEventSlim(false);
                Exception? error = null;
                _queue.Add((_ =>
                {
                    try { d(state); }
                    catch (Exception ex) { error = ex; }
                    finally { done.Set(); }
                }, null));
                done.Wait();
                if (error != null) throw error;
            }
        }
    }
}
