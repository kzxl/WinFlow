using System;
using System.Threading.Tasks;
using System.Windows.Forms;
using Xunit;

namespace WinFlow.Tests
{
    public class ControlTriggerAndButtonBinderTests
    {
        private sealed class ThirdPartyButton : Control
        {
            public void PerformClick() => OnClick(EventArgs.Empty);
        }

        [Fact]
        public async Task ControlTriggerBinder_WorksWithNonButtonBaseControl()
        {
            using var trigger = new ThirdPartyButton { Text = "Load", Enabled = true };
            using var cancel = new ThirdPartyButton { Text = "Cancel", Enabled = true };
            var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var command = new AsyncCommand(async _ => await gate.Task.ConfigureAwait(false));

            using var binder = ControlTriggerBinder.Bind(trigger, command, busyText: "Busy...", cancelControl: cancel);
            Assert.False(cancel.Enabled);

            var run = command.ExecuteAsync();
            Assert.False(trigger.Enabled);
            Assert.Equal("Busy...", trigger.Text);
            Assert.True(cancel.Enabled);

            gate.SetResult(true);
            await run;

            Assert.True(trigger.Enabled);
            Assert.Equal("Load", trigger.Text);
            Assert.False(cancel.Enabled);
        }

        [Fact]
        public async Task ControlTriggerBinder_AutoDisposesWhenTriggerDisposed()
        {
            var trigger = new ThirdPartyButton { Text = "Go", Enabled = true };
            var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var command = new AsyncCommand(async _ => await gate.Task.ConfigureAwait(false));

            var binder = ControlTriggerBinder.Bind(trigger, command, busyText: "Running");
            var run = command.ExecuteAsync();

            trigger.Dispose();
            Assert.True(binder.IsDisposed);

            gate.SetResult(true);
            await run; // Must not throw ObjectDisposedException.
        }

        [Fact]
        public async Task ControlTriggerBinder_CancelControlCancelsCommand()
        {
            using var trigger = new ThirdPartyButton();
            using var cancel = new ThirdPartyButton();
            var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var command = new AsyncCommand(async ct =>
            {
                started.SetResult(true);
                await Task.Delay(TimeSpan.FromSeconds(30), ct).ConfigureAwait(false);
            });

            using var binder = ControlTriggerBinder.Bind(trigger, command, cancelControl: cancel);
            var run = command.ExecuteAsync();
            await started.Task;

            cancel.PerformClick();
            await run;

            Assert.False(command.IsRunning);
            Assert.False(cancel.Enabled);
        }

        [Fact]
        public async Task ButtonBinder_GuardsAgainstDisposedButtonMidFlight()
        {
            var button = new Button { Text = "Save", Enabled = true };
            var cancelButton = new Button { Text = "Stop", Enabled = true };
            var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var command = new AsyncCommand(async _ => await gate.Task.ConfigureAwait(false));

            using var binder = ButtonBinder.Bind(button, command, busyText: "Saving...", cancelButton: cancelButton);
            var run = command.ExecuteAsync();

            button.Dispose();
            cancelButton.Dispose();
            gate.SetResult(true);

            await run; // Must not throw ObjectDisposedException.
        }

        [Fact]
        public void ControlTriggerBinder_DisposeIsIdempotent()
        {
            using var trigger = new ThirdPartyButton();
            var command = new AsyncCommand(_ => Task.CompletedTask);
            var binder = ControlTriggerBinder.Bind(trigger, command);

            binder.Dispose();
            binder.Dispose();

            Assert.True(binder.IsDisposed);
        }
    }
}
