using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace WinFlow
{
    /// <summary>
    /// Extension helpers that make common WinForms performance patterns one-liners:
    /// suspending redraw during bulk updates and running async work with a control
    /// auto-disabled.
    /// </summary>
    public static class ControlExtensions
    {
        /// <summary>
        /// Suspends layout and (for list-like controls) redraw while <paramref name="bulkUpdate"/>
        /// runs, then resumes once. This collapses thousands of individual repaints into one,
        /// the standard fix for "adding many rows is slow".
        /// </summary>
        /// <example>
        /// <code>
        /// listView.BatchUpdate(lv =&gt; {
        ///     foreach (var item in items) lv.Items.Add(item);
        /// });
        /// </code>
        /// </example>
        public static void BatchUpdate<TControl>(this TControl control, Action<TControl> bulkUpdate)
            where TControl : Control
        {
            if (control == null) throw new ArgumentNullException(nameof(control));
            if (bulkUpdate == null) throw new ArgumentNullException(nameof(bulkUpdate));

            control.SuspendLayout();
            BeginUpdateIfSupported(control);
            try
            {
                bulkUpdate(control);
            }
            finally
            {
                EndUpdateIfSupported(control);
                control.ResumeLayout();
                control.Invalidate();
            }
        }

        /// <summary>
        /// Adds a range of items to a <see cref="ListBox"/> in a single redraw pass.
        /// </summary>
        public static void AddRangeBatched(this ListBox listBox, IEnumerable<object> items)
        {
            if (listBox == null) throw new ArgumentNullException(nameof(listBox));
            if (items == null) throw new ArgumentNullException(nameof(items));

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

            var array = new List<ListViewItem>(items).ToArray();

            listView.BeginUpdate();
            try
            {
                listView.Items.AddRange(array);
            }
            finally
            {
                listView.EndUpdate();
            }
        }

        /// <summary>
        /// Runs <paramref name="operation"/> while <paramref name="control"/> is disabled, then
        /// re-enables it (even on failure). Prevents double-clicks during async work.
        /// </summary>
        public static async Task RunDisabledAsync(this Control control, Func<Task> operation)
        {
            if (control == null) throw new ArgumentNullException(nameof(control));
            if (operation == null) throw new ArgumentNullException(nameof(operation));

            bool wasEnabled = control.Enabled;
            control.Enabled = false;
            try
            {
                await operation().ConfigureAwait(true);
            }
            finally
            {
                control.Enabled = wasEnabled;
            }
        }

        private static void BeginUpdateIfSupported(Control control)
        {
            switch (control)
            {
                case ListBox lb: lb.BeginUpdate(); break;
                case ListView lv: lv.BeginUpdate(); break;
                case ComboBox cb: cb.BeginUpdate(); break;
                case TreeView tv: tv.BeginUpdate(); break;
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
