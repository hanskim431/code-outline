using System.ComponentModel;
using System.Windows;
using Microsoft.VisualStudio.Imaging;
using Microsoft.VisualStudio.Imaging.Interop;

namespace CodeOutline
{
    /// <summary>화면에 보이는 한 줄. 트리를 펼친 상태대로 평탄화한 목록의 원소.</summary>
    public sealed class OutlineRow : INotifyPropertyChanged
    {
        public OutlineRow(OutlineNode node, int level, bool hasChildren, bool expanded, string filter)
        {
            Node = node;
            Indent = new Thickness(level * 12, 0, 0, 0);
            HasChildren = hasChildren;
            _expanded = expanded;

            var name = node.Name;
            int i = string.IsNullOrEmpty(filter) ? -1 : name.IndexOf(filter, System.StringComparison.OrdinalIgnoreCase);
            if (i >= 0)
            {
                NamePre = name.Substring(0, i);
                NameMatch = name.Substring(i, filter.Length);
                NamePost = name.Substring(i + filter.Length);
            }
            else NamePre = name;
        }

        public OutlineNode Node { get; }
        public Thickness Indent { get; }
        public bool HasChildren { get; }
        public Visibility ExpanderVisibility => HasChildren ? Visibility.Visible : Visibility.Hidden;

        bool _expanded;
        public bool IsExpanded
        {
            get => _expanded;
            set { _expanded = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Glyph))); }
        }
        public string Glyph => _expanded ? "" : ""; // Segoe MDL2: ChevronDown / ChevronRight

        public string NamePre { get; }
        public string NameMatch { get; }
        public string NamePost { get; }
        public string Params => Node.Params;
        public string TypeText => Node.Type == null ? null : " : " + Node.Type;
        public bool IsRegion => Node.Kind == OutlineKind.Region;
        public string ToolTip => Node.Label + "  —  " + (Node.Line + 1) + "행";

        public ImageMoniker Moniker => MonikerFor(Node);

        public event PropertyChangedEventHandler PropertyChanged;

        static ImageMoniker MonikerFor(OutlineNode n)
        {
            var a = n.Access;
            switch (n.Kind)
            {
                case OutlineKind.Region: return KnownMonikers.FolderClosed;
                case OutlineKind.Namespace: return KnownMonikers.Namespace;
                case OutlineKind.Class: return Pick(a, KnownMonikers.ClassPublic, KnownMonikers.ClassInternal, KnownMonikers.ClassProtected, KnownMonikers.ClassPrivate);
                case OutlineKind.Interface: return Pick(a, KnownMonikers.InterfacePublic, KnownMonikers.InterfaceInternal, KnownMonikers.InterfaceProtected, KnownMonikers.InterfacePrivate);
                case OutlineKind.Struct: return Pick(a, KnownMonikers.StructurePublic, KnownMonikers.StructureInternal, KnownMonikers.StructureProtected, KnownMonikers.StructurePrivate);
                case OutlineKind.Enum: return Pick(a, KnownMonikers.EnumerationPublic, KnownMonikers.EnumerationInternal, KnownMonikers.EnumerationProtected, KnownMonikers.EnumerationPrivate);
                case OutlineKind.EnumMember: return KnownMonikers.EnumerationItemPublic;
                case OutlineKind.Delegate: return Pick(a, KnownMonikers.DelegatePublic, KnownMonikers.DelegateInternal, KnownMonikers.DelegateProtected, KnownMonikers.DelegatePrivate);
                case OutlineKind.Constant: return Pick(a, KnownMonikers.ConstantPublic, KnownMonikers.ConstantInternal, KnownMonikers.ConstantProtected, KnownMonikers.ConstantPrivate);
                case OutlineKind.Field: return Pick(a, KnownMonikers.FieldPublic, KnownMonikers.FieldInternal, KnownMonikers.FieldProtected, KnownMonikers.FieldPrivate);
                case OutlineKind.Event: return Pick(a, KnownMonikers.EventPublic, KnownMonikers.EventInternal, KnownMonikers.EventProtected, KnownMonikers.EventPrivate);
                case OutlineKind.Property:
                case OutlineKind.Indexer: return Pick(a, KnownMonikers.PropertyPublic, KnownMonikers.PropertyInternal, KnownMonikers.PropertyProtected, KnownMonikers.PropertyPrivate);
                case OutlineKind.Operator: return Pick(a, KnownMonikers.OperatorPublic, KnownMonikers.OperatorInternal, KnownMonikers.OperatorProtected, KnownMonikers.OperatorPrivate);
                default: return Pick(a, KnownMonikers.MethodPublic, KnownMonikers.MethodInternal, KnownMonikers.MethodProtected, KnownMonikers.MethodPrivate);
            }
        }

        static ImageMoniker Pick(OutlineAccess a, ImageMoniker pub, ImageMoniker intl, ImageMoniker prot, ImageMoniker priv) =>
            a == OutlineAccess.Public ? pub : a == OutlineAccess.Internal ? intl : a == OutlineAccess.Protected ? prot : priv;
    }
}
