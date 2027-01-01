using System.Collections.Generic;
using Satino.SatinoUtilities;

namespace Satino.ViewModels
{
    public class ThemeSettingsViewModel
    {
        public string SitePreset { get; set; }
        public string SiteAccent { get; set; }
        public string AdminPreset { get; set; }
        public string AdminAccent { get; set; }
        public string DefaultMode { get; set; }

        /// <summary>The ready-made themes. "custom" is not in this list; it needs an accent.</summary>
        public IReadOnlyList<ThemePreset> Presets => ThemePalette.Presets;

        /// <summary>False when the ThemeSettings table is missing or unreadable, so nothing can be saved.</summary>
        public bool StorageReady { get; set; }
    }
}
