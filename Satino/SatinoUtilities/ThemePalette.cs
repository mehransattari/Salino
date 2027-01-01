using System.Globalization;
using System.Text.RegularExpressions;

namespace Satino.SatinoUtilities
{
    public sealed record ThemePreset(string Key, string Name, string Accent);

    /// <summary>CSS variable values ("--page" => "#fff9fa") of one theme for both display modes.</summary>
    public sealed record ThemeColors(IReadOnlyDictionary<string, string> Light, IReadOnlyDictionary<string, string> Dark);

    /// <summary>
    /// Builds a whole palette from one accent colour in OKLCH. Text and button colours are moved step by step
    /// until they reach a contrast of 4.6, field borders until 3.05.
    /// </summary>
    public static class ThemePalette
    {
        public const string DefaultPreset = "rose";
        public const string CustomPreset = "custom";
        public const string DefaultMode = "light";

        private const double TextContrast = 4.6;
        private const double FieldContrast = 3.05;
        private const string White = "#ffffff";

        public static readonly IReadOnlyList<ThemePreset> Presets = new ThemePreset[]
        {
            new(DefaultPreset, "گلبهی", "#d45d79"),
            new("plum", "آلویی", "#7a3e8e"),
            new("emerald", "زمردی", "#1f7a5c"),
            new("petrol", "نفتی", "#1d6f86"),
            new("navy", "سرمه‌ای", "#34508f"),
            new("terracotta", "آجری", "#b5532f"),
            new("charcoal", "زغالی", "#4a4a52"),
        };

        public static bool IsPreset(string key) => key == CustomPreset || Presets.Any(p => p.Key == key);

        public static bool IsMode(string mode) => mode is "light" or "dark" or "system";

        /// <summary>The colour in lower case, or null when it is not exactly "#rrggbb".</summary>
        public static string NormalizeAccent(string value) =>
            value != null && Regex.IsMatch(value, @"\A#[0-9a-fA-F]{6}\z") ? value.ToLowerInvariant() : null;

        /// <summary>The colour a palette is built from; null means the stylesheet's own rose colours.</summary>
        public static string Seed(string preset, string accent) => preset switch
        {
            CustomPreset => NormalizeAccent(accent),
            DefaultPreset => null,
            _ => Presets.FirstOrDefault(p => p.Key == preset)?.Accent,
        };

        public static ThemeColors Site(string seed)
        {
            if (seed == null) return RoseSite;
            var (light, dark) = Build(seed);
            return new ThemeColors(light.SiteVariables(), dark.SiteVariables());
        }

        public static ThemeColors Admin(string seed)
        {
            if (seed == null) return RoseAdmin;
            var (light, dark) = Build(seed);
            return new ThemeColors(light.AdminVariables(), dark.AdminVariables());
        }

        /// <summary>True when the button colour had to move away from the chosen colour to stay readable.</summary>
        public static bool IsAdjusted(string seed)
        {
            if (seed == null) return false;
            var chosen = Rgb(seed);
            var used = Rgb(Build(seed).Light.Primary);
            return chosen.Zip(used, (a, b) => Math.Abs(a - b)).Max() > 2.5 / 255;
        }

        public static double Contrast(string a, string b)
        {
            double x = Luminance(a), y = Luminance(b);
            return (Math.Max(x, y) + .05) / (Math.Min(x, y) + .05);
        }

        #region Palette

        private sealed class Tones
        {
            public string Page, Surface, Surface2, Line, Ink, Muted, Primary, PrimaryHover, PrimaryContrast,
                Accent, AccentHover, AccentSoft, Field, Action, ActionHover, Shadow, ShadowSm, ShadowLg, Overlay, AdminOverlay;

            public Dictionary<string, string> SiteVariables() => new()
            {
                ["--page"] = Page,
                ["--surface"] = Surface,
                ["--surface-2"] = Surface2,
                ["--line"] = Line,
                ["--ink"] = Ink,
                ["--muted"] = Muted,
                ["--primary"] = Primary,
                ["--primary-hover"] = PrimaryHover,
                ["--primary-contrast"] = PrimaryContrast,
                ["--accent"] = Accent,
                ["--accent-soft"] = AccentSoft,
                ["--header-bg"] = Rgba(Surface, ".90"),
                ["--shadow"] = Shadow,
                ["--shadow-sm"] = ShadowSm,
                ["--overlay"] = Overlay,
                ["--focus-ring"] = Accent,
            };

            public Dictionary<string, string> AdminVariables() => new()
            {
                ["--page"] = Page,
                ["--surface"] = Surface,
                ["--surface-2"] = Surface2,
                ["--line"] = Line,
                ["--ink"] = Ink,
                ["--muted"] = Muted,
                ["--primary"] = Primary,
                ["--primary-hover"] = PrimaryHover,
                ["--primary-contrast"] = PrimaryContrast,
                ["--accent"] = Accent,
                ["--accent-hover"] = AccentHover,
                ["--accent-soft"] = AccentSoft,
                ["--action-bg"] = Action,
                ["--action-hover"] = ActionHover,
                ["--action-ink"] = PrimaryContrast,
                ["--topbar-bg"] = Rgba(Surface, ".86"),
                ["--rail"] = Surface,
                ["--rail-ink"] = Ink,
                ["--rail-muted"] = Muted,
                ["--rail-line"] = Line,
                ["--rail-active"] = AccentSoft,
                ["--rail-active-ink"] = Accent,
                ["--focus-ring"] = Accent,
                ["--field-line"] = Field,
                ["--shadow-sm"] = ShadowSm,
                ["--shadow-lg"] = ShadowLg,
                ["--overlay"] = AdminOverlay,
                ["--on-action"] = PrimaryContrast,
            };
        }

        private static (Tones Light, Tones Dark) Build(string seed)
        {
            var (l, c, h) = ToLch(seed);
            var tint = Math.Min(1, c / .12); // greys stay grey: neutrals take less colour from a pale seed
            var chroma = Math.Min(c, .17);

            var light = new Tones
            {
                Page = Hex(.985, .008 * tint, h),
                Surface = White,
                Surface2 = Hex(.966, .014 * tint, h),
                Line = Hex(.90, .026 * tint, h),
                AccentSoft = Hex(.955, .022 * tint, h),
                Ink = Hex(.27, .025 * tint, h),
                PrimaryContrast = White,
            };
            var lightBacks = new[] { light.Page, light.Surface2, light.AccentSoft };
            light.Muted = Fit(.47, .035 * tint, h, lightBacks, TextContrast, -1);
            light.Primary = Fit(Math.Min(l, .62), chroma, h, new[] { White }, TextContrast, -1);
            var primaryL = ToLch(light.Primary).L;
            light.PrimaryHover = Hex(primaryL - .06, chroma, h);
            light.Accent = Fit(primaryL - .02, chroma, h, lightBacks, TextContrast, -1);
            light.AccentHover = Hex(ToLch(light.Accent).L - .06, chroma, h);
            light.Field = Fit(.72, .05 * tint, h, new[] { White, light.Surface2 }, FieldContrast, -1);
            light.Action = light.Accent;
            light.ActionHover = light.AccentHover;
            var shade = Hex(.42, .11 * tint, h);
            light.Shadow = $"0 8px 28px {Rgba(shade, ".10")}";
            light.ShadowSm = $"0 2px 12px {Rgba(shade, ".08")}";
            light.ShadowLg = $"0 16px 48px {Rgba(shade, ".14")}";
            var veil = Hex(.24, .045 * tint, h);
            light.Overlay = Rgba(veil, ".45");
            light.AdminOverlay = Rgba(veil, ".48");

            var darkChroma = Math.Min(chroma, .14);
            var dark = new Tones
            {
                Page = Hex(.20, .012 * tint, h),
                Surface = Hex(.24, .017 * tint, h),
                Surface2 = Hex(.285, .022 * tint, h),
                Line = Hex(.38, .035 * tint, h),
                AccentSoft = Hex(.325, .05 * tint, h),
                Ink = Hex(.97, .008 * tint, h),
                PrimaryContrast = Hex(.19, .012 * tint, h),
                Shadow = "0 8px 28px rgba(0, 0, 0, .42)",
                ShadowSm = "0 2px 10px rgba(0, 0, 0, .35)",
                ShadowLg = "0 16px 48px rgba(0, 0, 0, .5)",
                Overlay = "rgba(0, 0, 0, .58)",
                AdminOverlay = "rgba(0, 0, 0, .62)",
            };
            dark.Muted = Fit(.82, .03 * tint, h, new[] { dark.AccentSoft }, TextContrast, 1);
            dark.Primary = Fit(.72, darkChroma, h, new[] { dark.PrimaryContrast, dark.Surface }, TextContrast, 1);
            dark.PrimaryHover = Hex(Math.Min(.95, ToLch(dark.Primary).L + .06), darkChroma, h);
            dark.Accent = Fit(.82, Math.Min(chroma, .11), h, new[] { dark.AccentSoft, dark.Surface2 }, TextContrast, 1);
            dark.AccentHover = Hex(Math.Min(.95, ToLch(dark.Accent).L + .06), Math.Min(chroma, .11), h);
            dark.Field = Fit(.55, .05 * tint, h, new[] { dark.Surface2, dark.Surface }, FieldContrast, 1);
            dark.Action = dark.Primary;
            dark.ActionHover = dark.PrimaryHover;
            return (light, dark);
        }

        // The colours of site-theme.css and admin-palette.css. They are only sent to the live preview and the
        // browser bar; a page with the rose theme prints no style tag. Keep them equal to the two files.
        private static readonly Tones RoseLight = new()
        {
            Page = "#fff9fa", Surface = White, Surface2 = "#fdf0f3", Line = "#f0d7de", Ink = "#2f2027", Muted = "#6e525d",
            Primary = "#d45d79", PrimaryHover = "#bc4864", PrimaryContrast = White,
            Accent = "#a63755", AccentHover = "#8d2b46", AccentSoft = "#fcebef", Field = "#ad7b8b",
            Action = "#a63755", ActionHover = "#8d2b46",
            Shadow = "0 8px 28px rgba(120, 40, 65, .10)", ShadowSm = "0 2px 12px rgba(120, 40, 65, .08)",
            ShadowLg = "0 16px 48px rgba(120, 40, 65, .14)",
            Overlay = "rgba(48, 22, 34, .45)", AdminOverlay = "rgba(48, 22, 34, .48)",
        };

        private static readonly Tones RoseDark = new()
        {
            Page = "#1b1418", Surface = "#261c22", Surface2 = "#31232b", Line = "#513b47", Ink = "#fdf2f5", Muted = "#d9bdc7",
            Primary = "#eb7c96", PrimaryHover = "#f594ab", PrimaryContrast = "#1b1116",
            Accent = "#ffa8bc", AccentHover = "#ffc0cf", AccentSoft = "#432835", Field = "#8f6c7a",
            Action = "#eb7c96", ActionHover = "#f594ab",
            Shadow = "0 8px 28px rgba(0, 0, 0, .42)", ShadowSm = "0 2px 10px rgba(0, 0, 0, .35)",
            ShadowLg = "0 16px 48px rgba(0, 0, 0, .5)",
            Overlay = "rgba(0, 0, 0, .58)", AdminOverlay = "rgba(0, 0, 0, .62)",
        };

        private static readonly ThemeColors RoseSite = new(RoseLight.SiteVariables(), RoseDark.SiteVariables());
        private static readonly ThemeColors RoseAdmin = new(RoseLight.AdminVariables(), RoseDark.AdminVariables());

        #endregion

        #region Colour math

        private static double ToLinear(double v) => v <= .04045 ? v / 12.92 : Math.Pow((v + .055) / 1.055, 2.4);

        private static double ToGamma(double v) => v <= .0031308 ? 12.92 * v : 1.055 * Math.Pow(v, 1 / 2.4) - .055;

        private static int Channel(string hex, int start) =>
            int.Parse(hex.AsSpan(start, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);

        private static double[] Rgb(string hex) =>
            new[] { Channel(hex, 1) / 255d, Channel(hex, 3) / 255d, Channel(hex, 5) / 255d };

        private static string Rgba(string hex, string alpha) =>
            FormattableString.Invariant($"rgba({Channel(hex, 1)}, {Channel(hex, 3)}, {Channel(hex, 5)}, {alpha})");

        private static double Luminance(string hex)
        {
            var c = Rgb(hex);
            return .2126 * ToLinear(c[0]) + .7152 * ToLinear(c[1]) + .0722 * ToLinear(c[2]);
        }

        private static (double L, double C, double H) ToLch(string hex)
        {
            var c = Rgb(hex);
            double r = ToLinear(c[0]), g = ToLinear(c[1]), b = ToLinear(c[2]);
            var l = Math.Cbrt(.4122214708 * r + .5363325363 * g + .0514459929 * b);
            var m = Math.Cbrt(.2119034982 * r + .6806995451 * g + .1073969566 * b);
            var s = Math.Cbrt(.0883024619 * r + .2817188376 * g + .6299787005 * b);
            var labA = 1.9779984951 * l - 2.428592205 * m + .4505937099 * s;
            var labB = .0259040371 * l + .7827717662 * m - .808675766 * s;
            return (.2104542553 * l + .793617785 * m - .0040720468 * s,
                Math.Sqrt(labA * labA + labB * labB), Math.Atan2(labB, labA));
        }

        private static double[] ToLinearRgb(double lightness, double chroma, double hue)
        {
            double a = chroma * Math.Cos(hue), b = chroma * Math.Sin(hue);
            var l = Math.Pow(lightness + .3963377774 * a + .2158037573 * b, 3);
            var m = Math.Pow(lightness - .1055613458 * a - .0638541728 * b, 3);
            var s = Math.Pow(lightness - .0894841775 * a - 1.291485548 * b, 3);
            return new[]
            {
                4.0767416621 * l - 3.3077115913 * m + .2309699292 * s,
                -1.2684380046 * l + 2.6097574011 * m - .3413193965 * s,
                -.0041960863 * l - .7034186147 * m + 1.707614701 * s,
            };
        }

        /// <summary>The colour as "#rrggbb", losing chroma until it fits in sRGB.</summary>
        private static string Hex(double lightness, double chroma, double hue)
        {
            while (true)
            {
                var rgb = ToLinearRgb(lightness, chroma, hue);
                if (chroma <= 0 || rgb.All(x => x >= -.0005 && x <= 1.0005))
                    return "#" + string.Concat(rgb.Select(x =>
                        ((int)Math.Floor(ToGamma(Math.Clamp(x, 0, 1)) * 255 + .5)).ToString("x2", CultureInfo.InvariantCulture)));
                chroma = Math.Max(0, chroma - .004);
            }
        }

        /// <summary>Moves the lightness (direction -1 darker, 1 lighter) until the colour is readable on every background.</summary>
        private static string Fit(double lightness, double chroma, double hue, string[] backgrounds, double minimum, int direction)
        {
            for (; lightness > 0 && lightness < 1; lightness += direction * .005)
            {
                var color = Hex(lightness, chroma, hue);
                if (backgrounds.All(b => Contrast(color, b) >= minimum)) return color;
            }
            return direction < 0 ? "#000000" : White;
        }

        #endregion
    }
}
