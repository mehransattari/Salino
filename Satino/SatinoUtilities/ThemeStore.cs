using Microsoft.Extensions.Caching.Memory;
using Satino.DataLayer;
using Satino.Models;

namespace Satino.SatinoUtilities
{
    /// <summary>The checked theme choice with its ready colours. Text in it is safe to print.</summary>
    public sealed class ThemeState
    {
        public string SitePreset { get; init; }
        public string SiteAccent { get; init; }
        public string AdminPreset { get; init; }
        public string AdminAccent { get; init; }
        public string DefaultMode { get; init; }

        /// <summary>False when the ThemeSettings table is missing or could not be read.</summary>
        public bool StorageReady { get; init; }

        public ThemeColors Site { get; init; }
        public ThemeColors Admin { get; init; }

        /// <summary>
        /// Builds a state from untrusted values. Anything not on the fixed lists falls back to today's rose colours.
        /// </summary>
        public static ThemeState From(ThemeSetting row, bool storageReady)
        {
            var (sitePreset, siteAccent) = Check(row.SitePreset, row.SiteAccent);
            var (adminPreset, adminAccent) = Check(row.AdminPreset, row.AdminAccent);
            return new ThemeState
            {
                SitePreset = sitePreset,
                SiteAccent = siteAccent,
                AdminPreset = adminPreset,
                AdminAccent = adminAccent,
                DefaultMode = ThemePalette.IsMode(row.DefaultMode) ? row.DefaultMode : ThemePalette.DefaultMode,
                StorageReady = storageReady,
                Site = ThemePalette.Site(ThemePalette.Seed(sitePreset, siteAccent)),
                Admin = ThemePalette.Admin(ThemePalette.Seed(adminPreset, adminAccent)),
            };
        }

        private static (string Preset, string Accent) Check(string preset, string accent)
        {
            if (preset != ThemePalette.CustomPreset)
                return (ThemePalette.IsPreset(preset) ? preset : ThemePalette.DefaultPreset, null);
            var color = ThemePalette.NormalizeAccent(accent);
            return color == null ? (ThemePalette.DefaultPreset, null) : (preset, color);
        }
    }

    /// <summary>Reads and saves the one ThemeSettings row. A missing table never breaks a page.</summary>
    public sealed class ThemeStore(IMemoryCache cache, ILogger<ThemeStore> logger)
    {
        private const string CacheKey = "theme-settings";
        private readonly object _sync = new();

        /// <param name="refresh">Reads the database again instead of the cache.</param>
        public ThemeState Get(bool refresh = false)
        {
            if (!refresh && cache.TryGetValue(CacheKey, out ThemeState cached)) return cached;
            lock (_sync)
            {
                if (!refresh && cache.TryGetValue(CacheKey, out cached)) return cached;
                return Remember(Load());
            }
        }

        /// <summary>Saves the choice; returns false, changing nothing, when the database refuses it.</summary>
        public bool Save(ThemeSetting input)
        {
            // Store only the checked values, never the raw input.
            var state = ThemeState.From(input, true);
            lock (_sync)
            {
                try
                {
                    using var db = new SatinoContext();
                    var row = db.ThemeSettings.FirstOrDefault(x => x.Id == 1);
                    if (row == null) db.ThemeSettings.Add(row = new ThemeSetting());
                    row.SitePreset = state.SitePreset;
                    row.SiteAccent = state.SiteAccent;
                    row.AdminPreset = state.AdminPreset;
                    row.AdminAccent = state.AdminAccent;
                    row.DefaultMode = state.DefaultMode;
                    row.UpdatedAt = DateTime.Now;
                    db.SaveChanges();
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Saving the theme settings failed.");
                    cache.Remove(CacheKey);
                    return false;
                }
                Remember(state);
                return true;
            }
        }

        private ThemeState Load()
        {
            try
            {
                using var db = new SatinoContext();
                var row = db.ThemeSettings.AsNoTracking().FirstOrDefault(x => x.Id == 1);
                return ThemeState.From(row ?? new ThemeSetting(), true);
            }
            catch (Exception ex)
            {
                logger.LogWarning("Theme settings are not readable, using the default colours. {Message}", ex.Message);
                return ThemeState.From(new ThemeSetting(), false);
            }
        }

        private ThemeState Remember(ThemeState state) =>
            cache.Set(CacheKey, state, TimeSpan.FromMinutes(state.StorageReady ? 10 : 1));
    }
}
