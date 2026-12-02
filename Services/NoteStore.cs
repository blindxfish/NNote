using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows.Threading;

namespace NNote
{
    /// <summary>
    /// Loads and auto-saves all notes to a JSON file. Saves are debounced (so typing doesn't hit the disk on
    /// every keystroke) but never postponed for longer than <see cref="MaxDelay"/>. Writes are atomic: the new
    /// file is written next to the old one and swapped in, keeping the previous version as a .bak.
    /// </summary>
    public sealed class NoteStore
    {
        private static readonly TimeSpan Debounce = TimeSpan.FromMilliseconds(600);
        private static readonly TimeSpan MaxDelay = TimeSpan.FromSeconds(3);
        private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(5);
        private const int TrashLimit = 30;
        private const long MaxLogBytes = 512 * 1024;

        private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

        private readonly Func<List<WindowData>> _snapshot;
        private readonly DispatcherTimer _timer;
        private DateTime? _dirtySince;
        private readonly List<Note> _trash = new();

        public NoteStore(string folder, Func<List<WindowData>> snapshot)
        {
            Folder = folder;
            FilePath = Path.Combine(folder, "notes.json");
            _snapshot = snapshot;
            _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = Debounce };
            _timer.Tick += (_, _) => SaveNow();
        }

        public static string DefaultFolder =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NNote");

        public string Folder { get; }
        public string FilePath { get; }
        public bool HasTrash => _trash.Count > 0;

        /// <summary>
        /// Set after the final save on exit, so windows being torn down afterwards can't overwrite it.
        /// </summary>
        public bool IsSealed { get; private set; }

        public void SaveAndSeal()
        {
            if (IsSealed) return;
            SaveNow();
            IsSealed = true;
        }

        public AppData Load()
        {
            Directory.CreateDirectory(Folder);
            foreach (var path in new[] { FilePath, FilePath + ".bak" })
            {
                if (!File.Exists(path)) continue;
                try
                {
                    var data = JsonSerializer.Deserialize<AppData>(File.ReadAllText(path, Encoding.UTF8), JsonOptions);
                    if (data == null) continue;
                    Normalize(data);
                    _trash.Clear();
                    _trash.AddRange(data.Trash);
                    if (path != FilePath) Log($"Loaded notes from backup {path}");
                    return data;
                }
                catch (Exception ex)
                {
                    Log($"Could not read {path}: {ex}");
                    PreserveUnreadable(path);
                }
            }
            return new AppData();
        }

        /// <summary>Schedule a save. Cheap to call often.</summary>
        public void RequestSave()
        {
            if (IsSealed) return;
            var now = DateTime.UtcNow;
            _dirtySince ??= now;
            if (now - _dirtySince.Value >= MaxDelay)
            {
                SaveNow();
                return;
            }
            _timer.Stop();
            _timer.Interval = Debounce;
            _timer.Start();
        }

        /// <summary>Write everything now. Returns false (and retries later) if the file couldn't be written.</summary>
        public bool SaveNow()
        {
            _timer.Stop();
            if (IsSealed) return false;
            try
            {
                var data = new AppData { Windows = _snapshot(), Trash = _trash.ToList() };
                WriteAtomically(JsonSerializer.Serialize(data, JsonOptions));
                _dirtySince = null;
                return true;
            }
            catch (Exception ex)
            {
                Log($"Save failed: {ex}");
                _timer.Interval = RetryDelay;
                _timer.Start();
                return false;
            }
        }

        public void AddToTrash(Note note)
        {
            if (note.IsBlank) return;
            _trash.Remove(note);
            _trash.Add(note);
            if (_trash.Count > TrashLimit) _trash.RemoveRange(0, _trash.Count - TrashLimit);
            RequestSave();
        }

        public Note? PopTrash()
        {
            if (_trash.Count == 0) return null;
            var note = _trash[^1];
            _trash.RemoveAt(_trash.Count - 1);
            RequestSave();
            return note;
        }

        private void WriteAtomically(string json)
        {
            Directory.CreateDirectory(Folder);
            var tmp = FilePath + ".tmp";
            using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
            using (var writer = new StreamWriter(fs, new UTF8Encoding(false)))
            {
                writer.Write(json);
                writer.Flush();
                fs.Flush(true);
            }

            if (!File.Exists(FilePath))
            {
                File.Move(tmp, FilePath);
                return;
            }
            try
            {
                File.Replace(tmp, FilePath, FilePath + ".bak", ignoreMetadataErrors: true);
            }
            catch (IOException)
            {
                // File.Replace isn't supported everywhere (e.g. some network/virtual drives); fall back to copy.
                File.Copy(FilePath, FilePath + ".bak", overwrite: true);
                File.Copy(tmp, FilePath, overwrite: true);
                File.Delete(tmp);
            }
        }

        private void PreserveUnreadable(string path)
        {
            try
            {
                File.Copy(path, $"{path}.unreadable-{DateTime.Now:yyyyMMdd-HHmmss}", overwrite: false);
            }
            catch (Exception ex)
            {
                Log($"Could not preserve unreadable file {path}: {ex.Message}");
            }
        }

        private static void Normalize(AppData data)
        {
            data.Windows ??= new();
            data.Trash = (data.Trash ?? new()).Where(n => n != null).ToList();
            foreach (var w in data.Windows.Where(w => w != null))
                w.Notes = (w.Notes ?? new()).Where(n => n != null).ToList();
            data.Windows = data.Windows.Where(w => w != null && w.Notes.Count > 0).ToList();
        }

        public void Log(string message)
        {
            try
            {
                Directory.CreateDirectory(Folder);
                var logPath = Path.Combine(Folder, "nnote.log");
                if (File.Exists(logPath) && new FileInfo(logPath).Length > MaxLogBytes)
                    File.Delete(logPath);
                File.AppendAllText(logPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}{Environment.NewLine}");
            }
            catch
            {
                // Logging must never take the app down.
            }
        }
    }
}
