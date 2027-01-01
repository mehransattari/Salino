namespace Satino.DataLayer
{
    public static class DatabaseUpdate
    {
        /// <summary>Runs the migrations this database has not had yet.</summary>
        public static void Run()
        {
            using var db = new SatinoContext();
            MarkExisting(db);
            db.Database.SetCommandTimeout(TimeSpan.FromMinutes(5));
            db.Database.Migrate();
        }

        /// <summary>
        /// A shop database older than the EF migrations has the first tables but no record of InitialCreate, and EF would
        /// try to create them again. Changes nothing on an empty or an already recorded database.
        /// </summary>
        public static void MarkExisting(SatinoContext db) => db.Database.ExecuteSqlRaw(@"
IF OBJECT_ID(N'dbo.Products', N'U') IS NOT NULL AND OBJECT_ID(N'dbo.FactorMains', N'U') IS NOT NULL AND OBJECT_ID(N'dbo.Users', N'U') IS NOT NULL
BEGIN
    IF OBJECT_ID(N'dbo.__EFMigrationsHistory', N'U') IS NULL
        CREATE TABLE dbo.__EFMigrationsHistory (
            MigrationId NVARCHAR(150) NOT NULL CONSTRAINT PK___EFMigrationsHistory PRIMARY KEY,
            ProductVersion NVARCHAR(32) NOT NULL
        );
    IF NOT EXISTS (SELECT 1 FROM dbo.__EFMigrationsHistory WHERE MigrationId = N'20261107134347_InitialCreate')
        INSERT dbo.__EFMigrationsHistory (MigrationId, ProductVersion) VALUES (N'20261107134347_InitialCreate', N'10.0.14');
END");
    }
}
