using System.Runtime.InteropServices;
using Microsoft.VisualStudio.Imaging;
using Microsoft.VisualStudio.Shell;

namespace CodeOutline
{
    [Guid("44dd17a3-eed0-4d31-8b82-308c23979cf4")]
    public sealed class OutlineToolWindow : ToolWindowPane
    {
        readonly OutlineControl _control;

        public OutlineToolWindow() : base(null)
        {
            Caption = "Code Outline";
            BitmapImageMoniker = KnownMonikers.DocumentOutline;
            _control = new OutlineControl();
            Content = _control;
        }

        protected override void OnClose()
        {
            _control.Shutdown();
            base.OnClose();
        }
    }
}
