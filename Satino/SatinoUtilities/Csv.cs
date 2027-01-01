using System.Text;

namespace Satino.SatinoUtilities
{
    /// <summary>CSV as Excel reads and writes it. A text that Excel would run as a formula gets an apostrophe, which Read takes off again.</summary>
    public static class Csv
    {
        public static byte[] Write(IEnumerable<string[]> rows)
        {
            var text = new StringBuilder();
            foreach (var row in rows) text.AppendJoin(',', row.Select(Cell)).Append("\r\n");
            return Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(text.ToString())).ToArray();
        }

        private static string Cell(string text)
        {
            text ??= "";
            if (IsFormula(text)) text = "'" + text;
            return text.IndexOfAny([',', ';', '\t', '"', '\r', '\n']) < 0 ? text : $"\"{text.Replace("\"", "\"\"")}\"";
        }

        // Apostrophes in front are counted too, so a text that really starts with '= comes back unchanged.
        private static bool IsFormula(string text) => text.TrimStart('\'') is ['=' or '+' or '-' or '@' or '\t' or '\r', ..];

        /// <summary>All rows, blank ones included, so that the numbers match Excel. Comma, semicolon and tab files are accepted.</summary>
        public static List<string[]> Read(byte[] content)
        {
            string text;
            try { text = new UTF8Encoding(false, true).GetString(content).TrimStart('\uFEFF'); }
            catch (DecoderFallbackException) { throw new FormatException("فایل UTF-8 نیست. در اکسل با نوع «CSV UTF-8» ذخیره کنید."); }

            var separator = Separator(text);
            var rows = new List<string[]>();
            var row = new List<string>();
            var cell = new StringBuilder();
            var quoted = false;

            void EndCell()
            {
                var value = cell.ToString();
                row.Add(value.StartsWith('\'') && IsFormula(value) ? value[1..] : value);
                cell.Clear();
            }

            for (var i = 0; i < text.Length; i++)
            {
                var c = text[i];
                if (quoted)
                {
                    if (c != '"') cell.Append(c);
                    else if (i + 1 < text.Length && text[i + 1] == '"') cell.Append(text[i++]);
                    else quoted = false;
                }
                else if (c == '"' && cell.Length == 0) quoted = true;
                else if (c == separator) EndCell();
                else if (c == '\n')
                {
                    EndCell();
                    rows.Add(row.ToArray());
                    row.Clear();
                }
                else if (c != '\r') cell.Append(c);
            }
            if (quoted) throw new FormatException("علامت \" در یکی از خانه‌ها بسته نشده است.");
            if (cell.Length > 0 || row.Count > 0)
            {
                EndCell();
                rows.Add(row.ToArray());
            }
            return rows;
        }

        private static char Separator(string text)
        {
            var header = text.Split('\n', 2)[0];
            return new[] { ',', ';', '\t' }.MaxBy(c => header.Count(x => x == c));
        }
    }
}
