using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Satino.DataLayer.Migrations
{
    /// <summary>
    /// Runs 20261231_Release_All.sql, the same file that can be run by hand. It also moves the old fabric and wholesale
    /// prices, which generated operations would not do, and skips whatever the database already has.
    /// </summary>
    public partial class CatalogRelease : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            using var stream = typeof(CatalogRelease).Assembly.GetManifestResourceStream("20261231_Release_All.sql");
            using var reader = new StreamReader(stream);
            migrationBuilder.Sql(reader.ReadToEnd());
        }

        protected override void Down(MigrationBuilder migrationBuilder) =>
            throw new NotSupportedException("Restore the backup, or run the 20261231_*_Down.sql files by hand.");
    }
}
