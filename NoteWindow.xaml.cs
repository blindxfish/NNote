using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace NNote
{
    /// <summary>
    /// A note window. It holds one or more notes shown as tabs:
    /// drag a window's header onto another note's header to merge them into tabs,
    /// drag a tab out of the strip to give it its own window again.
    /// </summary>
    public partial class NoteWindow : Window, INotifyPropertyChanged
    {
        public const double DefaultWidth = 320;
        public const double DefaultHeight = 320;
        private const double HeaderHeight = 38;
        private const double ExpandedMinHeight = 120;
        private const double TearOffDistance = 24;

        private static class Glyphs
        {
            public const string Add = "";
            public const string Page = "";
            public const string Undo = "";
            public const string Rename = "";
            public const string Color = "";
            public const string ChevronUp = "";
            public const string ChevronDown = "";
            public const string NewWindow = "";
            public const string Delete = "";
            public const string Folder = "";
            public const string Power = "";
        }

        private enum DragMode { None, Window, TabPending, TabReorder }

        private Note? _activeNote;
        private bool _isPinned;
        private bool _isCollapsed;
        private double _expandedHeight = DefaultHeight;
        private bool _allowClose;
        private Action? _confirmAction;
        private string _titleBeforeRename = "";
        private bool _tabLayoutPending;
        private readonly Dictionary<Note, int> _caretByNote = new();

        private DragMode _drag;
        private NativeMethods.POINT _dragStartCursor;
        private Point _dragStartWindowPos;
        private Point _tabPressPoint;
        private Note? _dragNote;
        private List<NoteWindow> _dropCandidates = new();
        private NoteWindow? _dropTarget;

        public NoteWindow(IEnumerable<Note> notes, int activeIndex = 0)
        {
            InitializeComponent();
            DataContext = this;

            foreach (var note in notes) AttachNote(note, Notes.Count);
            Notes.CollectionChanged += (_, _) =>
            {
                OnPropertyChanged(nameof(HasMultipleNotes));
                UpdateCloseTooltip();
                InvalidateTabLayout();
                App.Store.RequestSave();
            };
            ActiveNote = activeIndex >= 0 && activeIndex < Notes.Count ? Notes[activeIndex] : Notes.FirstOrDefault();
            UpdateCloseTooltip();

            SourceInitialized += OnSourceInitialized;
            LocationChanged += (_, _) => App.Store.RequestSave();
            SizeChanged += (_, _) => App.Store.RequestSave();
            StateChanged += (_, _) =>
            {
                if (WindowState == WindowState.Maximized) WindowState = WindowState.Normal;
            };
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public ObservableCollection<Note> Notes { get; } = new();

        public bool HasMultipleNotes => Notes.Count > 1;

        public Note? ActiveNote
        {
            get => _activeNote;
            set
            {
                if (_activeNote == value) return;
                if (_activeNote != null)
                {
                    _caretByNote[_activeNote] = Editor.CaretIndex;
                    _activeNote.IsActive = false;
                }
                _activeNote = value;
                if (value != null) value.IsActive = true;
                OnPropertyChanged();

                // All tabs share one editor: give each note its own undo history and caret position.
                Editor.IsUndoEnabled = false;
                Editor.IsUndoEnabled = true;
                Editor.CaretIndex = value != null && _caretByNote.TryGetValue(value, out var caret)
                    ? Math.Min(caret, Editor.Text.Length)
                    : Editor.Text.Length;

                App.Store.RequestSave();
            }
        }

        public bool IsPinned
        {
            get => _isPinned;
            set
            {
                if (_isPinned == value) return;
                _isPinned = value;
                Topmost = value;
                OnPropertyChanged();
                App.Store.RequestSave();
            }
        }

        /// <summary>Rolled up to just the header.</summary>
        public bool IsCollapsed
        {
            get => _isCollapsed;
            set
            {
                if (_isCollapsed == value) return;
                if (value && IsLoaded) _expandedHeight = ActualHeight;
                _isCollapsed = value;
                ApplyCollapsedSize();
                OnPropertyChanged();
                App.Store.RequestSave();
            }
        }

        // ================================================================ layout & persistence

        public void ApplyLayout(WindowData layout)
        {
            Width = Sane(layout.Width, DefaultWidth, MinWidth);
            Height = _expandedHeight = Sane(layout.Height, DefaultHeight, ExpandedMinHeight);
            Left = double.IsFinite(layout.Left) ? layout.Left : 0;
            Top = double.IsFinite(layout.Top) ? layout.Top : 0;
            EnsureOnScreen();
            IsPinned = layout.Pinned;
            IsCollapsed = layout.Collapsed;
        }

        public WindowData ToData() => new()
        {
            Left = double.IsFinite(Left) ? Left : 0,
            Top = double.IsFinite(Top) ? Top : 0,
            Width = Sane(ActualWidth > 0 ? ActualWidth : Width, DefaultWidth, 0),
            Height = IsCollapsed ? _expandedHeight : Sane(ActualHeight > 0 ? ActualHeight : Height, DefaultHeight, 0),
            Pinned = IsPinned,
            Collapsed = IsCollapsed,
            ActiveIndex = ActiveNote == null ? 0 : Math.Max(0, Notes.IndexOf(ActiveNote)),
            Notes = Notes.ToList(),
        };

        private static double Sane(double value, double fallback, double min) =>
            double.IsFinite(value) && value > 0 ? Math.Max(value, min) : fallback;

        /// <summary>If a monitor was unplugged, pull the note back to where its header can be grabbed.</summary>
        private void EnsureOnScreen()
        {
            var screen = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
                                  SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
            var header = new Rect(Left, Top, Width, HeaderHeight);
            var visible = Rect.Intersect(screen, header);
            if (!visible.IsEmpty && visible.Width >= 60 && visible.Height >= HeaderHeight / 2) return;

            var area = SystemParameters.WorkArea;
            Left = Math.Max(area.Left, area.Right - Width - 48);
            Top = area.Top + 48;
        }

        private void ApplyCollapsedSize()
        {
            if (_isCollapsed)
            {
                HideConfirm();
                ContentArea.Visibility = Visibility.Collapsed;
                double height = HeaderHeight + RootBorder.BorderThickness.Top + RootBorder.BorderThickness.Bottom;
                MinHeight = height;
                MaxHeight = height;
                Height = height;
            }
            else
            {
                ContentArea.Visibility = Visibility.Visible;
                MaxHeight = double.PositiveInfinity;
                MinHeight = ExpandedMinHeight;
                Height = Math.Max(_expandedHeight, ExpandedMinHeight);
            }
        }

        private void OnSourceInitialized(object? sender, EventArgs e)
        {
            var hwnd = new WindowInteropHelper(this).Handle;

            // A sticky note should never be maximized by Aero Snap or Win+Up.
            int style = NativeMethods.GetWindowLong(hwnd, NativeMethods.GWL_STYLE);
            NativeMethods.SetWindowLong(hwnd, NativeMethods.GWL_STYLE, style & ~NativeMethods.WS_MAXIMIZEBOX);

            // Windows 11: native rounded corners and border. On Windows 10 this fails and the WPF border stays.
            int corner = NativeMethods.DWMWCP_ROUND;
            if (NativeMethods.DwmSetWindowAttribute(hwnd, NativeMethods.DWMWA_WINDOW_CORNER_PREFERENCE, ref corner, sizeof(int)) == 0)
            {
                int dark = 1;
                NativeMethods.DwmSetWindowAttribute(hwnd, NativeMethods.DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
                int border = 0x00403A3A; // COLORREF 0x00BBGGRR for #3A3A40
                NativeMethods.DwmSetWindowAttribute(hwnd, NativeMethods.DWMWA_BORDER_COLOR, ref border, sizeof(int));
                RootBorder.BorderThickness = new Thickness(0);
                if (_isCollapsed) ApplyCollapsedSize();
            }
        }

        // ================================================================ notes in this window

        internal void AttachNote(Note note, int index)
        {
            note.PropertyChanged += OnNotePropertyChanged;
            Notes.Insert(Math.Clamp(index, 0, Notes.Count), note);
        }

        private void DetachNote(Note note)
        {
            note.PropertyChanged -= OnNotePropertyChanged;
            note.IsEditingTitle = false;
            _caretByNote.Remove(note);
            Notes.Remove(note);
        }

        /// <summary>Remove a note from this window, selecting its neighbour if it was the active one.</summary>
        private void RemoveNoteAndReselect(Note note)
        {
            int index = Notes.IndexOf(note);
            if (index < 0) return;
            bool wasActive = note == ActiveNote;
            if (wasActive) ActiveNote = null;
            DetachNote(note);
            if (wasActive && Notes.Count > 0)
                ActiveNote = Notes[Math.Min(index, Notes.Count - 1)];
        }

        private void OnNotePropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (sender is not Note note) return;
            if (e.PropertyName is nameof(Note.Title) or nameof(Note.Content) or nameof(Note.Color))
            {
                note.Modified = DateTime.Now;
                App.Store.RequestSave();
            }
            if (e.PropertyName is nameof(Note.DisplayTitle) or nameof(Note.IsActive) or nameof(Note.IsEditingTitle))
                InvalidateTabLayout();
        }

        /// <summary>
        /// The tab strip measures each tab twice (natural, then squeezed), so a tab whose content grows later
        /// can't tell the strip on its own. Re-measure after bindings and triggers have settled.
        /// </summary>
        private void InvalidateTabLayout()
        {
            if (_tabLayoutPending) return;
            _tabLayoutPending = true;
            Dispatcher.InvokeAsync(() =>
            {
                _tabLayoutPending = false;
                FindPanel(TabsHost)?.InvalidateMeasure();
            }, DispatcherPriority.Loaded);
        }

        public void NewTab()
        {
            var note = new Note();
            AttachNote(note, Notes.Count);
            ActiveNote = note;
            IsCollapsed = false;
            FocusEditor();
        }

        private void CycleTab(int direction)
        {
            if (Notes.Count < 2 || ActiveNote == null) return;
            int index = Notes.IndexOf(ActiveNote);
            ActiveNote = Notes[(index + direction + Notes.Count) % Notes.Count];
            FocusEditor();
        }

        private void MoveToNewWindow(Note note)
        {
            if (Notes.Count < 2 || !Notes.Contains(note)) return;
            var layout = new WindowData
            {
                Left = Left + 28,
                Top = Top + 28,
                Width = ActualWidth,
                Height = IsCollapsed ? _expandedHeight : ActualHeight,
                Pinned = IsPinned,
            };
            RemoveNoteAndReselect(note);
            App.Current.CreateWindow(new[] { note }, layout, activate: true).FocusEditor();
        }

        /// <summary>Move every note into <paramref name="target"/> as tabs and close this window.</summary>
        private void MergeInto(NoteWindow target)
        {
            var moving = Notes.ToList();
            var active = ActiveNote;
            ActiveNote = null;
            foreach (var note in moving) DetachNote(note);
            foreach (var note in moving) target.AttachNote(note, target.Notes.Count);
            target.ActiveNote = active ?? moving.FirstOrDefault();

            CloseAndForget();
            target.Activate();
            target.FocusEditor();
        }

        /// <summary>Close a window whose notes have already been deleted or moved elsewhere.</summary>
        private void CloseAndForget()
        {
            App.Current.RemoveWindow(this);
            _allowClose = true;
            Close();
        }

        public void FocusEditor()
        {
            Dispatcher.InvokeAsync(() =>
            {
                if (IsCollapsed || !IsVisible) return;
                Editor.Focus();
                Keyboard.Focus(Editor);
            }, DispatcherPriority.Input);
        }

        // ================================================================ deleting

        public void RequestDeleteNote(Note? note)
        {
            if (note == null || !Notes.Contains(note)) return;
            if (note.IsBlank)
            {
                DeleteNote(note);
                return;
            }
            ShowConfirm($"Delete “{Shorten(note.DisplayTitle)}”?", () => DeleteNote(note));
        }

        private void RequestDeleteWindow()
        {
            if (Notes.Count == 1)
            {
                RequestDeleteNote(Notes[0]);
                return;
            }
            if (Notes.All(n => n.IsBlank))
            {
                DeleteAllNotes();
                return;
            }
            ShowConfirm($"Delete all {Notes.Count} notes in this window?", DeleteAllNotes);
        }

        private void DeleteNote(Note note)
        {
            if (!Notes.Contains(note)) return;
            App.Store.AddToTrash(note);
            RemoveNoteAndReselect(note);
            if (Notes.Count == 0)
                CloseAndForget();
            else
                FocusEditor();
        }

        private void DeleteAllNotes()
        {
            ActiveNote = null;
            foreach (var note in Notes.ToList())
            {
                App.Store.AddToTrash(note);
                DetachNote(note);
            }
            CloseAndForget();
        }

        private void ShowConfirm(string message, Action onConfirm)
        {
            IsCollapsed = false;
            _confirmAction = onConfirm;
            ConfirmText.Text = message;
            ConfirmBar.Visibility = Visibility.Visible;
        }

        private void HideConfirm()
        {
            _confirmAction = null;
            ConfirmBar.Visibility = Visibility.Collapsed;
        }

        private void ConfirmOk_Click(object sender, RoutedEventArgs e)
        {
            var action = _confirmAction;
            HideConfirm();
            action?.Invoke();
        }

        private void ConfirmCancel_Click(object sender, RoutedEventArgs e)
        {
            HideConfirm();
            FocusEditor();
        }

        private static string Shorten(string text) => text.Length <= 28 ? text : text[..27].TrimEnd() + "…";

        private void UpdateCloseTooltip() =>
            CloseButton.ToolTip = HasMultipleNotes ? "Delete all notes in this window" : "Delete note";

        protected override void OnClosing(CancelEventArgs e)
        {
            // Alt+F4 / taskbar "Close window" behave like the ✕ button. App exit and Windows shutdown keep the notes.
            if (!_allowClose && !App.IsShuttingDown)
            {
                e.Cancel = true;
                // Deferred: deleting may close this window, which WPF forbids while it is still in Closing.
                Dispatcher.InvokeAsync(RequestDeleteWindow);
                return;
            }
            base.OnClosing(e);
        }

        // ================================================================ header & buttons

        private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            if (e.ClickCount == 2)
            {
                IsCollapsed = !IsCollapsed;
                return;
            }
            BeginWindowDrag();
        }

        private void Header_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            OpenMenu(BuildMainMenu(), anchor: null);
        }

        private void NewButton_Click(object sender, RoutedEventArgs e) => App.Current.NewNoteWindow(this);

        private void MenuButton_Click(object sender, RoutedEventArgs e) => OpenMenu(BuildMainMenu(), MenuButton);

        private void CloseButton_Click(object sender, RoutedEventArgs e) => RequestDeleteWindow();

        // ================================================================ tabs

        private void Tab_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (sender is not FrameworkElement tab || tab.DataContext is not Note note) return;
            if (IsWithin<ButtonBase>(e.OriginalSource, tab) || IsWithin<TextBox>(e.OriginalSource, tab)) return;

            e.Handled = true;
            ActiveNote = note;
            if (e.ClickCount == 2)
            {
                BeginRename(note);
                return;
            }
            FocusEditor();

            if (Notes.Count == 1)
            {
                // The only tab is the window's handle, like the empty part of the header.
                BeginWindowDrag();
                return;
            }

            _dragNote = note;
            _tabPressPoint = e.GetPosition(TabsHost);
            _drag = DragMode.TabPending;
            if (!CaptureMouse()) ResetDragState();
        }

        private void Tab_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (sender is not FrameworkElement tab || tab.DataContext is not Note note) return;
            e.Handled = true;
            ActiveNote = note;
            OpenMenu(BuildNoteMenu(note), anchor: null);
        }

        private void TabClose_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is Note note) RequestDeleteNote(note);
        }

        public void BeginRename(Note? note)
        {
            if (note == null || note.IsEditingTitle || !Notes.Contains(note)) return;
            ActiveNote = note;
            _titleBeforeRename = note.Title;
            note.IsEditingTitle = true;
        }

        private void EndRename(Note note, bool keep)
        {
            if (!note.IsEditingTitle) return;
            note.Title = keep ? note.Title.Trim() : _titleBeforeRename;
            note.IsEditingTitle = false;
        }

        private void TitleEdit_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (sender is TextBox box && (bool)e.NewValue)
            {
                Dispatcher.InvokeAsync(() =>
                {
                    box.Focus();
                    box.SelectAll();
                }, DispatcherPriority.Input);
            }
        }

        private void TitleEdit_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is not Note note) return;
            if (e.Key is Key.Enter or Key.Escape)
            {
                e.Handled = true;
                EndRename(note, keep: e.Key == Key.Enter);
                FocusEditor();
            }
        }

        private void TitleEdit_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is Note note) EndRename(note, keep: true);
        }

        // ================================================================ dragging, merging, tearing off

        private void BeginWindowDrag()
        {
            if (Mouse.LeftButton != MouseButtonState.Pressed || !NativeMethods.GetCursorPos(out _dragStartCursor)) return;
            _dragStartWindowPos = new Point(Left, Top);
            _dropCandidates = App.Current.GetDropCandidates(this);
            _drag = DragMode.Window;
            if (!CaptureMouse()) ResetDragState();
        }

        /// <summary>Called on a freshly torn-off window so the drag carries on seamlessly.</summary>
        internal void ContinueDragFromTearOff()
        {
            BeginWindowDrag();
            if (_drag == DragMode.None)
                Dispatcher.InvokeAsync(BeginWindowDrag, DispatcherPriority.Input);
        }

        protected override void OnPreviewMouseMove(MouseEventArgs e)
        {
            base.OnPreviewMouseMove(e);
            if (_drag == DragMode.None) return;
            if (e.LeftButton != MouseButtonState.Pressed)
            {
                EndDrag();
                return;
            }
            e.Handled = true;
            if (_drag == DragMode.Window)
                DragWindowStep();
            else
                DragTabStep();
        }

        protected override void OnPreviewMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnPreviewMouseLeftButtonUp(e);
            if (_drag == DragMode.None) return;
            e.Handled = true;
            EndDrag();
        }

        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            base.OnLostMouseCapture(e);
            // Capture taken away mid-drag (e.g. Alt+Tab): cancel, never merge by accident.
            if (_drag != DragMode.None) ResetDragState();
        }

        private void DragWindowStep()
        {
            if (!NativeMethods.GetCursorPos(out var cursor)) return;
            var toDip = PresentationSource.FromVisual(this)?.CompositionTarget?.TransformFromDevice ?? Matrix.Identity;
            var delta = toDip.Transform(new Vector(cursor.X - _dragStartCursor.X, cursor.Y - _dragStartCursor.Y));
            Left = _dragStartWindowPos.X + delta.X;
            Top = _dragStartWindowPos.Y + delta.Y;
            UpdateDropTarget(cursor);
        }

        private void DragTabStep()
        {
            var note = _dragNote;
            if (note == null || !Notes.Contains(note))
            {
                EndDrag();
                return;
            }

            var pos = Mouse.GetPosition(TabsHost);
            if (_drag == DragMode.TabPending)
            {
                if (Math.Abs(pos.X - _tabPressPoint.X) < SystemParameters.MinimumHorizontalDragDistance &&
                    Math.Abs(pos.Y - _tabPressPoint.Y) < SystemParameters.MinimumVerticalDragDistance)
                    return;
                _drag = DragMode.TabReorder;
            }

            var inWindow = Mouse.GetPosition(this);
            bool pulledOut = pos.Y < -TearOffDistance || pos.Y > TabsHost.ActualHeight + TearOffDistance ||
                             inWindow.X < -TearOffDistance || inWindow.X > ActualWidth + TearOffDistance;
            if (pulledOut)
                TearOff(note);
            else
                ReorderDraggedTab(note, pos.X);
        }

        private void ReorderDraggedTab(Note note, double x)
        {
            int index = Notes.IndexOf(note);
            if (index > 0 && x < TabCenter(index - 1))
                Notes.Move(index, index - 1);
            else if (index >= 0 && index < Notes.Count - 1 && x > TabCenter(index + 1))
                Notes.Move(index, index + 1);
            else
                return;
            TabsHost.UpdateLayout();
        }

        private double TabCenter(int index) =>
            TabsHost.ItemContainerGenerator.ContainerFromIndex(index) is FrameworkElement tab
                ? tab.TranslatePoint(new Point(tab.ActualWidth / 2, 0), TabsHost).X
                : double.NaN;

        /// <summary>Pull a tab out into its own window, which keeps following the mouse.</summary>
        private void TearOff(Note note)
        {
            ResetDragState();
            if (Notes.Count < 2 || !NativeMethods.GetCursorPos(out var cursor)) return;

            var inWindow = PointFromScreen(new Point(cursor.X, cursor.Y));
            var layout = new WindowData
            {
                // Put the new window's tab under the cursor.
                Left = Left + inWindow.X - 50,
                Top = Top + inWindow.Y - 22,
                Width = ActualWidth,
                Height = IsCollapsed ? _expandedHeight : ActualHeight,
                Pinned = IsPinned,
            };
            RemoveNoteAndReselect(note);
            var window = App.Current.CreateWindow(new[] { note }, layout, activate: true);
            window.ContinueDragFromTearOff();
        }

        private void UpdateDropTarget(NativeMethods.POINT cursor)
        {
            var target = _dropCandidates.FirstOrDefault(w => w.IsScreenPointOverHeader(cursor));
            if (target == _dropTarget) return;
            _dropTarget?.SetHint(null);
            _dropTarget = target;
            if (target == null)
            {
                SetHint(null);
                return;
            }
            // Hint on both: the target may be hidden underneath the window being dragged.
            target.SetHint(Notes.Count == 1 ? "Drop to add as a tab" : $"Drop to add {Notes.Count} tabs");
            SetHint($"Release to join “{Shorten(target.ActiveNote?.DisplayTitle ?? "note")}”");
        }

        private void EndDrag()
        {
            var mode = _drag;
            var target = _dropTarget;
            ResetDragState();
            if (mode == DragMode.Window && target != null && target.IsVisible && Notes.Count > 0)
                MergeInto(target);
        }

        private void ResetDragState()
        {
            _drag = DragMode.None;
            _dragNote = null;
            if (IsMouseCaptured) ReleaseMouseCapture();
            _dropTarget?.SetHint(null);
            _dropTarget = null;
            _dropCandidates = new();
            SetHint(null);
        }

        internal bool IsScreenPointOverHeader(NativeMethods.POINT cursor)
        {
            if (!IsVisible || PresentationSource.FromVisual(HeaderBar) == null) return false;
            var p = HeaderBar.PointFromScreen(new Point(cursor.X, cursor.Y));
            return p.X >= 0 && p.Y >= 0 && p.X <= HeaderBar.ActualWidth && p.Y <= HeaderBar.ActualHeight;
        }

        /// <summary>Show (or hide, with null) the merge hint over this window's header.</summary>
        internal void SetHint(string? text)
        {
            DropHintText.Text = text ?? "";
            DropHint.Visibility = text == null ? Visibility.Collapsed : Visibility.Visible;
        }

        private static TabStripPanel? FindPanel(DependencyObject root)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                var child = VisualTreeHelper.GetChild(root, i);
                if (child is TabStripPanel panel) return panel;
                if (FindPanel(child) is { } found) return found;
            }
            return null;
        }

        private static bool IsWithin<T>(object? source, DependencyObject stopAt) where T : DependencyObject
        {
            var current = source as DependencyObject;
            while (current != null && current != stopAt)
            {
                if (current is T) return true;
                current = current is Visual or System.Windows.Media.Media3D.Visual3D
                    ? VisualTreeHelper.GetParent(current)
                    : LogicalTreeHelper.GetParent(current);
            }
            return false;
        }

        // ================================================================ keyboard

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            base.OnPreviewKeyDown(e);
            if (e.Handled) return;

            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            var mods = Keyboard.Modifiers;
            bool ctrl = mods == ModifierKeys.Control;
            bool ctrlShift = mods == (ModifierKeys.Control | ModifierKeys.Shift);

            switch (key)
            {
                case Key.Escape when ConfirmBar.IsVisible:
                    HideConfirm();
                    FocusEditor();
                    break;
                case Key.N when ctrl:
                    App.Current.NewNoteWindow(this);
                    break;
                case Key.T when ctrl:
                    NewTab();
                    break;
                case Key.T when ctrlShift:
                    App.Current.ReopenDeletedNote(this);
                    break;
                case Key.W when ctrl:
                    RequestDeleteNote(ActiveNote);
                    break;
                case Key.F2 when mods == ModifierKeys.None:
                    BeginRename(ActiveNote);
                    break;
                case Key.Tab when ctrl:
                case Key.PageDown when ctrl:
                    CycleTab(+1);
                    break;
                case Key.Tab when ctrlShift:
                case Key.PageUp when ctrl:
                    CycleTab(-1);
                    break;
                default:
                    return;
            }
            e.Handled = true;
        }

        // ================================================================ menus

        private void OpenMenu(ContextMenu menu, UIElement? anchor)
        {
            menu.PlacementTarget = anchor ?? this;
            menu.Placement = anchor != null ? PlacementMode.Bottom : PlacementMode.MousePoint;
            menu.IsOpen = true;
        }

        private ContextMenu BuildMainMenu()
        {
            var menu = new ContextMenu();
            menu.Items.Add(MenuEntry("New note", "Ctrl+N", Glyphs.Add, () => App.Current.NewNoteWindow(this)));
            menu.Items.Add(MenuEntry("New tab", "Ctrl+T", Glyphs.Page, NewTab));
            var reopen = MenuEntry("Reopen deleted note", "Ctrl+Shift+T", Glyphs.Undo, () => App.Current.ReopenDeletedNote(this));
            reopen.IsEnabled = App.Store.HasTrash;
            menu.Items.Add(reopen);
            menu.Items.Add(new Separator());

            var note = ActiveNote;
            if (note != null)
            {
                menu.Items.Add(MenuEntry("Rename", "F2", Glyphs.Rename, () => BeginRename(note)));
                menu.Items.Add(ColorMenu(note));
            }
            menu.Items.Add(MenuEntry(IsCollapsed ? "Expand" : "Collapse", "Dbl-click bar",
                IsCollapsed ? Glyphs.ChevronDown : Glyphs.ChevronUp, () => IsCollapsed = !IsCollapsed));
            menu.Items.Add(new Separator());

            bool startsWithWindows = StartupRegistration.IsEnabled;
            var startup = MenuEntry("Start with Windows", null, null, () => StartupRegistration.SetEnabled(!startsWithWindows));
            startup.IsChecked = startsWithWindows;
            menu.Items.Add(startup);
            menu.Items.Add(MenuEntry("Open notes folder", null, Glyphs.Folder, OpenNotesFolder));
            menu.Items.Add(new Separator());
            var quit = MenuEntry("Quit NNote", null, Glyphs.Power, () => App.Current.Quit());
            quit.ToolTip = "Close all notes. They reopen next time you start NNote.";
            menu.Items.Add(quit);
            return menu;
        }

        private ContextMenu BuildNoteMenu(Note note)
        {
            var menu = new ContextMenu();
            menu.Items.Add(MenuEntry("Rename", "F2", Glyphs.Rename, () => BeginRename(note)));
            menu.Items.Add(ColorMenu(note));
            if (Notes.Count > 1)
                menu.Items.Add(MenuEntry("Move to new window", null, Glyphs.NewWindow, () => MoveToNewWindow(note)));
            menu.Items.Add(new Separator());
            menu.Items.Add(MenuEntry("Delete note", "Ctrl+W", Glyphs.Delete, () => RequestDeleteNote(note)));
            return menu;
        }

        private static MenuItem ColorMenu(Note note)
        {
            var parent = MenuEntry("Color", null, Glyphs.Color, null);
            foreach (var (name, hex) in NoteColors.All)
            {
                var item = MenuEntry(name, null, null, () => note.Color = hex);
                bool selected = note.Color == hex;
                item.Icon = new Ellipse
                {
                    Width = 12,
                    Height = 12,
                    Fill = ColorToBrushConverter.Brush(hex),
                    Stroke = selected ? Brushes.White : null,
                    StrokeThickness = selected ? 2 : 0,
                };
                parent.Items.Add(item);
            }
            return parent;
        }

        private static MenuItem MenuEntry(string header, string? gesture, string? glyph, Action? onClick)
        {
            var item = new MenuItem { Header = header, InputGestureText = gesture ?? "" };
            if (glyph != null)
            {
                item.Icon = new TextBlock
                {
                    Text = glyph,
                    FontFamily = (FontFamily)Application.Current.Resources["IconFont"],
                    FontSize = 13,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                };
            }
            if (onClick != null) item.Click += (_, _) => onClick();
            return item;
        }

        private static void OpenNotesFolder()
        {
            try
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{App.Store.Folder}\"") { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                App.Store.Log($"Could not open notes folder: {ex.Message}");
            }
        }

        private void OnPropertyChanged([CallerMemberName] string? name = null) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
