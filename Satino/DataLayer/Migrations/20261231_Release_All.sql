-- One file for the server: open it in SSMS on the site database (after a backup) and run it once. Safe to run again.
SET QUOTED_IDENTIFIER, ANSI_NULLS ON;
GO
PRINT N'--- AddVariantsWishlistGallerySort_Up';
GO
-- Reversible UP migration: ProductVariants, WishlistItems, Gallery.SortOrder,
-- Product (ShortDescription, CollectionName, SourceUrl), FactorDetail (VariantId, VariantSummary)
-- Idempotent and safe for existing Salino/Satino databases.

IF COL_LENGTH('dbo.Products', 'ShortDescription') IS NULL
    ALTER TABLE dbo.Products ADD ShortDescription NVARCHAR(500) NULL;

IF COL_LENGTH('dbo.Products', 'CollectionName') IS NULL
    ALTER TABLE dbo.Products ADD CollectionName NVARCHAR(120) NULL;

IF COL_LENGTH('dbo.Products', 'SourceUrl') IS NULL
    ALTER TABLE dbo.Products ADD SourceUrl NVARCHAR(400) NULL;

IF COL_LENGTH('dbo.Galleries', 'SortOrder') IS NULL
    ALTER TABLE dbo.Galleries ADD SortOrder INT NOT NULL CONSTRAINT DF_Galleries_SortOrder DEFAULT (0);

IF COL_LENGTH('dbo.FactorDetails', 'VariantId') IS NULL
    ALTER TABLE dbo.FactorDetails ADD VariantId INT NULL;

IF COL_LENGTH('dbo.FactorDetails', 'VariantSummary') IS NULL
    ALTER TABLE dbo.FactorDetails ADD VariantSummary NVARCHAR(250) NULL;

IF OBJECT_ID('dbo.ProductVariants', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.ProductVariants (
        Id INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        ProductId INT NOT NULL,
        Sku NVARCHAR(100) NULL,
        ProductType NVARCHAR(80) NULL,
        FarbicTypeId INT NULL,
        FabricName NVARCHAR(100) NULL,
        CompositeLabel NVARCHAR(150) NULL,
        SizeLabel NVARCHAR(80) NULL,
        SizeWidth INT NULL,
        SizeHeight INT NULL,
        SizeUnit NVARCHAR(20) NULL CONSTRAINT DF_ProductVariants_SizeUnit DEFAULT (N'سانتی‌متر'),
        ColorId INT NULL,
        Price BIGINT NOT NULL CONSTRAINT DF_ProductVariants_Price DEFAULT (0),
        DiscountPrice BIGINT NULL,
        StockQty INT NULL,
        InStock BIT NOT NULL CONSTRAINT DF_ProductVariants_InStock DEFAULT (1),
        ImagePath NVARCHAR(250) NULL,
        SortOrder INT NOT NULL CONSTRAINT DF_ProductVariants_SortOrder DEFAULT (0),
        IsActive BIT NOT NULL CONSTRAINT DF_ProductVariants_IsActive DEFAULT (1),
        SourceVariationKey NVARCHAR(300) NULL,
        UpdatedAt DATETIME NOT NULL CONSTRAINT DF_ProductVariants_UpdatedAt DEFAULT (GETDATE()),
        CONSTRAINT FK_ProductVariants_Products FOREIGN KEY (ProductId) REFERENCES dbo.Products(Id) ON DELETE CASCADE,
        CONSTRAINT FK_ProductVariants_FarbicTypes FOREIGN KEY (FarbicTypeId) REFERENCES dbo.FarbicTypes(Id),
        CONSTRAINT FK_ProductVariants_Colors FOREIGN KEY (ColorId) REFERENCES dbo.Colors(Id)
    );
    CREATE INDEX IX_ProductVariants_ProductId ON dbo.ProductVariants(ProductId);
    CREATE INDEX IX_ProductVariants_CompositeLabel ON dbo.ProductVariants(CompositeLabel);
END

IF OBJECT_ID('dbo.WishlistItems', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.WishlistItems (
        Id INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        UserMobile NVARCHAR(64) NOT NULL,
        ProductId INT NOT NULL,
        CreatedAt DATETIME NOT NULL CONSTRAINT DF_WishlistItems_CreatedAt DEFAULT (GETDATE()),
        CONSTRAINT FK_WishlistItems_Products FOREIGN KEY (ProductId) REFERENCES dbo.Products(Id) ON DELETE CASCADE,
        CONSTRAINT UQ_WishlistItems_UserProduct UNIQUE (UserMobile, ProductId)
    );
    CREATE INDEX IX_WishlistItems_UserMobile ON dbo.WishlistItems(UserMobile);
END
GO
PRINT N'--- AddThemeSettings_Up';
GO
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
GO
PRINT N'--- CatalogVariants_Up';
GO
-- UP: catalog phase 2 (docs/catalog-plan.md). Needs 20261231_AddVariantsWishlistGallerySort_Up.sql first.
-- Adds columns and tables and sells every fabric-priced product by variant, at today's price.
-- Additive and repeatable: a second run changes nothing. No old table, column or price is removed.
-- Back up first, and look at 20261231_CatalogVariants_Check.sql before running it on real data.
SET XACT_ABORT, QUOTED_IDENTIFIER, ANSI_NULLS ON;
GO
IF OBJECT_ID(N'dbo.ProductVariants', N'U') IS NULL
BEGIN
    RAISERROR(N'ProductVariants is missing: run 20261231_AddVariantsWishlistGallerySort_Up.sql first.', 16, 1);
    SET NOEXEC ON;
END
GO
BEGIN TRANSACTION;

IF COL_LENGTH('dbo.Products', 'ArchivedAt') IS NULL ALTER TABLE dbo.Products ADD ArchivedAt DATETIME NULL;
IF COL_LENGTH('dbo.Products', 'UpdatedAt') IS NULL ALTER TABLE dbo.Products ADD UpdatedAt DATETIME NULL;
IF COL_LENGTH('dbo.Products', 'SeoTitle') IS NULL ALTER TABLE dbo.Products ADD SeoTitle NVARCHAR(150) NULL;
IF COL_LENGTH('dbo.Products', 'SeoDescription') IS NULL ALTER TABLE dbo.Products ADD SeoDescription NVARCHAR(300) NULL;
IF COL_LENGTH('dbo.Products', 'WholesaleMinQty') IS NULL ALTER TABLE dbo.Products ADD WholesaleMinQty INT NULL;
IF COL_LENGTH('dbo.Products', 'PackQty') IS NULL ALTER TABLE dbo.Products ADD PackQty INT NULL;

IF COL_LENGTH('dbo.ProductVariants', 'LowStockThreshold') IS NULL ALTER TABLE dbo.ProductVariants ADD LowStockThreshold INT NULL;
IF COL_LENGTH('dbo.ProductVariants', 'ArchivedAt') IS NULL ALTER TABLE dbo.ProductVariants ADD ArchivedAt DATETIME NULL;
IF COL_LENGTH('dbo.ProductVariants', 'RowVersion') IS NULL ALTER TABLE dbo.ProductVariants ADD RowVersion ROWVERSION;

IF COL_LENGTH('dbo.Galleries', 'ColorId') IS NULL
    ALTER TABLE dbo.Galleries ADD ColorId INT NULL CONSTRAINT FK_Galleries_Colors REFERENCES dbo.Colors(Id);
IF COL_LENGTH('dbo.Galleries', 'AltText') IS NULL ALTER TABLE dbo.Galleries ADD AltText NVARCHAR(200) NULL;

IF COL_LENGTH('dbo.Colors', 'HexCode') IS NULL ALTER TABLE dbo.Colors ADD HexCode CHAR(7) NULL;
IF COL_LENGTH('dbo.Colors', 'SortOrder') IS NULL ALTER TABLE dbo.Colors ADD SortOrder INT NOT NULL CONSTRAINT DF_Colors_SortOrder DEFAULT (0);
IF COL_LENGTH('dbo.GroupProducts', 'SortOrder') IS NULL ALTER TABLE dbo.GroupProducts ADD SortOrder INT NOT NULL CONSTRAINT DF_GroupProducts_SortOrder DEFAULT (0);
IF COL_LENGTH('dbo.FarbicTypes', 'SortOrder') IS NULL ALTER TABLE dbo.FarbicTypes ADD SortOrder INT NOT NULL CONSTRAINT DF_FarbicTypes_SortOrder DEFAULT (0);

IF OBJECT_ID(N'dbo.CustomerGroups', N'U') IS NULL
    CREATE TABLE dbo.CustomerGroups (
        Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_CustomerGroups PRIMARY KEY,
        Title NVARCHAR(100) NOT NULL,
        RoleId INT NOT NULL CONSTRAINT UQ_CustomerGroups_RoleId UNIQUE CONSTRAINT FK_CustomerGroups_Roles REFERENCES dbo.Roles(Id),
        DefaultPercent DECIMAL(5,2) NOT NULL CONSTRAINT DF_CustomerGroups_Percent DEFAULT (0)
            CONSTRAINT CK_CustomerGroups_Percent CHECK (DefaultPercent >= 0 AND DefaultPercent < 100),
        MinOrderAmount BIGINT NULL,
        IsActive BIT NOT NULL CONSTRAINT DF_CustomerGroups_IsActive DEFAULT (1)
    );

-- One rule: one group, exactly one scope, and exactly one of a fixed price or a percentage.
IF OBJECT_ID(N'dbo.PriceRules', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.PriceRules (
        Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_PriceRules PRIMARY KEY,
        CustomerGroupId INT NOT NULL CONSTRAINT FK_PriceRules_CustomerGroups REFERENCES dbo.CustomerGroups(Id) ON DELETE CASCADE,
        VariantId INT NULL CONSTRAINT FK_PriceRules_ProductVariants REFERENCES dbo.ProductVariants(Id) ON DELETE CASCADE,
        -- No cascade here: SQL Server refuses a second path through ProductVariants.
        ProductId INT NULL CONSTRAINT FK_PriceRules_Products REFERENCES dbo.Products(Id),
        FarbicTypeId INT NULL CONSTRAINT FK_PriceRules_FarbicTypes REFERENCES dbo.FarbicTypes(Id),
        GroupProductId INT NULL CONSTRAINT FK_PriceRules_GroupProducts REFERENCES dbo.GroupProducts(Id),
        MinQty INT NOT NULL CONSTRAINT DF_PriceRules_MinQty DEFAULT (1),
        MinDistinctItems INT NOT NULL CONSTRAINT DF_PriceRules_MinDistinctItems DEFAULT (1),
        FixedPrice BIGINT NULL,
        PercentOff DECIMAL(5,2) NULL,
        IsActive BIT NOT NULL CONSTRAINT DF_PriceRules_IsActive DEFAULT (1),
        UpdatedAt DATETIME NOT NULL CONSTRAINT DF_PriceRules_UpdatedAt DEFAULT (GETDATE()),
        CONSTRAINT CK_PriceRules_OneScope CHECK (
            IIF(VariantId IS NULL, 0, 1) + IIF(ProductId IS NULL, 0, 1) + IIF(FarbicTypeId IS NULL, 0, 1) + IIF(GroupProductId IS NULL, 0, 1) = 1),
        CONSTRAINT CK_PriceRules_OneValue CHECK (
            (FixedPrice > 0 AND PercentOff IS NULL) OR (FixedPrice IS NULL AND PercentOff > 0 AND PercentOff < 100)),
        CONSTRAINT CK_PriceRules_Minimums CHECK (MinQty > 0 AND MinDistinctItems > 0)
    );
    CREATE INDEX IX_PriceRules_CustomerGroupId ON dbo.PriceRules(CustomerGroupId);
END

-- FactorDetailId has no foreign key: the history must survive a deleted order line.
IF OBJECT_ID(N'dbo.StockMovements', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.StockMovements (
        Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_StockMovements PRIMARY KEY,
        VariantId INT NOT NULL CONSTRAINT FK_StockMovements_ProductVariants REFERENCES dbo.ProductVariants(Id) ON DELETE CASCADE,
        Delta INT NOT NULL,
        QtyAfter INT NULL,
        Reason VARCHAR(20) NOT NULL,
        FactorDetailId INT NULL,
        Note NVARCHAR(300) NULL,
        CreatedBy NVARCHAR(64) NULL,
        CreatedAt DATETIME NOT NULL CONSTRAINT DF_StockMovements_CreatedAt DEFAULT (GETDATE())
    );
    CREATE INDEX IX_StockMovements_VariantId ON dbo.StockMovements(VariantId, CreatedAt);
END

-- The fewest pieces of one choice this group may order.
IF COL_LENGTH('dbo.CustomerGroups', 'MinLineQty') IS NULL
    ALTER TABLE dbo.CustomerGroups ADD MinLineQty INT NOT NULL CONSTRAINT DF_CustomerGroups_MinLineQty DEFAULT (1);

IF COL_LENGTH('dbo.FactorMains', 'CustomerGroupId') IS NULL
    ALTER TABLE dbo.FactorMains ADD CustomerGroupId INT NULL CONSTRAINT FK_FactorMains_CustomerGroups REFERENCES dbo.CustomerGroups(Id);

COMMIT;
GO
BEGIN TRANSACTION;

-- One line can be sold from the stock once, however often the bank calls back. Later returns and changes may repeat.
IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_StockMovements_Line' AND object_id = OBJECT_ID(N'dbo.StockMovements'))
    DROP INDEX UX_StockMovements_Line ON dbo.StockMovements;
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_StockMovements_Sale' AND object_id = OBJECT_ID(N'dbo.StockMovements'))
    CREATE UNIQUE INDEX UX_StockMovements_Sale ON dbo.StockMovements(FactorDetailId, VariantId) WHERE Reason = 'sale' AND FactorDetailId IS NOT NULL;
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_StockMovements_FactorDetailId' AND object_id = OBJECT_ID(N'dbo.StockMovements'))
    CREATE INDEX IX_StockMovements_FactorDetailId ON dbo.StockMovements(FactorDetailId);

IF EXISTS (SELECT 1 FROM dbo.ProductVariants WHERE Sku IS NOT NULL AND Sku <> N'' GROUP BY Sku HAVING COUNT(*) > 1)
    PRINT 'WARNING: some SKUs are used twice, so their unique index was not created. Fix them and run this file again.';
ELSE IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_ProductVariants_Sku' AND object_id = OBJECT_ID(N'dbo.ProductVariants'))
    CREATE UNIQUE INDEX UX_ProductVariants_Sku ON dbo.ProductVariants(Sku) WHERE Sku IS NOT NULL AND Sku <> N'';

-- Wholesale and partner start with the same prices, those MajorShops uses today. Only in the run that creates the groups,
-- so rules deleted in the panel do not come back. The shop never used a row's own Count for its price: the fewest
-- pieces are those of the group.
DECLARE @NewGroups INT;
INSERT dbo.CustomerGroups (Title, RoleId, MinLineQty)
SELECT CASE r.RoleName WHEN N'User2' THEN N'عمده' ELSE N'همکار (نماینده)' END, r.Id,
       ISNULL((SELECT TOP 1 IIF(m.[Count] > 0, m.[Count], 1) FROM dbo.MajorShops m ORDER BY m.Createdate DESC, m.Id DESC), 1)
FROM dbo.Roles r
WHERE r.RoleName IN (N'User2', N'User3') AND NOT EXISTS (SELECT 1 FROM dbo.CustomerGroups g WHERE g.RoleId = r.Id);
SET @NewGroups = @@ROWCOUNT;

IF @NewGroups > 0 AND NOT EXISTS (SELECT 1 FROM dbo.PriceRules)
    INSERT dbo.PriceRules (CustomerGroupId, FarbicTypeId, MinQty, MinDistinctItems, FixedPrice)
    SELECT g.Id, m.FarbicId, 1, IIF(m.MinSelectedProduct > 0, m.MinSelectedProduct, 1), m.PriceMajor
    FROM dbo.MajorShops m CROSS JOIN dbo.CustomerGroups g
    WHERE m.PriceMajor > 0
      -- The shop took the newest row whose number of designs was reached, so a row behind such a newer one is dead.
      AND NOT EXISTS (SELECT 1 FROM dbo.MajorShops n WHERE n.FarbicId = m.FarbicId
                      AND IIF(n.MinSelectedProduct > 0, n.MinSelectedProduct, 1) <= IIF(m.MinSelectedProduct > 0, m.MinSelectedProduct, 1)
                      AND (n.Createdate > m.Createdate OR (n.Createdate = m.Createdate AND n.Id > m.Id)));

-- Fabric × colour of every product that has no variant yet; a product without colours gets one row per fabric.
-- Sort order keeps today's first choice first. A hidden fabric keeps its variants off the shop by itself.
INSERT dbo.ProductVariants (ProductId, FarbicTypeId, FabricName, CompositeLabel, ColorId, Price, InStock, IsActive, SortOrder, SourceVariationKey, UpdatedAt)
SELECT f.ProductId, f.FarbicTypeId, t.tiltle, t.tiltle, c.ColorId, t.PriceMain, 1, 1,
       ROW_NUMBER() OVER (PARTITION BY f.ProductId ORDER BY f.FirstId, c.FirstId),
       CONCAT('legacy:', f.ProductId, ':', f.FarbicTypeId, ':', ISNULL(c.ColorId, 0)), GETDATE()
FROM (SELECT ProductId, FarbicTypeId, MIN(Id) AS FirstId FROM dbo.FarbicTypeProducts GROUP BY ProductId, FarbicTypeId) f
JOIN dbo.Products p ON p.Id = f.ProductId
JOIN dbo.FarbicTypes t ON t.Id = f.FarbicTypeId
LEFT JOIN (SELECT ProductId, ColorId, MIN(Id) AS FirstId FROM dbo.ColorsProducts GROUP BY ProductId, ColorId) c ON c.ProductId = f.ProductId
WHERE NOT EXISTS (SELECT 1 FROM dbo.ProductVariants v WHERE v.ProductId = f.ProductId);
PRINT CONCAT('Variants created from fabrics: ', @@ROWCOUNT);

COMMIT;
GO
SET NOEXEC OFF;
GO
