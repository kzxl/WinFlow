# WinFlow

[![CI](https://github.com/kzxl/WinFlow/actions/workflows/ci.yml/badge.svg)](https://github.com/kzxl/WinFlow/actions/workflows/ci.yml)
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)
[![Targets](https://img.shields.io/badge/.NET-net462%20%7C%20net8.0--windows-512BD4.svg)](src/WinFlow/WinFlow.csproj)

Async and UI-thread toolkit for **Windows Forms** with **zero runtime dependencies**.
Keeps the UI thread responsive across legacy **.NET Framework 4.6.2** and modern **.NET 8+ (Windows)** applications:
safe marshalling, re-entrancy-safe async commands, third-party control adapters, lifetime-bound cancellation, latest-wins async scopes, throttled progress binding, debounce/throttle, virtual grids, and batched updates.

## Compatibility Matrix

| Target Framework | Runtime Dependencies | Notes |
|------------------|----------------------|-------|
| `net462` | None (`0`) | Uses `Microsoft.NETFramework.ReferenceAssemblies` at build time only (`PrivateAssets="all"`). |
| `net8.0-windows` | None (`0`) | Full `UseWindowsForms` support. |

## Install

```bash
dotnet add package WinFlow
```

## Quick Start

Capture a dispatcher once on the UI thread:

```csharp
private readonly UiDispatcher _ui = UiDispatcher.Capture();
```

### 1. Third-Party-Friendly Trigger & Batch Update

```csharp
// Works with Button, ToolStrip-wrapped controls, or third-party controls (e.g., DevExpress SimpleButton).
using var lifetime = ControlLifetime.Attach(this);

var loadCommand = new AsyncCommand(async ct =>
{
    var rows = await LoadRowsAsync(ct);
    _ui.Post(() => myGrid.BatchUpdate(g => g.DataSource = rows));
});

lifetime.Track(ControlTriggerBinder.Bind(btnLoad, loadCommand, busyText: "Loading...", cancelControl: btnCancel));
```

See the [DevExpress source-only adapter guide](docs/adapters/devexpress/README.md) to hook `GridControl`, `TreeList`, and `BaseListBoxControl` into `BatchUpdate` without adding commercial dependencies to `WinFlow`.

### 2. Latest-Wins Async Race Protection

```csharp
private readonly LatestWinsScope _detailScope = new();

private async void OnSelectionChanged(object sender, EventArgs e)
{
    var id = GetSelectedId();
    await _detailScope.RunAsync(
        ct => FetchDetailsAsync(id, ct),
        details => RenderDetails(details),
        dispatcher: _ui);
}
```

### 3. Throttled Progress Binding

```csharp
using var progress = ProgressBinder.Bind(progressBar, statusLabel, minInterval: TimeSpan.FromMilliseconds(50), dispatcher: _ui);

await BackgroundWork.RunCpuBound(ct =>
{
    for (int i = 0; i <= 100; i++)
    {
        Work(i);
        progress.Report(ProgressSnapshot.FromPercent(i, $"Step {i}/100"));
    }
});

progress.Flush();
```

### 4. Disposal-Safe Control Helpers

```csharp
// Safely disables control, awaits cancellable work, restores Enabled only if not disposed.
await btnSave.RunDisabledAsync(ct => SaveAsync(ct), lifetime.Token);
```

### 5. Debounce, Throttle & Async Search

```csharp
var search = new AsyncDebouncer<string, IReadOnlyList<Item>>(
    _ui,
    TimeSpan.FromMilliseconds(300),
    operation: (query, ct) => SearchAsync(query, ct),
    onResult: items => grid.DataSource = items,
    onError: ex => statusLabel.Text = ex.Message);
```

### 6. Virtual Grids

```csharp
var binding = VirtualGridBinding<Item>.Attach(
    grid,
    new VirtualColumn<Item>("Id", x => x.Id),
    new VirtualColumn<Item>("Name", x => x.Name));

binding.SetData(items);
```

## API Overview

| Type | Purpose |
|------|---------|
| `UiDispatcher` | Context-based marshalling (`Post`, `Send`, `InvokeAsync`) that survives handle recreation. |
| `AsyncCommand` | Re-entrancy-safe async command with cancellation and error events. |
| `ButtonBinder` | Disposal-safe `AsyncCommand` binder for `ButtonBase` controls. |
| `ControlTriggerBinder` | Disposal-safe, auto-cleaning `AsyncCommand` binder for **any** `Control`. |
| `ControlExtensions` | `BatchUpdate` (with pluggable adapters), `AddRangeBatched`, disposal-safe `RunDisabledAsync`. |
| `IBatchUpdateAdapter` | Hook for third-party control suites to participate in `BatchUpdate`. |
| `ControlLifetime` | Binds a `CancellationTokenSource`, child disposables, and cleanup actions to `FormClosed`/`Disposed`. |
| `LatestWinsScope` | Cancels prior in-flight operations and discards stale async results via generation tokens. |
| `ProgressBinder` / `ProgressBinding` / `ProgressSnapshot` | Throttled, clamped, disposal-safe `IProgress<ProgressSnapshot>` binding for `ProgressBar` and `Label`. |
| `ThrottledProgress<T>` | Coalesced, rate-limited `IProgress<T>` delivered on the UI thread. |
| `Debouncer` | Trailing-edge quiet-period callback helper. |
| `Throttler` | Leading-edge rate limiter for resize/scroll events. |
| `AsyncDebouncer<TIn,TOut>` | Debounced async search with cancellation and out-of-order result protection. |
| `VirtualGridBinding<T>` | O(1) virtual-mode binding for `DataGridView`. |
| `BackgroundWork` | `RunCpuBound` helpers with cancellation support. |
| `TaskExtensions` | `SafeFireAndForget` and `WithTimeout`. |

## Build, Test & Pack

```bash
dotnet restore WinFlow.slnx
dotnet build WinFlow.slnx -c Release --no-restore
dotnet test WinFlow.slnx -c Release --no-build --verbosity minimal
dotnet pack src/WinFlow/WinFlow.csproj -c Release --no-build -o artifacts/packages
```

## License

MIT. See [LICENSE](LICENSE).
