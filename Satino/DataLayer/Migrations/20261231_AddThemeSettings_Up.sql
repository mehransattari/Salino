-- Reversible UP migration: ThemeSettings, one row (Id = 1) for the storefront and admin colours.
-- Idempotent; touches no existing table. The site works without it and then keeps its default colours.

IF OBJECT_ID(N'dbo.ThemeSettings', N'U') IS NULL
    CREATE TABLE dbo.ThemeSettings (
        Id INT NOT NULL CONSTRAINT PK_ThemeSettings PRIMARY KEY CONSTRAINT CK_ThemeSettings_SingleRow CHECK (Id = 1),
        SitePreset VARCHAR(20) NOT NULL CONSTRAINT DF_ThemeSettings_SitePreset DEFAULT ('rose'),
        SiteAccent CHAR(7) NULL,
        AdminPreset VARCHAR(20) NOT NULL CONSTRAINT DF_ThemeSettings_AdminPreset DEFAULT ('rose'),
        AdminAccent CHAR(7) NULL,
        DefaultMode VARCHAR(10) NOT NULL CONSTRAINT DF_ThemeSettings_DefaultMode DEFAULT ('light'),
        UpdatedAt DATETIME NOT NULL CONSTRAINT DF_ThemeSettings_UpdatedAt DEFAULT (GETDATE())
    );
