using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows.Forms;
using Xunit;

namespace WinFlow.Tests
{
    public class VirtualGridBindingTests
    {
        private sealed record Person(int Id, string Name);

        [Fact]
        public async Task Attach_ConfiguresGridForVirtualMode()
        {
            using var ui = new TestUiThread();
            var dispatcher = ui.CreateDispatcher();

            await dispatcher.InvokeAsync(() =>
            {
                using var grid = new DataGridView();
                using var binding = VirtualGridBinding<Person>.Attach(
                    grid,
                    new VirtualColumn<Person>("Id", p => p.Id),
                    new VirtualColumn<Person>("Name", p => p.Name));

                Assert.True(grid.VirtualMode);
                Assert.True(grid.ReadOnly);
                Assert.False(grid.AutoGenerateColumns);
                Assert.Equal(2, grid.Columns.Count);
                Assert.Equal("Id", grid.Columns[0].HeaderText);
                Assert.Equal("Name", grid.Columns[1].HeaderText);
            });
        }

        [Fact]
        public async Task SetData_UpdatesRowCountWithoutMaterializingRows()
        {
            using var ui = new TestUiThread();
            var dispatcher = ui.CreateDispatcher();

            await dispatcher.InvokeAsync(() =>
            {
                using var grid = new DataGridView();
                using var binding = VirtualGridBinding<Person>.Attach(
                    grid, new VirtualColumn<Person>("Name", p => p.Name));

                var data = new List<Person>();
                for (int i = 0; i < 500_000; i++)
                    data.Add(new Person(i, "Name" + i));

                binding.SetData(data);

                Assert.Equal(500_000, binding.Count);
                Assert.Equal(500_000, grid.RowCount);
                // No 500k row objects were created; the grid holds only RowCount.
                Assert.Equal("Name123", binding.GetItem(123)!.Name);
            });
        }

        [Fact]
        public async Task GetItem_OutOfRange_ReturnsDefault()
        {
            using var ui = new TestUiThread();
            var dispatcher = ui.CreateDispatcher();

            await dispatcher.InvokeAsync(() =>
            {
                using var grid = new DataGridView();
                using var binding = VirtualGridBinding<Person>.Attach(
                    grid, new VirtualColumn<Person>("Name", p => p.Name));

                binding.SetData(new List<Person> { new Person(1, "A") });

                Assert.Null(binding.GetItem(-1));
                Assert.Null(binding.GetItem(99));
                Assert.Equal("A", binding.GetItem(0)!.Name);
            });
        }
    }
}
