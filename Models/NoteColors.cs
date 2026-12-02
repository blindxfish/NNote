using System.Text.RegularExpressions;

namespace NNote
{
    public static class NoteColors
    {
        public const string Default = "#FF4081";

        public static readonly IReadOnlyList<(string Name, string Hex)> All = new[]
        {
            ("Pink",   "#FF4081"),
            ("Orange", "#FF8A3D"),
            ("Yellow", "#F5C542"),
            ("Green",  "#4CC38A"),
            ("Teal",   "#2EC4C4"),
            ("Blue",   "#4C9AFF"),
            ("Purple", "#A970FF"),
            ("Gray",   "#9AA0A6"),
        };

        private static readonly Regex HexPattern = new("^#[0-9A-Fa-f]{6}$", RegexOptions.Compiled);

        public static string Normalize(string? hex) =>
            hex != null && HexPattern.IsMatch(hex) ? hex.ToUpperInvariant() : Default;
    }
}
