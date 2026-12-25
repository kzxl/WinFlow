// Source-only reference adapter for DevExpress WinForms controls.
// DO NOT add DevExpress NuGet references to the WinFlow library project.
// Copy this file directly into your own DevExpress-enabled WinForms application
// and call DevExpressWinFlowAdapters.RegisterAll() once during startup.

using System;
using System.Windows.Forms;
using DevExpress.XtraEditors;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Views.Base;
using DevExpress.XtraTreeList;

namespace WinFlow.Adapters.DevExpress
{
    /// <summary>
    /// Registers <see cref="IBatchUpdateAdapter"/> implementations for common DevExpress
    /// WinForms controls so <see cref="ControlExtensions.BatchUpdate{TControl}"/> collapses
    /// layout and repaint churn into a single frame.
    /// </summary>
    public static class DevExpressWinFlowAdapters
    {
        private static readonly IBatchUpdateAdapter GridControlAdapter = new DevExpressGridControlAdapter();
        private static readonly IBatchUpdateAdapter TreeListAdapter = new DevExpressTreeListAdapter();
        private static readonly IBatchUpdateAdapter ListBoxAdapter = new DevExpressListBoxAdapter();

        /// <summary>
        /// Registers all built-in DevExpress adapters with <see cref="ControlExtensions"/>.
        /// Safe to call multiple times (registration is idempotent).
        /// </summary>
        public static void RegisterAll()
        {
            ControlExtensions.RegisterBatchUpdateAdapter(ListBoxAdapter);
            ControlExtensions.RegisterBatchUpdateAdapter(TreeListAdapter);
            ControlExtensions.RegisterBatchUpdateAdapter(GridControlAdapter);
        }

        /// <summary>
        /// Unregisters all DevExpress adapters.
        /// </summary>
        public static void UnregisterAll()
        {
            ControlExtensions.UnregisterBatchUpdateAdapter(GridControlAdapter);
            ControlExtensions.UnregisterBatchUpdateAdapter(TreeListAdapter);
            ControlExtensions.UnregisterBatchUpdateAdapter(ListBoxAdapter);
        }

        /// <summary>
        /// Helper demonstrating how to bind an <see cref="AsyncCommand"/> to a DevExpress
        /// <see cref="SimpleButton"/> (which inherits <see cref="BaseButton"/> : <see cref="Control"/>,
        /// not <see cref="ButtonBase"/>).
        /// </summary>
        public static ControlTriggerBinder BindSimpleButton(
            SimpleButton button,
            AsyncCommand command,
            string? busyText = null,
            SimpleButton? cancelButton = null)
        {
            return ControlTriggerBinder.Bind(button, command, busyText, cancelButton);
        }

        private sealed class DevExpressGridControlAdapter : IBatchUpdateAdapter
        {
            public bool CanHandle(Control control) => control is GridControl;

            public void BeginUpdate(Control control)
            {
                var grid = (GridControl)control;
                grid.BeginUpdate();
                foreach (BaseView view in grid.ViewCollection)
                {
                    view.BeginDataUpdate();
                }
            }

            public void EndUpdate(Control control)
            {
                var grid = (GridControl)control;
                if (grid.IsDisposed || grid.Disposing)
                    return;

                foreach (BaseView view in grid.ViewCollection)
                {
                    view.EndDataUpdate();
                }
                grid.EndUpdate();
            }
        }

        private sealed class DevExpressTreeListAdapter : IBatchUpdateAdapter
        {
            public bool CanHandle(Control control) => control is TreeList;

            public void BeginUpdate(Control control) => ((TreeList)control).BeginUpdate();

            public void EndUpdate(Control control)
            {
                var tree = (TreeList)control;
                if (!tree.IsDisposed && !tree.Disposing)
                    tree.EndUpdate();
            }
        }

        private sealed class DevExpressListBoxAdapter : IBatchUpdateAdapter
        {
            public bool CanHandle(Control control) => control is BaseListBoxControl;

            public void BeginUpdate(Control control) => ((BaseListBoxControl)control).BeginUpdate();

            public void EndUpdate(Control control)
            {
                var list = (BaseListBoxControl)control;
                if (!list.IsDisposed && !list.Disposing)
                    list.EndUpdate();
            }
        }
    }
}
