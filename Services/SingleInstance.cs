using System.Security.Cryptography;
using System.Text;

namespace NNote
{
    /// <summary>
    /// Makes sure only one NNote process owns a given notes file. A second launch signals the first one
    /// (which then shows its notes) and exits, so two processes never overwrite each other's saves.
    /// "NNote.exe --quit" uses the same channel to ask the running copy to save and exit (used by the installer).
    /// </summary>
    public sealed class SingleInstance : IDisposable
    {
        private readonly Mutex _mutex;
        private readonly EventWaitHandle _show;
        private readonly EventWaitHandle _quit;
        private volatile bool _disposed;

        public SingleInstance(string dataFolder)
        {
            _mutex = new Mutex(true, MutexName(dataFolder), out bool createdNew);
            IsFirstInstance = createdNew;
            _show = new EventWaitHandle(false, EventResetMode.AutoReset, ShowName(dataFolder));
            _quit = new EventWaitHandle(false, EventResetMode.AutoReset, QuitName(dataFolder));
        }

        public bool IsFirstInstance { get; }

        /// <summary>Is an NNote 2 process already using this data folder?</summary>
        public static bool IsRunning(string dataFolder)
        {
            if (!Mutex.TryOpenExisting(MutexName(dataFolder), out var mutex)) return false;
            mutex.Dispose();
            return true;
        }

        /// <summary>
        /// Ask the running copy (if any) to save and exit, and wait for it. Returns false if it is still running.
        /// </summary>
        public static bool RequestQuit(string dataFolder, TimeSpan timeout)
        {
            if (!IsRunning(dataFolder)) return true;
            if (EventWaitHandle.TryOpenExisting(QuitName(dataFolder), out var quit))
            {
                using (quit) quit.Set();
            }
            var deadline = DateTime.UtcNow + timeout;
            while (IsRunning(dataFolder))
            {
                if (DateTime.UtcNow > deadline) return false;
                Thread.Sleep(100);
            }
            return true;
        }

        /// <summary>Called by a second launch: wake the running instance and let it take the foreground.</summary>
        public void SignalFirstInstance()
        {
            NativeMethods.AllowSetForegroundWindow(NativeMethods.ASFW_ANY);
            _show.Set();
        }

        public void ListenForSignals(Action onShow, Action onQuit)
        {
            var thread = new Thread(() =>
            {
                var handles = new WaitHandle[] { _show, _quit };
                while (!_disposed)
                {
                    int signalled;
                    try
                    {
                        signalled = WaitHandle.WaitAny(handles);
                    }
                    catch (ObjectDisposedException)
                    {
                        return;
                    }
                    if (_disposed) return;
                    if (signalled == 0) onShow();
                    else onQuit();
                }
            })
            {
                IsBackground = true,
                Name = "NNote single-instance listener",
            };
            thread.Start();
        }

        public void Dispose()
        {
            _disposed = true;
            if (IsFirstInstance)
            {
                try { _mutex.ReleaseMutex(); } catch (ApplicationException) { }
            }
            _mutex.Dispose();
        }

        // Scoped by data folder so a portable/test copy (--data) can run next to the normal one.
        private static string Key(string dataFolder) =>
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(dataFolder.ToUpperInvariant())))[..16];

        private static string MutexName(string dataFolder) => $@"Local\NNote-{Key(dataFolder)}-instance";
        private static string ShowName(string dataFolder) => $@"Local\NNote-{Key(dataFolder)}-show";
        private static string QuitName(string dataFolder) => $@"Local\NNote-{Key(dataFolder)}-quit";
    }
}
