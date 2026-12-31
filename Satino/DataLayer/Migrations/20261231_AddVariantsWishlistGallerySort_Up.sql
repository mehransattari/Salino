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
