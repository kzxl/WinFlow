# DevExpress Adapter (Source-Only Reference)

`WinFlow` stays **zero-dependency** and **MIT-licensed** with no commercial DevExpress assembly references.

To integrate `WinFlow` with DevExpress WinForms (`GridControl`/`GridView`, `TreeList`, `BaseListBoxControl`, and `SimpleButton`):

1. Copy [`DevExpressWinFlowAdapters.cs`](DevExpressWinFlowAdapters.cs) into your DevExpress-enabled WinForms project.
2. Call once during application startup (`Program.cs` or main form constructor):

```csharp
using WinFlow.Adapters.DevExpress;

DevExpressWinFlowAdapters.RegisterAll();
```

3. Use `BatchUpdate` and `ControlTriggerBinder` seamlessly:

```csharp
// Suspends GridControl + all BaseView data updates and guarantees EndUpdate in finally.
gridControl.BatchUpdate(gc =>
{
    gc.DataSource = rows;
});

// SimpleButton inherits Control (not ButtonBase), so use ControlTriggerBinder directly:
var binder = ControlTriggerBinder.Bind(simpleButtonLoad, loadCommand, busyText: "Loading...", cancelControl: simpleButtonCancel);
```

4. Pair with `ControlLifetime` so binders, scopes, and cancellation tokens dispose cleanly when a form or control closes:

```csharp
private readonly ControlLifetime _lifetime;

public MyForm()
{
    InitializeComponent();
    _lifetime = ControlLifetime.Attach(this);
    _lifetime.Track(ControlTriggerBinder.Bind(btnRefresh, _refreshCmd, "Loading..."));
}
```
