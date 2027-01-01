-- Reversible DOWN migration: drops only ThemeSettings. The saved colour choice is lost; the site returns to its default colours.

IF OBJECT_ID(N'dbo.ThemeSettings', N'U') IS NOT NULL
    DROP TABLE dbo.ThemeSettings;
