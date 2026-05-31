using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace WinFlow.Demo
{
    /// <summary>
    /// A single-form tour of WinFlow. Each tab demonstrates one feature and proves the UI
    /// stays responsive (the clock in the title bar keeps ticking during all operations).
    /// </summary>
    public sealed class MainForm : Form
    {
        private readonly UiDispatcher _ui;
        private readonly System.Windows.Forms.Timer _clock;

        // Backing data for the virtual grid / search.
        private readonly List<Product> _allProducts;

        public MainForm()
        {
            Text = "WinFlow Demo";
            Width = 900;
            Height = 640;
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 9f);

            // Capture the dispatcher on the UI thread.
            _ui = UiDispatcher.Capture();

            _allProducts = GenerateProducts(200_000);

            var tabs = new TabControl { Dock = DockStyle.Fill };
            tabs.TabPages.Add(BuildAsyncCommandTab());
            tabs.TabPages.Add(BuildProgressTab());
            tabs.TabPages.Add(BuildSearchTab());
            tabs.TabPages.Add(BuildVirtualGridTab());
            Controls.Add(tabs);

            // A live clock to visually prove the UI thread is never blocked.
            _clock = new System.Windows.Forms.Timer { Interval = 200 };
            _clock.Tick += (_, _) =>
                Text = $"WinFlow Demo  |  UI alive: {DateTime.Now:HH:mm:ss.f}";
            _clock.Start();
        }

        // ---- Tab 1: AsyncCommand + ButtonBinder (no double-click, cancel, busy text) ----
        private TabPage BuildAsyncCommandTab()
        {
            var page = new TabPage("AsyncCommand");
            var log = NewLog();

            var btnRun = new Button { Text = "Run long task", Left = 12, Top = 12, Width = 140, Height = 32 };
            var btnCancel = new Button { Text = "Cancel", Left = 164, Top = 12, Width = 100, Height = 32 };

            var command = new AsyncCommand(async token =>
            {
                Append(log, "Started. Click again (ignored) or Cancel.");
                for (int i = 1; i <= 10; i++)
                {
                    token.ThrowIfCancellationRequested();
                    await Task.Delay(400, token);
                    int step = i;
                    _ui.Post(() => Append(log, $"  step {step}/10"));
                }
                _ui.Post(() => Append(log, "Completed."));
            });
            command.Error += (_, e) => Append(log, "Error: " + e.Exception.Message);

            // One line wires: auto-disable, busy text, cancel button enablement.
            ButtonBinder.Bind(btnRun, command, busyText: "Running...", cancelButton: btnCancel);

            page.Controls.Add(btnRun);
            page.Controls.Add(btnCancel);
            page.Controls.Add(log);
            return page;
        }

        // ---- Tab 2: ThrottledProgress (smooth bar from a tight loop) ----
        private TabPage BuildProgressTab()
        {
            var page = new TabPage("Throttled progress");
            var log = NewLog();

            var bar = new ProgressBar { Left = 12, Top = 52, Width = 400, Height = 24, Maximum = 100 };
            var btn = new Button { Text = "Process 5,000,000 items", Left = 12, Top = 12, Width = 220, Height = 32 };

            var command = new AsyncCommand(async token =>
            {
                using var progress = new ThrottledProgress<int>(
                    _ui,
                    pct => bar.Value = pct,
                    TimeSpan.FromMilliseconds(50));

                int reportCount = 0;
                await BackgroundWork.RunCpuBound(ct =>
                {
                    const int total = 5_000_000;
                    long acc = 0;
                    for (int i = 1; i <= total; i++)
                    {
                        acc += i % 7;
                        // Report every iteration; ThrottledProgress coalesces the flood.
                        ((IProgress<int>)progress).Report((int)(i * 100L / total));
                        reportCount++;
                    }
                    return acc;
                }, token);

                progress.Flush();
                Append(log, $"Done. Reported {reportCount:N0} times, UI stayed smooth.");
            });

            ButtonBinder.Bind(btn, command, busyText: "Processing...");

            page.Controls.Add(btn);
            page.Controls.Add(bar);
            page.Controls.Add(log);
            return page;
        }

        // ---- Tab 3: AsyncDebouncer (search-as-you-type, auto-cancel, no stale results) ----
        private TabPage BuildSearchTab()
        {
            var page = new TabPage("Async search");
            var txt = new TextBox { Left = 12, Top = 12, Width = 400, PlaceholderText = "Type to search products..." };
            var list = new ListBox { Left = 12, Top = 44, Width = 400, Height = 480 };
            var status = new Label { Left = 424, Top = 14, Width = 400, Text = "Idle" };

            var debouncer = new AsyncDebouncer<string, IReadOnlyList<string>>(
                _ui,
                TimeSpan.FromMilliseconds(300),
                async (query, token) =>
                {
                    _ui.Post(() => status.Text = $"Searching '{query}'...");
                    // Simulate a slow backend; older requests get cancelled automatically.
                    await Task.Delay(500, token);
                    return _allProducts
                        .Where(p => p.Name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
                        .Take(200)
                        .Select(p => p.Name)
                        .ToList();
                },
                onResult: results =>
                {
                    list.AddRangeBatched(results.Cast<object>());
                    status.Text = $"{results.Count} match(es)";
                },
                onError: ex => status.Text = "Error: " + ex.Message);

            txt.TextChanged += (_, _) =>
            {
                list.Items.Clear();
                string q = txt.Text;
                if (string.IsNullOrWhiteSpace(q)) { status.Text = "Idle"; return; }
                debouncer.Invoke(q);
            };

            page.Controls.Add(txt);
            page.Controls.Add(list);
            page.Controls.Add(status);
            return page;
        }

        // ---- Tab 4: VirtualGridBinding (200k rows, instant) ----
        private TabPage BuildVirtualGridTab()
        {
            var page = new TabPage("Virtual grid (200k rows)");
            var grid = new DataGridView
            {
                Left = 12,
                Top = 12,
                Width = 850,
                Height = 540,
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom,
                RowHeadersVisible = false
            };

            var binding = VirtualGridBinding<Product>.Attach(
                grid,
                new VirtualColumn<Product>("Id", p => p.Id),
                new VirtualColumn<Product>("Name", p => p.Name),
                new VirtualColumn<Product>("Price", p => p.Price.ToString("C")),
                new VirtualColumn<Product>("Stock", p => p.Stock));

            grid.Columns[1].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;

            // Binds 200k rows instantly — no per-row objects are created.
            binding.SetData(_allProducts);

            page.Controls.Add(grid);
            return page;
        }

        private static ListBox NewLog() =>
            new ListBox { Left = 12, Top = 56, Width = 850, Height = 480, IntegralHeight = false };

        private static void Append(ListBox log, string message)
        {
            log.Items.Add($"{DateTime.Now:HH:mm:ss.fff}  {message}");
            log.TopIndex = log.Items.Count - 1;
        }

        private static List<Product> GenerateProducts(int count)
        {
            string[] adjectives = { "Red", "Fast", "Cool", "Smart", "Eco", "Pro", "Mini", "Mega" };
            string[] nouns = { "Widget", "Gadget", "Engine", "Module", "Sensor", "Panel", "Drive", "Node" };
            var rng = new Random(42);
            var list = new List<Product>(count);
            for (int i = 0; i < count; i++)
            {
                string name = $"{adjectives[i % adjectives.Length]} {nouns[(i / adjectives.Length) % nouns.Length]} #{i}";
                list.Add(new Product(i, name, (decimal)(rng.NextDouble() * 1000), rng.Next(0, 500)));
            }
            return list;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _clock.Dispose();
            base.Dispose(disposing);
        }
    }

    internal readonly record struct Product(int Id, string Name, decimal Price, int Stock);
}
