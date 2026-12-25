using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace WinFlow
{
    /// <summary>
    /// Extension helpers that make common WinForms performance and safety patterns one-liners:
    /// suspending redraw during bulk updates (with pluggable <see cref="IBatchUpdateAdapter"/>
    /// support) and running async work with a control safely auto-disabled.
    /// </summary>
    public static class ControlExtensions
    {
        private static readonly object AdapterLock = new object();
        private static IBatchUpdateAdapter[] _adapters = Array.Empty<IBatchUpdateAdapter>();

        /// <summary>
        /// Registers a custom <see cref="IBatchUpdateAdapter"/> used by
        /// <see cref="BatchUpdate{TControl}"/>. The most recently registered matching adapter
        /// takes precedence. Safe to call concurrently from any thread.
        /// </summary>
        public static void RegisterBatchUpdateAdapter(IBatchUpdateAdapter adapter)
        {
            if (adapter == null) throw new ArgumentNullException(nameof(adapter));

            lock (AdapterLock)
            {
                // Copy-on-write snapshot so BatchUpdate reads without locking.
                var existing = _adapters;
                for (int i = 0; i < existing.Length; i++)
                {
                    if (ReferenceEquals(existing[i], adapter))
                        return;
                }

                var updated = new IBatchUpdateAdapter[existing.Length + 1];
                updated[0] = adapter;
                Array.Copy(existing, 0, updated, 1, existing.Length);
                Volatile.Write(ref _adapters, updated);
            }
        }

        /// <summary>
        /// Unregisters a previously registered <see cref="IBatchUpdateAdapter"/>.
        /// Returns <see langword="true"/> if the adapter was found and removed.
        /// </summary>
        public static bool UnregisterBatchUpdateAdapter(IBatchUpdateAdapter adapter)
        {
            if (adapter == null) throw new ArgumentNullException(nameof(adapter));

            lock (AdapterLock)
            {
                var existing = _adapters;
                int index = -1;
                for (int i = 0; i < existing.Length; i++)
                {
                    if (ReferenceEquals(existing[i], adapter))
                    {
                        index = i;
                        break;
                    }
                }

                if (index < 0)
                    return false;

                if (existing.Length == 1)
                {
                    Volatile.Write(ref _adapters, Array.Empty<IBatchUpdateAdapter>());
                    return true;
                }

                var updated = new IBatchUpdateAdapter[existing.Length - 1];
                if (index > 0)
                    Array.Copy(existing, 0, updated, 0, index);
                if (index < existing.Length - 1)
                    Array.Copy(existing, index + 1, updated, index, existing.Length - index - 1);

                Volatile.Write(ref _adapters, updated);
                return true;
            }
        }

        /// <summary>
        /// Suspends layout and (for built-in list-like controls or any control matched by a
        /// registered <see cref="IBatchUpdateAdapter"/>) redraw while
        /// <paramref name="bulkUpdate"/> runs, then resumes once. Guarantees that
        /// <c>EndUpdate</c> runs even if <paramref name="bulkUpdate"/> throws.
        /// </summary>
        public static void BatchUpdate<TControl>(this TControl control, Action<TControl> bulkUpdate)
            where TControl : Control
        {
            if (control == null) throw new ArgumentNullException(nameof(control));
            if (bulkUpdate == null) throw new ArgumentNullException(nameof(bulkUpdate));

            if (IsControlUnavailable(control))
                return;

            IBatchUpdateAdapter? adapter = FindAdapter(control);
            bool adapterBegun = false;
            bool builtInBegun = false;

            control.SuspendLayout();
            try
            {
                if (adapter != null)
                {
                    adapter.BeginUpdate(control);
                    adapterBegun = true;
                }
                else
                {
                    builtInBegun = BeginUpdateIfSupported(control);
                }

                bulkUpdate(control);
            }
            finally
            {
                try
                {
                    if (adapterBegun && adapter != null)
                    {
                        adapter.EndUpdate(control);
                    }
                    else if (builtInBegun && !IsControlUnavailable(control))
                    {
                        EndUpdateIfSupported(control);
                    }
                }
                finally
                {
                    if (!IsControlUnavailable(control))
                    {
                        control.ResumeLayout();
                        control.Invalidate();
                    }
                }
            }
        }

        /// <summary>
        /// Adds a range of items to a <see cref="ListBox"/> in a single redraw pass.
        /// </summary>
        public static void AddRangeBatched(this ListBox listBox, IEnumerable<object> items)
        {
            if (listBox == null) throw new ArgumentNullException(nameof(listBox));
            if (items == null) throw new ArgumentNullException(nameof(items));

            if (IsControlUnavailable(listBox))
                return;

            object[] array = items is ICollection<object> c
                ? CopyToArray(c)
                : ToArray(items);

            listBox.BeginUpdate();
            try
            {
                listBox.Items.AddRange(array);
            }
            finally
            {
                if (!IsControlUnavailable(listBox))
                    listBox.EndUpdate();
            }
        }

        /// <summary>
        /// Adds a range of items to a <see cref="ListView"/> in a single redraw pass.
        /// </summary>
        public static void AddRangeBatched(this ListView listView, IEnumerable<ListViewItem> items)
        {
            if (listView == null) throw new ArgumentNullException(nameof(listView));
            if (items == null) throw new ArgumentNullException(nameof(items));

            if (IsControlUnavailable(listView))
                return;

            var array = new List<ListViewItem>(items).ToArray();

            listView.BeginUpdate();
            try
            {
                listView.Items.AddRange(array);
            }
            finally
            {
                if (!IsControlUnavailable(listView))
                    listView.EndUpdate();
            }
        }

        /// <summary>
        /// Runs <paramref name="operation"/> while <paramref name="control"/> is disabled, then
        /// re-enables it (even on failure). Guards against the control being disposed before or
        /// during execution.
        /// </summary>
        public static Task RunDisabledAsync(this Control control, Func<Task> operation)
        {
            if (control == null) throw new ArgumentNullException(nameof(control));
            if (operation == null) throw new ArgumentNullException(nameof(operation));

            return RunDisabledAsync(control, _ => operation(), CancellationToken.None);
        }

        /// <summary>
        /// Runs a cancellable <paramref name="operation"/> while <paramref name="control"/> is
        /// disabled, then restores its original enabled state if the control has not been disposed.
        /// </summary>
        public static async Task RunDisabledAsync(
            this Control control,
            Func<CancellationToken, Task> operation,
            CancellationToken cancellationToken)
        {
            if (control == null) throw new ArgumentNullException(nameof(control));
            if (operation == null) throw new ArgumentNullException(nameof(operation));

            if (IsControlUnavailable(control))
                return;

            bool wasEnabled = control.Enabled;
            control.Enabled = false;
            try
            {
                await operation(cancellationToken).ConfigureAwait(true);
            }
            finally
            {
                if (!IsControlUnavailable(control))
                    control.Enabled = wasEnabled;
            }
        }

        internal static bool IsControlUnavailable(Control? control)
            => control == null || control.IsDisposed || control.Disposing;

        private static IBatchUpdateAdapter? FindAdapter(Control control)
        {
            var snapshot = Volatile.Read(ref _adapters);
            for (int i = 0; i < snapshot.Length; i++)
            {
                if (snapshot[i].CanHandle(control))
                    return snapshot[i];
            }
            return null;
        }

        private static bool BeginUpdateIfSupported(Control control)
        {
            switch (control)
            {
                case ListBox lb: lb.BeginUpdate(); return true;
                case ListView lv: lv.BeginUpdate(); return true;
                case ComboBox cb: cb.BeginUpdate(); return true;
                case TreeView tv: tv.BeginUpdate(); return true;
                default: return false;
            }
        }

        private static void EndUpdateIfSupported(Control control)
        {
            switch (control)
            {
                case ListBox lb: lb.EndUpdate(); break;
                case ListView lv: lv.EndUpdate(); break;
                case ComboBox cb: cb.EndUpdate(); break;
                case TreeView tv: tv.EndUpdate(); break;
            }
        }

        private static object[] CopyToArray(ICollection<object> source)
        {
            var array = new object[source.Count];
            source.CopyTo(array, 0);
            return array;
        }

        private static object[] ToArray(IEnumerable<object> source)
        {
            var list = new List<object>(source);
            return list.ToArray();
        }
    }
}
