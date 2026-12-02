using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;

namespace NNote
{
    /// <summary>
    /// A single note. Persisted fields are plain properties; UI-only state is marked [JsonIgnore].
    /// </summary>
    public sealed class Note : INotifyPropertyChanged
    {
        public const string PlaceholderTitle = "New note";
        private const int MaxDerivedTitleLength = 40;

        private string _title = "";
        private string _content = "";
        private string _color = NoteColors.Default;
        private bool _isActive;
        private bool _isEditingTitle;

        public event PropertyChangedEventHandler? PropertyChanged;

        public string Id { get; set; } = Guid.NewGuid().ToString("N");

        public string Title
        {
            get => _title;
            set
            {
                value ??= "";
                if (_title == value) return;
                _title = value;
                Raise();
                Raise(nameof(DisplayTitle));
                Raise(nameof(IsTitleFallback));
            }
        }

        public string Content
        {
            get => _content;
            set
            {
                value ??= "";
                if (_content == value) return;
                _content = value;
                Raise();
                if (IsTitleFallback) Raise(nameof(DisplayTitle));
            }
        }

        /// <summary>Accent colour as "#RRGGBB".</summary>
        public string Color
        {
            get => _color;
            set
            {
                value = NoteColors.Normalize(value);
                if (_color == value) return;
                _color = value;
                Raise();
            }
        }

        public DateTime Created { get; set; } = DateTime.Now;
        public DateTime Modified { get; set; } = DateTime.Now;

        /// <summary>The name if one was given, otherwise the first line of the note.</summary>
        [JsonIgnore]
        public string DisplayTitle
        {
            get
            {
                if (!string.IsNullOrWhiteSpace(_title)) return _title.Trim();
                var first = FirstLine(_content);
                return first.Length == 0 ? PlaceholderTitle : first;
            }
        }

        [JsonIgnore] public bool IsTitleFallback => string.IsNullOrWhiteSpace(_title);

        [JsonIgnore] public bool IsBlank => string.IsNullOrWhiteSpace(_title) && string.IsNullOrWhiteSpace(_content);

        [JsonIgnore]
        public bool IsActive
        {
            get => _isActive;
            set { if (_isActive != value) { _isActive = value; Raise(); } }
        }

        [JsonIgnore]
        public bool IsEditingTitle
        {
            get => _isEditingTitle;
            set { if (_isEditingTitle != value) { _isEditingTitle = value; Raise(); } }
        }

        private static string FirstLine(string text)
        {
            int start = 0;
            while (start < text.Length)
            {
                int end = text.IndexOf('\n', start);
                if (end < 0) end = text.Length;
                var line = text.AsSpan(start, end - start).Trim();
                if (line.Length > 0)
                {
                    return line.Length > MaxDerivedTitleLength
                        ? string.Concat(line[..MaxDerivedTitleLength].TrimEnd(), "…")
                        : line.ToString();
                }
                start = end + 1;
            }
            return "";
        }

        private void Raise([CallerMemberName] string? name = null) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
