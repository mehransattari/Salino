using Satino.DataLayer;

namespace Satino.SatinoUtilities
{
    /// <summary>The dot shown next to a colour name: the code chosen in the admin panel, or else a guess from the name.</summary>
    public static class ColorSwatch
    {
        private const string Unknown = "#d45d79";

        // The first match wins, so a longer name stands before the shorter one it contains.
        private static readonly (string Word, string Hex)[] Words =
        {
            ("قرمز", "#d9384a"), ("سرخ", "#d9384a"), ("زرشکی", "#8b1e3f"), ("بنفش", "#7c4aa8"), ("ارغوانی", "#7c4aa8"),
            ("یاسی", "#b388eb"), ("صورتی", "#e87ea1"), ("گل‌بهی", "#f28482"), ("گلبهی", "#f28482"), ("مرجانی", "#f28482"),
            ("رز", "#e87ea1"), ("مشکی", "#222222"), ("سیاه", "#222222"), ("سفید", "#ffffff"), ("عاجی", "#ffffff"),
            ("کرم", "#e8dcc8"), ("بژ", "#e8dcc8"), ("قهوه", "#7f5539"), ("نسکافه", "#7f5539"), ("طوسی", "#8d99ae"),
            ("خاکستری", "#8d99ae"), ("فیروزه", "#1b9aaa"), ("آبی", "#3a86ff"), ("سرمه", "#1d3557"), ("یشمی", "#2d6a4f"),
            ("سبز", "#40916c"), ("زرد", "#e9c46a"), ("خردلی", "#e9c46a"), ("نارنجی", "#f4a261"), ("طلایی", "#d4af37"),
        };

        public static string Guess(string name) =>
            Words.FirstOrDefault(w => name?.Contains(w.Word) == true).Hex ?? Unknown;

        /// <summary>Returns the colour of any name; the chosen codes are read once.</summary>
        public static Func<string, string> Read(SatinoContext db)
        {
            var chosen = db.Colors.Where(c => c.HexCode != null && c.color != null).Select(c => new { c.color, c.HexCode }).AsEnumerable()
                .GroupBy(c => c.color).ToDictionary(g => g.Key, g => g.First().HexCode);
            return name => name != null && chosen.TryGetValue(name, out var hex) ? hex : Guess(name);
        }
    }
}
