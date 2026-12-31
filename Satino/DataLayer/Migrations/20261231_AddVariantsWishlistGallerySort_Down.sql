-- Reversible DOWN migration (rolls back schema additions without touching legacy tables/data)

IF OBJECT_ID('dbo.WishlistItems', 'U') IS NOT NULL
    DROP TABLE dbo.WishlistItems;

IF OBJECT_ID('dbo.ProductVariants', 'U') IS NOT NULL
    DROP TABLE dbo.ProductVariants;

IF COL_LENGTH('dbo.FactorDetails', 'VariantSummary') IS NOT NULL
    ALTER TABLE dbo.FactorDetails DROP COLUMN VariantSummary;

IF COL_LENGTH('dbo.FactorDetails', 'VariantId') IS NOT NULL
    ALTER TABLE dbo.FactorDetails DROP COLUMN VariantId;

IF COL_LENGTH('dbo.Galleries', 'SortOrder') IS NOT NULL
BEGIN
    IF OBJECT_ID('DF_Galleries_SortOrder', 'D') IS NOT NULL
        ALTER TABLE dbo.Galleries DROP CONSTRAINT DF_Galleries_SortOrder;
    ALTER TABLE dbo.Galleries DROP COLUMN SortOrder;
END

IF COL_LENGTH('dbo.Products', 'SourceUrl') IS NOT NULL
    ALTER TABLE dbo.Products DROP COLUMN SourceUrl;

IF COL_LENGTH('dbo.Products', 'CollectionName') IS NOT NULL
    ALTER TABLE dbo.Products DROP COLUMN CollectionName;

IF COL_LENGTH('dbo.Products', 'ShortDescription') IS NOT NULL
    ALTER TABLE dbo.Products DROP COLUMN ShortDescription;
