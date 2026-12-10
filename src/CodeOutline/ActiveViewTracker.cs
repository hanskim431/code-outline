using System;
using System.ComponentModel.Composition;
using Microsoft.VisualStudio.Text.Editor;
using Microsoft.VisualStudio.Utilities;

namespace CodeOutline
{
    /// <summary>
    /// 마지막으로 포커스를 받은 문서 편집기를 기억한다.
    /// WinForms 디자이너 탭으로 옮겨도 마지막 C# 코드 뷰의 개요를 그대로 보여주기 위함.
    /// </summary>
    public static class ActiveViewTracker
    {
        public static IWpfTextView Current { get; private set; }
        public static event Action<IWpfTextView> Changed;

        internal static void Set(IWpfTextView view)
        {
            if (Current == view) return;
            Current = view;
            Changed?.Invoke(view);
        }

        internal static void Closed(IWpfTextView view)
        {
            if (Current == view) Set(null);
        }
    }

    [Export(typeof(IWpfTextViewCreationListener))]
    [ContentType("text")]
    [TextViewRole(PredefinedTextViewRoles.Document)]
    internal sealed class ActiveViewListener : IWpfTextViewCreationListener
    {
        public void TextViewCreated(IWpfTextView view)
        {
            view.GotAggregateFocus += (s, e) => ActiveViewTracker.Set(view);
            view.Closed += (s, e) => ActiveViewTracker.Closed(view);
            if (view.HasAggregateFocus) ActiveViewTracker.Set(view);
        }
    }
}
