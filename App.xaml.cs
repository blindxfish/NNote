using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace NNote
{
    public partial class App : Application
    {
        private const double CascadeStep = 28;
        private const string QuitArgument = "--quit";

        private static NoteStore? _store;
        private readonly List<NoteWindow> _windows = new();
        private SingleInstance? _instance;

        public static new App Current => (App)Application.Current;
        public static NoteStore Store => _store ?? throw new InvalidOperationException("Store not initialised.");

        /// <summary>True while the app is exiting (quit, Windows shutdown/logoff). Windows then close without deleting notes.</summary>
        public static bool IsShuttingDown { get; private set; }

        public IReadOnlyList<NoteWindow> NoteWindows => _windows;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            var dataFolder = ParseDataFolder(e.Args) ?? NoteStore.DefaultFolder;
            bool launchedAtLogin = e.Args.Contains(StartupRegistration.StartupArgument, StringComparer.OrdinalIgnoreCase);

            if (e.Args.Contains(QuitArgument, StringComparer.OrdinalIgnoreCase))
            {
                // Used by the installer/uninstaller: the running copy saves and exits (closing its windows
                // normally would mean "delete this note").
                Environment.Exit(SingleInstance.RequestQuit(dataFolder, TimeSpan.FromSeconds(10)) ? 0 : 1);
                return;
            }

            if (e.Args.Contains(LegacyImporter.Argument, StringComparer.OrdinalIgnoreCase))
            {
                // Run by the installer before it replaces NNote 1.x; no UI, the result is the exit code.
                int? onlyPid = int.TryParse(ArgumentValue(e.Args, LegacyImporter.ProcessIdArgument), out var pid) ? pid : null;
                Environment.Exit(LegacyImporter.Run(dataFolder, onlyPid));
                return;
            }

            _instance = new SingleInstance(dataFolder);
            if (!_instance.IsFirstInstance)
            {
                _instance.SignalFirstInstance();
                IsShuttingDown = true;
                Shutdown();
                return;
            }

            _store = new NoteStore(dataFolder, () => _windows.Select(w => w.ToData()).ToList());
            DispatcherUnhandledException += OnDispatcherUnhandledException;

            var data = _store.Load();
            foreach (var layout in data.Windows)
                CreateWindow(layout.Notes, layout, activate: false);

            if (_windows.Count == 0)
                NewNoteWindow(null);
            else if (!launchedAtLogin)
                _windows[^1].Activate();

            _instance.ListenForSignals(
                onShow: () => Dispatcher.BeginInvoke(OnLaunchedAgain),
                onQuit: () => Dispatcher.BeginInvoke(Quit));
        }

        protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
        {
            IsShuttingDown = true;
            _store?.SaveAndSeal();
            base.OnSessionEnding(e);
        }

        protected override void OnExit(ExitEventArgs e)
        {
            // Covers the "last note deleted" exit; a no-op if Quit/session end already sealed the store.
            IsShuttingDown = true;
            _store?.SaveAndSeal();
            _instance?.Dispose();
            base.OnExit(e);
        }

        // ---------------------------------------------------------------- window management

        public NoteWindow CreateWindow(IEnumerable<Note> notes, WindowData layout, bool activate)
        {
            var window = new NoteWindow(notes, layout.ActiveIndex);
            window.ApplyLayout(layout);
            window.ShowActivated = activate;
            _windows.Add(window);
            window.Show();
            if (activate) window.Activate();
            Store.RequestSave();
            return window;
        }

        public void NewNoteWindow(NoteWindow? near)
        {
            var window = CreateWindow(new[] { new Note() }, PlaceNear(near), activate: true);
            window.FocusEditor();
        }

        public void ReopenDeletedNote(NoteWindow? near)
        {
            var note = Store.PopTrash();
            if (note == null) return;
            var window = CreateWindow(new[] { note }, PlaceNear(near), activate: true);
            window.FocusEditor();
        }

        /// <summary>Forget a window whose notes were deleted or merged elsewhere.</summary>
        public void RemoveWindow(NoteWindow window)
        {
            _windows.Remove(window);
            Store.RequestSave();
        }

        /// <summary>Close every window but keep all notes for next time.</summary>
        public void Quit()
        {
            IsShuttingDown = true;
            Store.SaveAndSeal();
            Shutdown();
        }

        /// <summary>Other note windows that a dragged window could be dropped onto, topmost first.</summary>
        public List<NoteWindow> GetDropCandidates(NoteWindow dragged)
        {
            var byHandle = new Dictionary<IntPtr, NoteWindow>();
            foreach (var w in _windows)
            {
                if (w == dragged || !w.IsVisible || w.WindowState == WindowState.Minimized) continue;
                var handle = new WindowInteropHelper(w).Handle;
                if (handle != IntPtr.Zero) byHandle[handle] = w;
            }

            var ordered = new List<NoteWindow>(byHandle.Count);
            NativeMethods.EnumWindows((hWnd, _) =>
            {
                if (byHandle.TryGetValue(hWnd, out var w)) ordered.Add(w);
                return true;
            }, IntPtr.Zero);
            ordered.AddRange(byHandle.Values.Where(w => !ordered.Contains(w)));
            return ordered;
        }

        private WindowData PlaceNear(NoteWindow? near)
        {
            var layout = new WindowData();
            if (near != null)
            {
                var bounds = near.ToData();
                layout.Left = bounds.Left + CascadeStep;
                layout.Top = bounds.Top + CascadeStep;
                layout.Width = bounds.Width;
                layout.Height = bounds.Height;
            }
            else
            {
                var area = SystemParameters.WorkArea;
                layout.Left = area.Right - layout.Width - 48;
                layout.Top = area.Top + 48;
            }

            // Don't stack a new note exactly on top of an existing one.
            for (int i = 0; i < 12 && _windows.Any(w => Math.Abs(w.Left - layout.Left) < 8 && Math.Abs(w.Top - layout.Top) < 8); i++)
            {
                layout.Left += CascadeStep;
                layout.Top += CascadeStep;
            }
            return layout;
        }

        private void OnLaunchedAgain()
        {
            if (IsShuttingDown) return;

            foreach (var w in _windows.ToList())
            {
                if (w.WindowState == WindowState.Minimized) w.WindowState = WindowState.Normal;
                w.Activate();
            }

            // Launching NNote again opens a fresh note, but reuse an empty one instead of piling them up.
            var blank = _windows.FirstOrDefault(w => w.Notes.Count == 1 && w.Notes[0].IsBlank);
            if (blank != null)
            {
                blank.Activate();
                blank.FocusEditor();
            }
            else
            {
                NewNoteWindow(_windows.LastOrDefault());
            }
        }

        private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            _store?.Log($"Unhandled exception: {e.Exception}");
            try { _store?.SaveNow(); } catch { /* already logged by the store */ }
            e.Handled = true;
        }

        private static string? ParseDataFolder(string[] args) =>
            ArgumentValue(args, "--data") is { } folder ? Path.GetFullPath(folder) : null;

        private static string? ArgumentValue(string[] args, string name)
        {
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
                    return args[i + 1];
            }
            return null;
        }
    }
}
