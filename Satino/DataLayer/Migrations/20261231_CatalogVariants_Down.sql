-- DOWN: removes the variants that the UP file made from fabrics, so those products sell at their fabric price again.
-- It takes back prices, stock and images edited on those variants since. Order lines keep their text and amounts.
-- The new columns and tables stay by default: the site's code reads them. Part 2 is only for going back to the older code.
SET XACT_ABORT, QUOTED_IDENTIFIER, ANSI_NULLS ON;
GO
BEGIN TRANSACTION;

UPDATE d SET VariantId = NULL
FROM dbo.FactorDetails d JOIN dbo.ProductVariants v ON v.Id = d.VariantId
WHERE v.SourceVariationKey LIKE N'legacy:%';

DELETE dbo.ProductVariants WHERE SourceVariationKey LIKE N'legacy:%';
PRINT CONCAT('Variants removed: ', @@ROWCOUNT);

COMMIT;
GO

/* Part 2: also drop what the UP file added. Everything stored in it is lost (SEO texts, colour codes, group prices…).
   Run it only together with the older code.

BEGIN TRANSACTION;
IF COL_LENGTH('dbo.FactorMains', 'CustomerGroupId') IS NOT NULL
BEGIN
    ALTER TABLE dbo.FactorMains DROP CONSTRAINT FK_FactorMains_CustomerGroups;
    ALTER TABLE dbo.FactorMains DROP COLUMN CustomerGroupId;
END
DROP TABLE IF EXISTS dbo.StockMovements, dbo.PriceRules, dbo.CustomerGroups;
DROP INDEX IF EXISTS UX_ProductVariants_Sku ON dbo.ProductVariants;
ALTER TABLE dbo.ProductVariants DROP COLUMN IF EXISTS LowStockThreshold, ArchivedAt, RowVersion;
ALTER TABLE dbo.Galleries DROP CONSTRAINT IF EXISTS FK_Galleries_Colors;
ALTER TABLE dbo.Galleries DROP COLUMN IF EXISTS ColorId, AltText;
ALTER TABLE dbo.Colors DROP CONSTRAINT IF EXISTS DF_Colors_SortOrder;
ALTER TABLE dbo.Colors DROP COLUMN IF EXISTS HexCode, SortOrder;
ALTER TABLE dbo.GroupProducts DROP CONSTRAINT IF EXISTS DF_GroupProducts_SortOrder;
ALTER TABLE dbo.GroupProducts DROP COLUMN IF EXISTS SortOrder;
ALTER TABLE dbo.FarbicTypes DROP CONSTRAINT IF EXISTS DF_FarbicTypes_SortOrder;
ALTER TABLE dbo.FarbicTypes DROP COLUMN IF EXISTS SortOrder;
ALTER TABLE dbo.Products DROP COLUMN IF EXISTS ArchivedAt, UpdatedAt, SeoTitle, SeoDescription, WholesaleMinQty, PackQty;
COMMIT;
*/
