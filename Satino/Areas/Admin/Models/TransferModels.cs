namespace Satino.Areas.Admin.Models
{
    /// <summary>One product of an imported file and what the import does with it.</summary>
    public sealed class TransferItem
    {
        public const string New = "new", Changed = "changed", Same = "same", Error = "error";

        public string Kind { get; set; } = Same;
        /// <summary>The first row of the product in the file, counted as Excel does.</summary>
        public int Row { get; init; }
        public string Code { get; init; }
        public string Name { get; set; }
        public List<TransferChange> Changes { get; } = new();
        public List<TransferProblem> Problems { get; } = new();

        /// <summary>What will be saved; null when nothing changes.</summary>
        [System.Text.Json.Serialization.JsonIgnore]
        public ProductForm Form { get; set; }
    }

    /// <param name="Where">The variant; null for the product itself.</param>
    /// <param name="Old">Null when the row or the text is new.</param>
    public sealed record TransferChange(int Row, string Where, string Field, string Old, string New);

    public sealed record TransferProblem(int Row, string Text);

    /// <summary>The answer of a preview and of an import.</summary>
    /// <param name="Stamp">Belongs to exactly this file and these changes; the import runs only when it still fits.</param>
    public sealed record TransferResult(bool Ok, string Message, List<TransferItem> Items, string Stamp, bool Applied = false);
}
