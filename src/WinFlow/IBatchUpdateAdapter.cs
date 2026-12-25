using System.Windows.Forms;

namespace WinFlow
{
    /// <summary>
    /// Extensibility hook allowing third-party WinForms control suites (such as DevExpress,
    /// Telerik, or Syncfusion) to participate in <see cref="ControlExtensions.BatchUpdate{TControl}"/>
    /// without adding external package dependencies to WinFlow.
    /// </summary>
    public interface IBatchUpdateAdapter
    {
        /// <summary>
        /// Returns <see langword="true"/> when this adapter handles <paramref name="control"/>.
        /// </summary>
        bool CanHandle(Control control);

        /// <summary>
        /// Suspends painting/notifications on <paramref name="control"/> before a bulk update.
        /// </summary>
        void BeginUpdate(Control control);

        /// <summary>
        /// Resumes painting/notifications on <paramref name="control"/> after a bulk update.
        /// Always called in a <c>finally</c> block after a matching <see cref="BeginUpdate"/>.
        /// </summary>
        void EndUpdate(Control control);
    }
}
