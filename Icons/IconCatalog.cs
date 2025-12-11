using System.Collections.Generic;
using System.Linq;

namespace ThreadsES.Icons
{
    public enum IconState { Regular, Disabled, Hover, DisabledR, Active }

    public sealed class IconEntry
    {
        public int Id { get; init; }
        public int IconNumber { get; init; }
        public int OrbitCount { get; init; }
        
        private static readonly Dictionary<IconState,string> PrefixMap = new()
        {
            { IconState.Regular, "r" },
            { IconState.Disabled, "d" },
            { IconState.Hover, "h" },
            { IconState.DisabledR, "dr" },
            { IconState.Active, "a" }
        };
        private static readonly Dictionary<IconState,string> SuffixMap = new()
        {
            { IconState.Regular, "r" },
            { IconState.Disabled, "d" },
            { IconState.Hover, "h" },
            { IconState.DisabledR, "r" },
            { IconState.Active, "a" }
        };
        public string GetPath(IconState state)
        {
            var prefix = PrefixMap[state];
            var suffix = SuffixMap[state];
            // Return with .png extension - the way it was working before
            return $"{prefix}{IconNumber:D3}{suffix}.png";
        }
        public string GetRegularPath() => GetPath(IconState.Regular);
        public string GetActivePath() => GetPath(IconState.Active);
        public string GetDisabledPath() => GetPath(IconState.Disabled);
        public string GetDisabledRPath() => GetPath(IconState.DisabledR);
    }

    public static class IconCatalog
    {
        private static readonly List<IconEntry> _entries = new();

        static IconCatalog()
        {
            for (int i = 1; i <= 12; i++)
            {
                // Map specific toolboxes to PNG icon numbers when available
                // Toolbox 2 -> 29 (Edit), Toolbox 3 -> 20 (File), Toolbox 4 -> 58 (Settings & Help), Toolbox 12 -> 83
                int iconNumber = (i == 2) ? 29 : (i == 3) ? 20 : (i == 4) ? 58 : (i == 12) ? 83 : 65 + i;
                _entries.Add(new IconEntry { Id = i, IconNumber = iconNumber, OrbitCount = 9 });
            }
            _entries.Add(new IconEntry { Id = 13, IconNumber = 67, OrbitCount = 0 });
            // Add explicit entries for additional catalog icon numbers used by toolbox orbits
            var extraNumbers = new[] { 77, 78, 79, 89 };
            int nextId = 14;
            foreach (var num in extraNumbers)
            {
                // Only add if not already present
                if (!_entries.Any(e => e.IconNumber == num))
                {
                    _entries.Add(new IconEntry { Id = nextId++, IconNumber = num, OrbitCount = 0 });
                }
            }
            // Add orbit-specific icons A..H (21..28) if not present
            var orbitANumbers = new[] { 21,22,23,24,25,26,27,28 };
            foreach (var num in orbitANumbers)
            {
                if (!_entries.Any(e => e.IconNumber == num))
                {
                    _entries.Add(new IconEntry { Id = nextId++, IconNumber = num, OrbitCount = 0 });
                }
            }
        }

        public static IconEntry? Get(int id) => _entries.FirstOrDefault(e => e.Id == id);
        public static IconEntry? GetByNumber(int number) => _entries.LastOrDefault(e => e.IconNumber == number);
    }
}
