using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.ComponentModelHost;
using Microsoft.VisualStudio.Editor;
using Microsoft.VisualStudio.Imaging;
using Microsoft.VisualStudio.Settings;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using Microsoft.VisualStudio.Shell.Settings;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Editor;
using Microsoft.VisualStudio.Text.Formatting;
using Microsoft.VisualStudio.Text.Outlining;
using Microsoft.VisualStudio.TextManager.Interop;
using Task = System.Threading.Tasks.Task;

// 이 컨트롤의 모든 처리기는 WPF UI 스레드(= VS 주 스레드)에서만 호출됨
#pragma warning disable VSTHRD010

namespace CodeOutline
{
    public partial class OutlineControl : UserControl
    {
        enum SortMode { Position = 0, Name = 1, Kind = 2 }
        const string SettingsCollection = "CodeOutline";

        readonly DispatcherTimer _debounce;
        readonly Dictionary<string, HashSet<string>> _collapsedByDoc = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        HashSet<string> _collapsed = new HashSet<string>();

        IWpfTextView _view;          // 현재 개요를 보여주는 C# 편집기 (없으면 null)
        string _docKey;
        string _emptyReason;
        ITextSnapshot _parsedSnapshot;
        OutlineNode _root;
        List<OutlineRow> _rows = new List<OutlineRow>();
        int _parseVersion;
        bool _dirty;
        bool _follow = true;
        bool _suppressFollow;
        SortMode _sort;
        WritableSettingsStore _settings;

        public OutlineControl()
        {
            InitializeComponent();

            // 입력이 멈추고 0.5초 뒤 한 번만 다시 분석 (저장과 무관)
            _debounce = new DispatcherTimer(DispatcherPriority.Background, Dispatcher) { Interval = TimeSpan.FromMilliseconds(500) };
            _debounce.Tick += (s, e) => { _debounce.Stop(); Reparse(); };

            LoadSettings();
            ActiveViewTracker.Changed += OnActiveViewChanged;
            IsVisibleChanged += (s, e) => { if (IsVisible && (_dirty || _root == null)) Reparse(); };
            Loaded += (s, e) => { if (_view == null) Attach(ActiveViewTracker.Current ?? GetActiveViewFallback()); };
        }

        public void Shutdown()
        {
            ActiveViewTracker.Changed -= OnActiveViewChanged;
            Attach(null);
        }

        #region 문서 추적

        void OnActiveViewChanged(IWpfTextView view)
        {
            if (view == null)
            {
                // 현재 보고 있던 편집기가 닫힘
                if (_view != null && _view.IsClosed) Attach(null);
                return;
            }
            Attach(view);
        }

        void Attach(IWpfTextView view)
        {
            if (view != null && view == _view) return;

            if (_view != null)
            {
                _view.TextBuffer.Changed -= OnBufferChanged;
                _view.Caret.PositionChanged -= OnCaretMoved;
                if (_docKey != null) _collapsedByDoc[_docKey] = _collapsed;
            }
            _debounce.Stop();
            _view = null;
            _root = null;
            _parsedSnapshot = null;
            _docKey = null;
            _parseVersion++;

            if (view == null || view.IsClosed)
                _emptyReason = "C# 파일을 열면 개요가 여기에 표시됩니다.";
            else if (!view.TextBuffer.ContentType.IsOfType("CSharp"))
                _emptyReason = "이 문서는 개요를 지원하지 않습니다. (C# 파일만 지원)";
            else
            {
                _view = view;
                _emptyReason = null;
                _docKey = GetFilePath(view) ?? ("#" + view.GetHashCode());
                if (!_collapsedByDoc.TryGetValue(_docKey, out _collapsed)) _collapsed = new HashSet<string>();
                _view.TextBuffer.Changed += OnBufferChanged;
                _view.Caret.PositionChanged += OnCaretMoved;
            }
            Reparse();
        }

        static string GetFilePath(ITextView view) =>
            view.TextBuffer.Properties.TryGetProperty(typeof(ITextDocument), out ITextDocument doc) ? doc.FilePath : null;

        static IWpfTextView GetActiveViewFallback()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            try
            {
                var tm = Package.GetGlobalService(typeof(SVsTextManager)) as IVsTextManager;
                if (tm == null || tm.GetActiveView(1, null, out IVsTextView vsView) != VSConstants.S_OK || vsView == null) return null;
                var cm = Package.GetGlobalService(typeof(SComponentModel)) as IComponentModel;
                return cm?.GetService<IVsEditorAdaptersFactoryService>()?.GetWpfTextView(vsView);
            }
            catch { return null; }
        }

        #endregion

        #region 분석

        void OnBufferChanged(object sender, TextContentChangedEventArgs e)
        {
            _debounce.Stop();
            _debounce.Start();
        }

        void Reparse()
        {
            if (_view == null) { RebuildRows(); return; }
            // 창이 숨겨져 있으면 분석하지 않고, 다시 보일 때 분석
            if (!IsVisible) { _dirty = true; return; }
            _dirty = false;

            var snapshot = _view.TextSnapshot;
            var version = ++_parseVersion;
            if (_root == null) { EmptyText.Text = "분석 중…"; EmptyText.Visibility = Visibility.Visible; }

            _ = ThreadHelper.JoinableTaskFactory.RunAsync(async () =>
            {
                OutlineNode root;
                try
                {
                    // 문법 트리만 만든다 (타입 분석 없음) → 큰 파일도 빠름
                    root = await Task.Run(() => OutlineBuilder.Build(snapshot.GetText()));
                }
                catch (Exception ex)
                {
                    await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
                    if (version == _parseVersion) { EmptyText.Text = "개요를 만들지 못했습니다: " + ex.Message; EmptyText.Visibility = Visibility.Visible; }
                    return;
                }
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
                if (version != _parseVersion) return; // 그 사이 문서가 바뀜
                _root = root;
                _parsedSnapshot = snapshot;
                RebuildRows();
                if (_follow) SyncToCaret();
            });
        }

        #endregion

        #region 목록 만들기

        string Filter => FilterBox.Text.Trim();

        void RebuildRows()
        {
            var selectedKey = (List.SelectedItem as OutlineRow)?.Node.Key;
            var filter = Filter;
            var filtering = filter.Length > 0;
            var rows = new List<OutlineRow>();

            if (_root != null) Walk(_root.Children, 0);

            void Walk(List<OutlineNode> nodes, int level)
            {
                foreach (var n in Sorted(nodes))
                {
                    if (filtering && !SubtreeMatches(n, filter)) continue;
                    var hasKids = n.Children.Count > 0;
                    var expanded = filtering || !_collapsed.Contains(n.Key);
                    rows.Add(new OutlineRow(n, level, hasKids, expanded, filtering && Matches(n, filter) ? filter : null));
                    if (hasKids && expanded) Walk(n.Children, level + 1);
                }
            }

            // 목록을 갈아끼워도 스크롤 위치가 맨 위로 튀지 않게 유지
            var sv = _scrollViewer ?? (_scrollViewer = FindChild<ScrollViewer>(List));
            var offset = sv?.VerticalOffset ?? 0;

            _rows = rows;
            List.ItemsSource = rows;
            if (selectedKey != null)
            {
                var sel = rows.FirstOrDefault(r => r.Node.Key == selectedKey);
                if (sel != null) List.SelectedItem = sel;
            }
            if (sv != null && offset > 0)
            {
                List.UpdateLayout();
                sv.ScrollToVerticalOffset(offset);
            }

            FilterHint.Visibility = FilterBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (rows.Count == 0)
            {
                EmptyText.Text = _emptyReason
                    ?? (_root == null ? "분석 중…"
                    : filtering ? $"'{filter}'와(과) 일치하는 기호가 없습니다."
                    : "기호가 없습니다.");
                EmptyText.Visibility = Visibility.Visible;
            }
            else EmptyText.Visibility = Visibility.Collapsed;
        }

        IEnumerable<OutlineNode> Sorted(List<OutlineNode> nodes)
        {
            switch (_sort)
            {
                case SortMode.Name:
                    return nodes.OrderBy(n => n.Kind == OutlineKind.Region).ThenBy(n => n.Name, StringComparer.CurrentCultureIgnoreCase);
                case SortMode.Kind:
                    return nodes.OrderBy(n => (int)n.Kind).ThenBy(n => n.Name, StringComparer.CurrentCultureIgnoreCase);
                default:
                    return nodes; // 이미 위치 순
            }
        }

        ScrollViewer _scrollViewer;

        static T FindChild<T>(DependencyObject parent) where T : DependencyObject
        {
            if (parent == null) return null;
            for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var c = System.Windows.Media.VisualTreeHelper.GetChild(parent, i);
                if (c is T t) return t;
                var r = FindChild<T>(c);
                if (r != null) return r;
            }
            return null;
        }

        static bool Matches(OutlineNode n, string f) => n.Name.IndexOf(f, StringComparison.OrdinalIgnoreCase) >= 0;
        static bool SubtreeMatches(OutlineNode n, string f) => Matches(n, f) || n.Children.Any(c => SubtreeMatches(c, f));

        #endregion

        #region 이동

        void Navigate(OutlineNode node, bool focusEditor)
        {
            if (_view == null || _view.IsClosed || _parsedSnapshot == null) return;

            var pos = Math.Min(node.NavPosition, _parsedSnapshot.Length);
            // 분석 이후 편집이 있었어도 위치를 현재 스냅샷으로 옮겨서 이동
            var pt = new SnapshotPoint(_parsedSnapshot, pos).TranslateTo(_view.TextSnapshot, PointTrackingMode.Negative);

            _suppressFollow = true;
            try
            {
                _view.Selection.Clear();
                _view.Caret.MoveTo(pt);
                var line = _view.GetTextViewLineContainingBufferPosition(pt);
                if (line == null || line.VisibilityState != VisibilityState.FullyVisible)
                    _view.ViewScroller.EnsureSpanVisible(new SnapshotSpan(pt, 0), EnsureSpanVisibleOptions.AlwaysCenter);
            }
            finally { _suppressFollow = false; }

            if (focusEditor) FocusEditor();
        }

        void FocusEditor()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            try
            {
                var path = GetFilePath(_view);
                if (path != null)
                {
                    // 디자이너 탭이 열려 있어도 코드 보기로 전환
                    VsShellUtilities.OpenDocument(ServiceProvider.GlobalProvider, path, VSConstants.LOGVIEWID_Code,
                        out _, out _, out IVsWindowFrame frame);
                    frame?.Show();
                }
            }
            catch { /* 무시하고 포커스만 시도 */ }
            Keyboard.Focus(_view.VisualElement);
        }

        /// <summary>기호의 코드 범위 전체를 선택 (메서드면 선언부터 닫는 중괄호까지, region이면 #region~#endregion).</summary>
        void SelectNode(OutlineNode node)
        {
            if (_view == null || _view.IsClosed || _parsedSnapshot == null) return;

            var len = _parsedSnapshot.Length;
            var cur = _view.TextSnapshot;
            var start = new SnapshotPoint(_parsedSnapshot, Math.Min(node.Start, len)).TranslateTo(cur, PointTrackingMode.Negative);
            var end = new SnapshotPoint(_parsedSnapshot, Math.Min(node.End, len)).TranslateTo(cur, PointTrackingMode.Positive);
            if (end < start) end = start;
            var span = new SnapshotSpan(start, end);

            _suppressFollow = true;
            try
            {
                // 선택할 범위 안에 접혀 있는 영역(region, 메서드 등)과 범위를 감싼 접힌 영역을 모두 펼침
                ExpandCollapsed(span);

                // 캐럿을 선택 시작에 두어 선언부가 화면에 보이게 함
                _view.Selection.Select(span, isReversed: true);
                _view.Caret.MoveTo(start);
                var line = _view.GetTextViewLineContainingBufferPosition(start);
                if (line == null || line.VisibilityState != VisibilityState.FullyVisible)
                    _view.ViewScroller.EnsureSpanVisible(new SnapshotSpan(start, 0), EnsureSpanVisibleOptions.AlwaysCenter);
            }
            finally { _suppressFollow = false; }

            FocusEditor();
        }

        void ExpandCollapsed(SnapshotSpan span)
        {
            try
            {
                var cm = Package.GetGlobalService(typeof(SComponentModel)) as IComponentModel;
                var mgr = cm?.GetService<IOutliningManagerService>()?.GetOutliningManager(_view);
                mgr?.ExpandAll(span, c => true);
            }
            catch { /* 펼치기 실패해도 선택은 진행 */ }
        }

        // 더블클릭의 두 번째 버튼 떼기가 Navigate를 다시 불러 선택을 지우지 않도록 막음
        DateTime _lastDoubleClick = DateTime.MinValue;

        // ▶ 버튼(트리 펼치기/접기)에서 온 클릭인지. 이 버튼은 개요 트리만 바꾸고 코드에는 영향을 주지 않아야 함
        static bool IsFromExpander(object source)
        {
            // 글자(Run 등 ContentElement)는 Visual이 아니라 VisualTreeHelper.GetParent가 예외를 던짐 → 논리 트리로 올라감
            try
            {
                for (var d = source as DependencyObject; d != null && !(d is ListBoxItem); d = ParentOf(d))
                    if (d is System.Windows.Controls.Primitives.ButtonBase) return true;
            }
            catch { }
            return false;
        }

        static DependencyObject ParentOf(DependencyObject d)
        {
            if (d is System.Windows.Media.Visual || d is System.Windows.Media.Media3D.Visual3D)
                return System.Windows.Media.VisualTreeHelper.GetParent(d);
            return (d as FrameworkContentElement)?.Parent ?? LogicalTreeHelper.GetParent(d);
        }

        void Row_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            // 이벤트 처리기에서 예외가 새면 VS 전체가 종료되므로 반드시 잡음
            try
            {
                if (CtrlDown || IsFromExpander(e.OriginalSource)) return; // Ctrl+클릭은 접기 전용
                if ((DateTime.UtcNow - _lastDoubleClick).TotalMilliseconds < 500) return;
                if ((sender as ListBoxItem)?.DataContext is OutlineRow row) Navigate(row.Node, focusEditor: false);
            }
            catch { }
        }

        // 더블클릭: 접혀 있던 region·메서드를 펼치고 코드 전체를 선택
        void Row_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            try
            {
                if (CtrlDown || IsFromExpander(e.OriginalSource)) { e.Handled = true; return; }
                if ((sender as ListBoxItem)?.DataContext is OutlineRow row)
                {
                    _lastDoubleClick = DateTime.UtcNow;
                    SelectNode(row.Node);
                    e.Handled = true;
                }
            }
            catch { }
        }

        static bool CtrlDown => (Keyboard.Modifiers & ModifierKeys.Control) != 0;

        // Ctrl+클릭: 그 기호(메서드·region 등)의 코드 블록을 편집기에서 접기/펼치기 토글
        // (버튼 누름 단계에서 처리하고 Handled로 막아야 ListBox의 Ctrl+클릭 선택 해제가 일어나지 않음)
        void Row_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            try
            {
                if (!CtrlDown || IsFromExpander(e.OriginalSource)) return;
                if ((sender as ListBoxItem)?.DataContext is OutlineRow row)
                {
                    List.SelectedItem = row;
                    ToggleFold(row.Node);
                    e.Handled = true;
                }
            }
            catch { }
        }

        /// <summary>
        /// Ctrl+클릭 토글. 그 기호(메서드·region 등)의 블록이 접혀 있거나 감싼 region이 접혀 있어 안 보이면
        /// 그 블록과 감싼 것들만 펼치고, 보이게 펼쳐져 있으면 그 블록을 접음. 안쪽의 다른 접힘 상태는 건드리지 않음.
        /// </summary>
        void ToggleFold(OutlineNode node)
        {
            if (_view == null || _view.IsClosed || _parsedSnapshot == null) return;
            var len = _parsedSnapshot.Length;
            var cur = _view.TextSnapshot;
            var start = new SnapshotPoint(_parsedSnapshot, Math.Min(node.Start, len)).TranslateTo(cur, PointTrackingMode.Negative);
            var end = new SnapshotPoint(_parsedSnapshot, Math.Min(node.End, len)).TranslateTo(cur, PointTrackingMode.Positive);
            if (end < start) return;
            // 접기 영역은 선언 줄 끝이나 다음 줄에서 시작하므로 줄 단위로 비교
            var from = start.GetContainingLine().Start;
            var to = end.GetContainingLine().End;

            var cm = Package.GetGlobalService(typeof(SComponentModel)) as IComponentModel;
            var mgr = cm?.GetService<IOutliningManagerService>()?.GetOutliningManager(_view);
            if (mgr == null) return;

            // 기호 범위 안에 들어가는 접기 영역 중 가장 큰 것 = 그 메서드(또는 region) 자체의 블록
            ICollapsible target = null;
            foreach (var c in mgr.GetAllRegions(new SnapshotSpan(from, to)))
            {
                var ext = c.Extent.GetSpan(cur);
                if (ext.Start < from || ext.End > to) continue;
                if (target == null || ext.Length > target.Extent.GetSpan(cur).Length) target = c;
            }
            var targetExt = target?.Extent.GetSpan(cur);

            // 자기 블록이나 기호 전체를 감싼(바깥) 접힘 하나를 찾음. 펼칠 때마다 접기 정보가 바뀌므로 매번 새로 조회
            ICollapsed FindClosed()
            {
                foreach (var c in mgr.GetCollapsedRegions(new SnapshotSpan(from, to)))
                {
                    var ext = c.Extent.GetSpan(cur);
                    if ((targetExt.HasValue && ext == targetExt.Value) || (ext.Start <= start && ext.End >= end)) return c;
                }
                return null;
            }

            _suppressFollow = true;
            try
            {
                _view.Selection.Clear();
                var closed = FindClosed();
                if (closed != null)
                {
                    for (var i = 0; closed != null && i < 32; i++)
                    {
                        mgr.Expand(closed);
                        closed = FindClosed();
                    }
                }
                else if (target != null)
                {
                    mgr.TryCollapse(target);
                }
                _view.Caret.MoveTo(start);
                var line = _view.GetTextViewLineContainingBufferPosition(start);
                if (line == null || line.VisibilityState != VisibilityState.FullyVisible)
                    _view.ViewScroller.EnsureSpanVisible(new SnapshotSpan(start, 0), EnsureSpanVisibleOptions.AlwaysCenter);
            }
            finally { _suppressFollow = false; }
        }

        void Expander_Click(object sender, RoutedEventArgs e)
        {
            try { if ((sender as FrameworkElement)?.DataContext is OutlineRow row) Toggle(row, !row.IsExpanded); }
            catch { }
            e.Handled = true;
        }

        void Toggle(OutlineRow row, bool expand)
        {
            if (!row.HasChildren || Filter.Length > 0) return;
            if (expand) _collapsed.Remove(row.Node.Key); else _collapsed.Add(row.Node.Key);
            RebuildRows();
            var again = _rows.FirstOrDefault(r => r.Node == row.Node);
            if (again != null) List.SelectedItem = again;
        }

        #endregion

        #region 커서 따라가기

        void OnCaretMoved(object sender, CaretPositionChangedEventArgs e)
        {
            if (_follow && !_suppressFollow) SyncToCaret();
        }

        void SyncToCaret()
        {
            if (_view == null || _root == null || _parsedSnapshot == null) return;
            var pos = _view.Caret.Position.BufferPosition.TranslateTo(_parsedSnapshot, PointTrackingMode.Negative).Position;
            var node = OutlineBuilder.FindDeepest(_root, pos);
            if (node == null) return;
            if ((List.SelectedItem as OutlineRow)?.Node == node) return;

            var changed = false;
            for (var p = node.Parent; p != null; p = p.Parent)
                changed |= _collapsed.Remove(p.Key);
            if (changed) RebuildRows();

            var row = _rows.FirstOrDefault(r => r.Node == node);
            if (row == null) return;
            List.SelectedItem = row;
            List.ScrollIntoView(row);
        }

        #endregion

        #region 도구 모음 · 키보드

        void FilterBox_TextChanged(object sender, TextChangedEventArgs e) => RebuildRows();

        void FilterBox_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                FilterBox.Clear();
                FocusList();
                e.Handled = true;
            }
            else if (e.Key == Key.Down || e.Key == Key.Enter)
            {
                if (_rows.Count == 0) return;
                var row = (List.SelectedItem as OutlineRow) ?? _rows.FirstOrDefault(r => Filter.Length == 0 || Matches(r.Node, Filter)) ?? _rows[0];
                List.SelectedItem = row;
                if (e.Key == Key.Enter) Navigate(row.Node, focusEditor: true);
                else FocusList();
                e.Handled = true;
            }
        }

        void FocusList()
        {
            var row = List.SelectedItem ?? _rows.FirstOrDefault();
            if (row == null) { List.Focus(); return; }
            List.SelectedItem = row;
            List.ScrollIntoView(row);
            List.UpdateLayout();
            (List.ItemContainerGenerator.ContainerFromItem(row) as ListBoxItem)?.Focus();
        }

        void List_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            var row = List.SelectedItem as OutlineRow;
            switch (e.Key)
            {
                case Key.Enter:
                    if (row != null) Navigate(row.Node, focusEditor: true);
                    e.Handled = true;
                    break;
                case Key.Right:
                    if (row != null && row.HasChildren && !row.IsExpanded) { Toggle(row, true); FocusList(); }
                    e.Handled = true;
                    break;
                case Key.Left:
                    if (row != null && row.HasChildren && row.IsExpanded) { Toggle(row, false); FocusList(); }
                    else if (row?.Node.Parent != null)
                    {
                        var parent = _rows.FirstOrDefault(r => r.Node == row.Node.Parent);
                        if (parent != null) { List.SelectedItem = parent; FocusList(); }
                    }
                    e.Handled = true;
                    break;
                case Key.Escape:
                    if (FilterBox.Text.Length > 0) { FilterBox.Clear(); FocusList(); e.Handled = true; }
                    break;
            }
        }

        // 목록에서 글자를 치면 필터로 넘김 (VS Code의 Filter on Type)
        void List_PreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            if (string.IsNullOrEmpty(e.Text) || char.IsControl(e.Text[0])) return;
            FilterBox.Focus();
            FilterBox.Text += e.Text;
            FilterBox.CaretIndex = FilterBox.Text.Length;
            e.Handled = true;
        }

        void ExpandButton_Click(object sender, RoutedEventArgs e)
        {
            if (_root == null) return;
            _collapsed.Clear();
            RebuildRows();
        }

        void CollapseButton_Click(object sender, RoutedEventArgs e)
        {
            if (_root == null) return;
            _collapsed.Clear();
            AddAll(_root.Children);
            RebuildRows();

            void AddAll(List<OutlineNode> nodes)
            {
                foreach (var n in nodes)
                    if (n.Children.Count > 0) { _collapsed.Add(n.Key); AddAll(n.Children); }
            }
        }

        void FollowButton_Click(object sender, RoutedEventArgs e)
        {
            _follow = FollowButton.IsChecked == true;
            SaveSettings();
            if (_follow) SyncToCaret();
        }

        void SortButton_Click(object sender, RoutedEventArgs e)
        {
            SortPosition.IsChecked = _sort == SortMode.Position;
            SortName.IsChecked = _sort == SortMode.Name;
            SortKind.IsChecked = _sort == SortMode.Kind;
            SortMenu.PlacementTarget = SortButton;
            SortMenu.IsOpen = true;
        }

        void SortItem_Click(object sender, RoutedEventArgs e)
        {
            _sort = (SortMode)int.Parse((string)((MenuItem)sender).Tag);
            SaveSettings();
            RebuildRows();
        }

        #endregion

        #region 설정 저장

        void LoadSettings()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            try
            {
                _settings = new ShellSettingsManager(ServiceProvider.GlobalProvider).GetWritableSettingsStore(SettingsScope.UserSettings);
                if (_settings.CollectionExists(SettingsCollection))
                {
                    _follow = _settings.GetBoolean(SettingsCollection, "FollowCursor", true);
                    _sort = (SortMode)_settings.GetInt32(SettingsCollection, "Sort", 0);
                }
            }
            catch { _settings = null; }
            FollowButton.IsChecked = _follow;
        }

        void SaveSettings()
        {
            if (_settings == null) return;
            try
            {
                if (!_settings.CollectionExists(SettingsCollection)) _settings.CreateCollection(SettingsCollection);
                _settings.SetBoolean(SettingsCollection, "FollowCursor", _follow);
                _settings.SetInt32(SettingsCollection, "Sort", (int)_sort);
            }
            catch { }
        }

        #endregion
    }
}
