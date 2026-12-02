namespace NNote
{
    /// <summary>Everything NNote writes to disk.</summary>
    public sealed class AppData
    {
        public int Version { get; set; } = 1;
        public List<WindowData> Windows { get; set; } = new();

        /// <summary>Recently deleted notes (newest last), for Ctrl+Shift+T.</summary>
        public List<Note> Trash { get; set; } = new();
    }

    /// <summary>One note window: its placement and the notes (tabs) it holds.</summary>
    public sealed class WindowData
    {
        public double Left { get; set; }
        public double Top { get; set; }
        public double Width { get; set; } = NoteWindow.DefaultWidth;
        /// <summary>Expanded height, even when the window is collapsed.</summary>
        public double Height { get; set; } = NoteWindow.DefaultHeight;
        public bool Pinned { get; set; }
        public bool Collapsed { get; set; }
        public int ActiveIndex { get; set; }
        public List<Note> Notes { get; set; } = new();
    }
}
