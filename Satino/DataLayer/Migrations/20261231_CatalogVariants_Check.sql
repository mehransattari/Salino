-- Read-only: what 20261231_CatalogVariants_Up.sql would do on this database. Changes nothing.
SET NOCOUNT ON;

SELECT p.Id, p.CodeKala, p.Name, p.IsShow,
       (SELECT COUNT(DISTINCT f.FarbicTypeId) FROM dbo.FarbicTypeProducts f WHERE f.ProductId = p.Id) AS Fabrics,
       (SELECT COUNT(DISTINCT c.ColorId) FROM dbo.ColorsProducts c WHERE c.ProductId = p.Id) AS Colours,
       (SELECT COUNT(DISTINCT f.FarbicTypeId) FROM dbo.FarbicTypeProducts f WHERE f.ProductId = p.Id)
         * ISNULL(NULLIF((SELECT COUNT(DISTINCT c.ColorId) FROM dbo.ColorsProducts c WHERE c.ProductId = p.Id), 0), 1) AS NewVariants
FROM dbo.Products p
WHERE NOT EXISTS (SELECT 1 FROM dbo.ProductVariants v WHERE v.ProductId = p.Id)
ORDER BY NewVariants DESC, p.Id;

-- Products linked to every fabric were probably linked by the old form, not by choice: check them.
SELECT COUNT(*) AS LinkedToEveryFabric
FROM (SELECT ProductId FROM dbo.FarbicTypeProducts GROUP BY ProductId
      HAVING COUNT(DISTINCT FarbicTypeId) = (SELECT COUNT(*) FROM dbo.FarbicTypes)) x;

SELECT CodeKala, COUNT(*) AS SameCode FROM dbo.Products WHERE CodeKala <> N'' GROUP BY CodeKala HAVING COUNT(*) > 1;
SELECT Sku, COUNT(*) AS SameSku FROM dbo.ProductVariants WHERE Sku <> N'' GROUP BY Sku HAVING COUNT(*) > 1;
SELECT tiltle, PriceMain, IsShow FROM dbo.FarbicTypes WHERE PriceMain <= 0 OR IsShow = 0;

-- These products cannot be saved in the panel until a fabric gets a name of its own.
SELECT f.ProductId, t.tiltle AS SameOrEmptyFabricName, COUNT(DISTINCT t.Id) AS Fabrics
FROM dbo.FarbicTypeProducts f JOIN dbo.FarbicTypes t ON t.Id = f.FarbicTypeId
GROUP BY f.ProductId, t.tiltle
HAVING COUNT(DISTINCT t.Id) > 1 OR ISNULL(t.tiltle, N'') = N'';

-- Fabrics with several wholesale rows: only the newest row for each number of designs becomes a price rule.
SELECT t.tiltle AS WholesaleFabric, m.MinSelectedProduct, m.[Count], m.PriceMajor, m.Createdate
FROM dbo.MajorShops m JOIN dbo.FarbicTypes t ON t.Id = m.FarbicId
WHERE (SELECT COUNT(*) FROM dbo.MajorShops x WHERE x.FarbicId = m.FarbicId) > 1
ORDER BY t.tiltle, m.MinSelectedProduct, m.Createdate DESC, m.Id DESC;
