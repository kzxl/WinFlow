using System;
using System.Collections.Generic;
using System.Windows.Forms;
using Xunit;

namespace WinFlow.Tests
{
    public class ControlLifetimeTests
    {
        private sealed class TrackingDisposable : IDisposable
        {
            private readonly string _name;
            private readonly List<string> _order;
            public int DisposeCount;

            public TrackingDisposable(string name, List<string> order)
            {
                _name = name;
                _order = order;
            }

            public void Dispose()
            {
                DisposeCount++;
                _order.Add(_name);
            }
        }

        [Fact]
        public void ControlLifetime_CancelsAndDisposesOnControlDispose()
        {
            var order = new List<string>();
            var control = new Panel();
            using var lifetime = ControlLifetime.Attach(control);
            var d1 = lifetime.Track(new TrackingDisposable("d1", order));
            var d2 = lifetime.Track(new TrackingDisposable("d2", order));
            lifetime.Register(() => order.Add("action"));

            Assert.False(lifetime.IsEnded);
            Assert.False(lifetime.Token.IsCancellationRequested);

            control.Dispose();

            Assert.True(lifetime.IsEnded);
            Assert.True(lifetime.Token.IsCancellationRequested);
            Assert.Equal(1, d1.DisposeCount);
            Assert.Equal(1, d2.DisposeCount);
            Assert.Equal(new[] { "action", "d2", "d1" }, order);
        }

        [Fact]
        public void ControlLifetime_EndsWhenFormCloses()
        {
            using var form = new Form();
            using var lifetime = ControlLifetime.Attach(form);
            bool callbackRan = false;
            lifetime.Register(() => callbackRan = true);

            form.Show();
            form.Close();

            Assert.True(lifetime.IsEnded);
            Assert.True(lifetime.Token.IsCancellationRequested);
            Assert.True(callbackRan);
        }

        [Fact]
        public void ControlLifetime_TrackAfterEnded_DisposesImmediately()
        {
            using var control = new Panel();
            using var lifetime = ControlLifetime.Attach(control);
            lifetime.End();

            var order = new List<string>();
            var d = lifetime.Track(new TrackingDisposable("late", order));

            Assert.Equal(1, d.DisposeCount);
        }

        [Fact]
        public void ControlLifetime_DoubleDisposeAndAlreadyDisposedControl_AreSafe()
        {
            var control = new Panel();
            control.Dispose();

            var lifetime = ControlLifetime.Attach(control);
            Assert.True(lifetime.IsEnded);
            Assert.True(lifetime.Token.IsCancellationRequested);

            lifetime.End();
            lifetime.Dispose();
            lifetime.Dispose();
        }
    }
}
