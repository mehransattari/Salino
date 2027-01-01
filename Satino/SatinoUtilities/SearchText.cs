using System.Linq.Expressions;

namespace Satino.SatinoUtilities
{
    /// <summary>
    /// The one search rule of the shop. Spelling variants (Arabic letters, digits, half-space, joined words, plural «ها»)
    /// are removed from the customer's words here and from the columns in SQL, with the same table.
    /// </summary>
    public static class SearchText
    {
        // Compares character by character; the database's own collation ignores the half-space.
        private const string Collation = "Latin1_General_BIN2";

        private static readonly (string From, string To)[] Variants = Pairs().ToArray();

        private static IEnumerable<(string, string)> Pairs()
        {
            foreach (var html in new[] { "&nbsp;", "&zwnj;" }) yield return (html, "");
            // Space, no-break space, hyphen, tatweel, zero-width and direction marks, then the vowel signs.
            foreach (var ignored in " \u00A0-\u0640\u200B\u200C\u200D\u200E\u200F\u064B\u064C\u064D\u064E\u064F\u0650\u0651\u0652\u0654")
                yield return (ignored.ToString(), "");
            const string from = "يىئكةۀأإآؤ", to = "یییکههاااو";
            for (int i = 0; i < from.Length; i++) yield return (from[i].ToString(), to[i].ToString());
            for (int digit = 0; digit < 10; digit++)
            {
                yield return (((char)('۰' + digit)).ToString(), digit.ToString());
                yield return (((char)('٠' + digit)).ToString(), digit.ToString());
            }
        }

        /// <summary>The words that must all be found. Empty when the text holds nothing to search for.</summary>
        public static List<string> Words(string text)
        {
            text ??= "";
            if (text.Length > 100) text = text[..100];
            var words = text.Split([' ', '\u00A0', '\t', '\r', '\n', '\u200C', ',', '،'], StringSplitOptions.RemoveEmptyEntries)
                .Select(Normalize).Where(word => word != "").ToList();
            var stems = words.Select(Singular).Where(word => word != "").Distinct().Take(8).ToList();
            return stems.Count > 0 ? stems : words.Take(1).ToList();
        }

        /// <summary>Keeps the rows whose text holds the word, in any spelling. Runs in SQL.</summary>
        public static IQueryable<T> Having<T>(this IQueryable<T> rows, Expression<Func<T, string>> text, string word)
        {
            Expression column = Expression.Call(typeof(RelationalDbFunctionsExtensions), nameof(RelationalDbFunctionsExtensions.Collate),
                [typeof(string)], Expression.Property(null, typeof(EF), nameof(EF.Functions)), text.Body, Expression.Constant(Collation));
            foreach (var (from, to) in Variants)
                column = Expression.Call(column, nameof(string.Replace), null, Expression.Constant(from), Expression.Constant(to));
            column = Expression.Call(column, nameof(string.ToLower), null);

            // From a closure, so EF sends the word as a parameter and escapes % _ [ in it.
            Expression<Func<string>> value = () => word;
            return rows.Where(Expression.Lambda<Func<T, bool>>(
                Expression.Call(column, nameof(string.Contains), null, value.Body), text.Parameters));
        }

        private static string Normalize(string text) =>
            Variants.Aggregate(text, (current, pair) => current.Replace(pair.From, pair.To)).ToLowerInvariant();

        private static string Singular(string word)
        {
            if (word is "ها" or "های" or "هایی") return "";
            foreach (var ending in new[] { "هایی", "های", "ها" })
                if (word.Length >= ending.Length + 2 && word.EndsWith(ending, StringComparison.Ordinal))
                    return word[..^ending.Length];
            return word;
        }
    }
}
