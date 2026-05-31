using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace WinFlow
{
    /// <summary>
    /// Defines a column projected from a row of type <typeparamref name="TItem"/>
    /// for use with <see cref="VirtualGridBinding{TItem}"/>.
    /// </summary>
    public sealed class VirtualColumn<TItem>
    {
        /// <summary>Creates a column definition.</summary>
        /// <param name="header">Column header text.</param>
        /// <param name="valueSelector">Projects the cell value from a row item.</param>
        public VirtualColumn(string header, Func<TItem, object?> valueSelector)
        {
            Header = header ?? throw new ArgumentNullException(nameof(header));
            ValueSelector = valueSelector ?? throw new ArgumentNullException(nameof(valueSelector));
        }

        /// <summary>Column header text.</summary>
        public string Header { get; }

        /// <summary>Projects a cell value from a row item.</summary>
        public Func<TItem, object?> ValueSelector { get; }
    }

    /// <summary>
    /// Drives a <see cref="DataGridView"/> in <see cref="DataGridView.VirtualMode"/>, so it can
    /// display very large collections (hundreds of thousands of rows) without creating a row
    /// object per record. Only values for currently visible cells are requested.
    /// <para>
    /// The grid does not own the data; it asks this binding for cell values on demand via the
    /// <see cref="DataGridView.CellValueNeeded"/> event. Replace the data with <see cref="SetData"/>.
    /// </para>
    /// All members must be used on the UI thread.
    /// </summary>
    public sealed class VirtualGridBinding<TItem> : IDisposable
    {
        private readonly DataGridView _grid;
        private readonly IReadOnlyList<VirtualColumn<TItem>> _columns;
        private IReadOnlyList<TItem> _data = Array.Empty<TItem>();
        private bool _disposed;

        private VirtualGridBinding(DataGridView grid, IReadOnlyList<VirtualColumn<TItem>> columns)
        {
            _grid = grid;
            _columns = columns;
        }

        /// <summary>
        /// Attaches virtual-mode binding to <paramref name="grid"/> with the given columns.
        /// Configures the grid for read-only virtual display and adds the column headers.
        /// </summary>
        public static VirtualGridBinding<TItem> Attach(
            DataGridView grid,
            params VirtualColumn<TItem>[] columns)
        {
            if (grid == null) throw new ArgumentNullException(nameof(grid));
            if (columns == null || columns.Length == 0)
                throw new ArgumentException("At least one column is required.", nameof(columns));

            var binding = new VirtualGridBinding<TItem>(grid, columns);

            grid.AutoGenerateColumns = false;
            grid.VirtualMode = true;
            grid.ReadOnly = true;
            grid.AllowUserToAddRows = false;
            grid.AllowUserToDeleteRows = false;
            grid.RowCount = 0;

            grid.Columns.Clear();
            foreach (var col in columns)
            {
                grid.Columns.Add(new DataGridViewTextBoxColumn
                {
                    HeaderText = col.Header,
                    ReadOnly = true,
                    SortMode = DataGridViewColumnSortMode.NotSortable
                });
            }

            grid.CellValueNeeded += binding.OnCellValueNeeded;
            return binding;
        }

        /// <summary>Number of rows currently bound.</summary>
        public int Count => _data.Count;

        /// <summary>
        /// Replaces the backing data and refreshes the grid. O(1) regardless of size, because
        /// the grid only re-requests visible cells. Safe to call with very large lists.
        /// </summary>
        public void SetData(IReadOnlyList<TItem> data)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(VirtualGridBinding<TItem>));
            _data = data ?? Array.Empty<TItem>();

            // Setting RowCount triggers the grid to re-query visible cells only.
            _grid.RowCount = _data.Count;
            _grid.Invalidate();
        }

        /// <summary>Returns the item backing a given row index, or default if out of range.</summary>
        public TItem? GetItem(int rowIndex)
        {
            if (rowIndex < 0 || rowIndex >= _data.Count) return default;
            return _data[rowIndex];
        }

        private void OnCellValueNeeded(object? sender, DataGridViewCellValueEventArgs e)
        {
            if (e.RowIndex < 0 || e.RowIndex >= _data.Count) return;
            if (e.ColumnIndex < 0 || e.ColumnIndex >= _columns.Count) return;

            var item = _data[e.RowIndex];
            e.Value = _columns[e.ColumnIndex].ValueSelector(item);
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _grid.CellValueNeeded -= OnCellValueNeeded;
        }
    }
}
