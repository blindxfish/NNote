using System.Diagnostics;
using System.Text;
using System.Windows;
using System.Windows.Automation;

namespace NNote
{
    /// <summary>
    /// NNote 1.x kept notes only in memory, so closing it loses them. Before the installer replaces 1.x it runs
    /// "NNote.exe --import-legacy": this reads the text, position, size and pin state of every open 1.x note
    /// through UI Automation, adds them to the notes file, and only then closes the 1.x process.
    /// If anything can't be read, nothing is closed.
    /// </summary>
    internal static class LegacyImporter
    {
        public const string Argument = "--import-legacy";
        public const string ProcessIdArgument = "--legacy-pid";

        // Exit codes read by the installer.
        public const int NothingRunning = 0;
        public const int Failed = 1;
        public const int NewVersionRunning = 2;
        public const int ImportedBase = 100; // 100 + number of notes imported

        private const string LegacyWindowTitle = "NNote";
        private static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(20);

        private sealed record LegacyNote(string Text, bool Pinned, Rect? Bounds);

        public static int Run(string dataFolder, int? onlyProcessId)
        {
            var processes = FindLegacyProcesses(onlyProcessId);
            if (processes.Count == 0) return NothingRunning;

            var windows = new List<WindowData>();
            var store = new NoteStore(dataFolder, () => windows);
            if (SingleInstance.IsRunning(dataFolder))
            {
                // NNote 2 would overwrite the file with its own state when the installer closes it.
                store.Log("NNote 1.x import skipped: NNote 2 is running on the same notes file.");
                return NewVersionRunning;
            }

            // UI Automation calls go into the old process; a hung 1.x window must not hang setup.
            List<LegacyNote>? notes = null;
            Exception? error = null;
            var reader = new Thread(() =>
            {
                try { notes = ReadNotes(processes); }
                catch (Exception ex) { error = ex; }
            })
            { IsBackground = true, Name = "NNote 1.x reader" };
            reader.SetApartmentState(ApartmentState.MTA);
            reader.Start();
            if (!reader.Join(ReadTimeout) || notes == null)
            {
                store.Log($"NNote 1.x import failed: {error?.ToString() ?? "timed out reading its windows"}");
                return Failed;
            }

            windows.AddRange(store.Load().Windows);
            var imported = notes.Where(n => !string.IsNullOrWhiteSpace(n.Text)).ToList();
            for (int i = 0; i < imported.Count; i++)
                windows.Add(ToWindow(imported[i], i));

            // The open 1.x windows are the only copy of these notes: close them only once they're on disk.
            if (imported.Count > 0 && !store.SaveNow())
                return Failed;

            foreach (var process in processes)
            {
                try
                {
                    process.Kill();
                    process.WaitForExit(5000);
                }
                catch (Exception ex)
                {
                    store.Log($"Could not close NNote 1.x (pid {process.Id}): {ex.Message}");
                }
            }
            store.Log($"Imported {imported.Count} note(s) from NNote 1.x.");
            return ImportedBase + imported.Count;
        }

        private static List<Process> FindLegacyProcesses(int? onlyProcessId)
        {
            var legacy = new List<Process>();
            int self = Environment.ProcessId;
            int session = Process.GetCurrentProcess().SessionId;
            foreach (var process in Process.GetProcessesByName("NNote"))
            {
                bool keep = false;
                try
                {
                    var path = process.MainModule?.FileName;
                    keep = process.Id != self
                           && process.SessionId == session
                           && (onlyProcessId == null || process.Id == onlyProcessId)
                           && path != null
                           && FileVersionInfo.GetVersionInfo(path).FileMajorPart == 1;
                }
                catch (Exception)
                {
                    // Not inspectable (another user, exiting, ...): not ours to touch.
                }
                if (keep) legacy.Add(process);
                else process.Dispose();
            }
            return legacy;
        }

        private static List<LegacyNote> ReadNotes(List<Process> processes)
        {
            var notes = new List<LegacyNote>();
            foreach (var process in processes)
            {
                foreach (var hwnd in NoteWindowsOf(process.Id))
                    notes.Add(ReadWindow(hwnd));
            }
            return notes;
        }

        private static List<IntPtr> NoteWindowsOf(int processId)
        {
            var found = new List<IntPtr>();
            NativeMethods.EnumWindows((hWnd, _) =>
            {
                NativeMethods.GetWindowThreadProcessId(hWnd, out uint owner);
                if (owner == (uint)processId && NativeMethods.IsWindowVisible(hWnd) && TitleOf(hWnd) == LegacyWindowTitle)
                    found.Add(hWnd);
                return true;
            }, IntPtr.Zero);
            return found;
        }

        private static LegacyNote ReadWindow(IntPtr hWnd)
        {
            var root = AutomationElement.FromHandle(hWnd);
            var editor = root.FindFirst(TreeScope.Descendants,
                             new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit))
                         ?? throw new InvalidOperationException("An NNote 1.x window has no text box.");
            var text = ((ValuePattern)editor.GetCurrentPattern(ValuePattern.Pattern)).Current.Value ?? "";

            bool pinned = (NativeMethods.GetWindowLong(hWnd, NativeMethods.GWL_EXSTYLE) & NativeMethods.WS_EX_TOPMOST) != 0;

            Rect? bounds = null;
            if (!NativeMethods.IsIconic(hWnd) && NativeMethods.GetWindowRect(hWnd, out var r))
            {
                double scale = 96.0 / WindowDpi(hWnd);
                bounds = new Rect(r.Left * scale, r.Top * scale, (r.Right - r.Left) * scale, (r.Bottom - r.Top) * scale);
            }
            return new LegacyNote(text, pinned, bounds);
        }

        private static WindowData ToWindow(LegacyNote note, int index)
        {
            var window = new WindowData { Pinned = note.Pinned };
            window.Notes.Add(new Note { Content = note.Text });
            if (note.Bounds is { } b)
            {
                window.Left = b.X;
                window.Top = b.Y;
                window.Width = b.Width;
                window.Height = b.Height;
            }
            else
            {
                // Minimized: no usable position, cascade from the top-left of the work area.
                var area = SystemParameters.WorkArea;
                window.Left = area.Left + 48 + 28 * index;
                window.Top = area.Top + 48 + 28 * index;
            }
            return window;
        }

        private static uint WindowDpi(IntPtr hWnd)
        {
            try
            {
                uint dpi = NativeMethods.GetDpiForWindow(hWnd);
                return dpi == 0 ? 96 : dpi;
            }
            catch (EntryPointNotFoundException)
            {
                return 96; // Windows before 10 (1607)
            }
        }

        private static string TitleOf(IntPtr hWnd)
        {
            var text = new StringBuilder(64);
            NativeMethods.GetWindowText(hWnd, text, text.Capacity);
            return text.ToString();
        }
    }
}
