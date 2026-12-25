# Changelog

All notable changes to **WinFlow** are documented in this file.

## [1.0.0] - 2026-12-25

### Added
- `IBatchUpdateAdapter` interface and thread-safe `ControlExtensions.RegisterBatchUpdateAdapter` / `UnregisterBatchUpdateAdapter` (copy-on-write snapshot array; newest registered adapter takes precedence; `EndUpdate` guaranteed in `finally`).
- `ControlTriggerBinder` accepting any `System.Windows.Forms.Control` (not restricted to `ButtonBase`) with optional `busyText`, optional `cancelControl`, disposal guards, and automatic cleanup on `trigger.Disposed`.
- `ControlLifetime` binding a `CancellationTokenSource`, child `IDisposable` resources, and cleanup callbacks to `Form.FormClosed` / `Control.Disposed` with thread-safe, once-only shutdown.
- `LatestWinsScope` for master-detail, tab-switch, and manual-refresh async races (generation-stamped CTS cancellation, stale-result discard, UI-thread re-check).
- `ProgressBinder`, `ProgressBinding`, and `ProgressSnapshot` combining `ThrottledProgress<T>` and `UiDispatcher` with `ProgressBar` min/max clamping, marquee support, and disposal guards.
- `ControlExtensions.RunDisabledAsync(Func<CancellationToken, Task>, CancellationToken)` overload.
- Source-only DevExpress adapter reference under `docs/adapters/devexpress/`.

### Fixed
- `ControlExtensions.RunDisabledAsync`, `BatchUpdate`, `AddRangeBatched`, and `ButtonBinder` now guard against `IsDisposed`/`Disposing` before reading or mutating control state.
- `ButtonBinder` automatically disposes when its bound button is disposed.
- `Directory.Build.props` package metadata updated to `kzxl` / `https://github.com/kzxl/WinFlow`.

## [0.2.0] - 2026-12-01

### Added
- Initial public release with `UiDispatcher`, `AsyncCommand`, `ButtonBinder`, `ThrottledProgress<T>`, `Debouncer`, `Throttler`, `AsyncDebouncer<TIn,TOut>`, `VirtualGridBinding<T>`, `ControlExtensions`, `BackgroundWork`, and `TaskExtensions`.
