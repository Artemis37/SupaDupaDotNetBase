--liquibase formatted sql

-- Baseline schema. Each changeset is skipped (MARK_RAN) when its table already exists, so databases
-- created earlier by the EF Core migrations are adopted as they are.
-- Enums are stored as int: VehicleType (Motorcycle=0, Car=1), VehicleStatus (Available=0, Sold=1),
-- BuyRequestStatus (Pending=0, Accepted=1, Rejected=2).

--changeset supadupa:manufacturer-001-manufacturers
--preconditions onFail:MARK_RAN
--precondition-sql-check expectedResult:0 SELECT COUNT(*) FROM sys.tables WHERE name = 'Manufacturers'
--comment: Manufacturer profiles. Id is the tenant id of the manufacturer account.
CREATE TABLE [Manufacturers] (
    [Id] uniqueidentifier NOT NULL,
    [Name] nvarchar(200) NOT NULL,
    [Country] nvarchar(100) NULL,
    [CreatedBy] int NULL,
    [CreatedAt] datetime2 NULL,
    [UpdatedBy] int NULL,
    [UpdatedAt] datetime2 NULL,
    [IsDeleted] bit NOT NULL,
    CONSTRAINT [PK_Manufacturers] PRIMARY KEY ([Id])
);
--rollback DROP TABLE [Manufacturers];

--changeset supadupa:manufacturer-001-buy-requests
--preconditions onFail:MARK_RAN
--precondition-sql-check expectedResult:0 SELECT COUNT(*) FROM sys.tables WHERE name = 'BuyRequests'
--comment: Purchase requests sent by agencies.
CREATE TABLE [BuyRequests] (
    [Id] int NOT NULL IDENTITY,
    [ManufacturerId] uniqueidentifier NOT NULL,
    [AgencyId] uniqueidentifier NOT NULL,
    [Status] int NOT NULL,
    [TotalAmount] decimal(18,2) NOT NULL,
    [RequestedAt] datetime2 NOT NULL,
    [DecidedAt] datetime2 NULL,
    [CreatedBy] int NULL,
    [CreatedAt] datetime2 NULL,
    [UpdatedBy] int NULL,
    [UpdatedAt] datetime2 NULL,
    [IsDeleted] bit NOT NULL,
    CONSTRAINT [PK_BuyRequests] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_BuyRequests_Manufacturers_ManufacturerId] FOREIGN KEY ([ManufacturerId]) REFERENCES [Manufacturers] ([Id]) ON DELETE NO ACTION
);
CREATE INDEX [IX_BuyRequests_AgencyId] ON [BuyRequests] ([AgencyId]);
CREATE INDEX [IX_BuyRequests_ManufacturerId] ON [BuyRequests] ([ManufacturerId]);
--rollback DROP TABLE [BuyRequests];

--changeset supadupa:manufacturer-001-vehicle-models
--preconditions onFail:MARK_RAN
--precondition-sql-check expectedResult:0 SELECT COUNT(*) FROM sys.tables WHERE name = 'VehicleModels'
CREATE TABLE [VehicleModels] (
    [Id] int NOT NULL IDENTITY,
    [ManufacturerId] uniqueidentifier NOT NULL,
    [Name] nvarchar(100) NOT NULL,
    [Type] int NOT NULL,
    [CreatedBy] int NULL,
    [CreatedAt] datetime2 NULL,
    [UpdatedBy] int NULL,
    [UpdatedAt] datetime2 NULL,
    [IsDeleted] bit NOT NULL,
    CONSTRAINT [PK_VehicleModels] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_VehicleModels_Manufacturers_ManufacturerId] FOREIGN KEY ([ManufacturerId]) REFERENCES [Manufacturers] ([Id]) ON DELETE NO ACTION
);
CREATE INDEX [IX_VehicleModels_ManufacturerId_Name] ON [VehicleModels] ([ManufacturerId], [Name]);
--rollback DROP TABLE [VehicleModels];

--changeset supadupa:manufacturer-001-vehicle-variants
--preconditions onFail:MARK_RAN
--precondition-sql-check expectedResult:0 SELECT COUNT(*) FROM sys.tables WHERE name = 'VehicleVariants'
CREATE TABLE [VehicleVariants] (
    [Id] int NOT NULL IDENTITY,
    [ModelId] int NOT NULL,
    [ManufacturerId] uniqueidentifier NOT NULL,
    [Name] nvarchar(100) NOT NULL,
    [Price] decimal(18,2) NOT NULL,
    [CreatedBy] int NULL,
    [CreatedAt] datetime2 NULL,
    [UpdatedBy] int NULL,
    [UpdatedAt] datetime2 NULL,
    [IsDeleted] bit NOT NULL,
    CONSTRAINT [PK_VehicleVariants] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_VehicleVariants_VehicleModels_ModelId] FOREIGN KEY ([ModelId]) REFERENCES [VehicleModels] ([Id]) ON DELETE NO ACTION
);
CREATE INDEX [IX_VehicleVariants_ManufacturerId] ON [VehicleVariants] ([ManufacturerId]);
CREATE INDEX [IX_VehicleVariants_ModelId] ON [VehicleVariants] ([ModelId]);
--rollback DROP TABLE [VehicleVariants];

--changeset supadupa:manufacturer-001-vehicles
--preconditions onFail:MARK_RAN
--precondition-sql-check expectedResult:0 SELECT COUNT(*) FROM sys.tables WHERE name = 'Vehicles'
--comment: Individual units. ConcurrencyStamp is the optimistic concurrency token.
CREATE TABLE [Vehicles] (
    [Id] int NOT NULL IDENTITY,
    [VariantId] int NOT NULL,
    [ManufacturerId] uniqueidentifier NOT NULL,
    [Vin] nvarchar(17) NOT NULL,
    [Color] nvarchar(50) NOT NULL,
    [Status] int NOT NULL,
    [SoldToAgencyId] uniqueidentifier NULL,
    [SoldAt] datetime2 NULL,
    [ConcurrencyStamp] uniqueidentifier NOT NULL,
    [CreatedBy] int NULL,
    [CreatedAt] datetime2 NULL,
    [UpdatedBy] int NULL,
    [UpdatedAt] datetime2 NULL,
    [IsDeleted] bit NOT NULL,
    CONSTRAINT [PK_Vehicles] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_Vehicles_VehicleVariants_VariantId] FOREIGN KEY ([VariantId]) REFERENCES [VehicleVariants] ([Id]) ON DELETE NO ACTION
);
CREATE INDEX [IX_Vehicles_ManufacturerId] ON [Vehicles] ([ManufacturerId]);
CREATE INDEX [IX_Vehicles_VariantId_Status] ON [Vehicles] ([VariantId], [Status]);
CREATE UNIQUE INDEX [IX_Vehicles_Vin] ON [Vehicles] ([Vin]);
--rollback DROP TABLE [Vehicles];

--changeset supadupa:manufacturer-001-buy-request-items
--preconditions onFail:MARK_RAN
--precondition-sql-check expectedResult:0 SELECT COUNT(*) FROM sys.tables WHERE name = 'BuyRequestItems'
--comment: Vehicles in a buy request. A vehicle can be sold once (unique VehicleId).
CREATE TABLE [BuyRequestItems] (
    [Id] int NOT NULL IDENTITY,
    [BuyRequestId] int NOT NULL,
    [VehicleId] int NOT NULL,
    [UnitPrice] decimal(18,2) NOT NULL,
    CONSTRAINT [PK_BuyRequestItems] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_BuyRequestItems_BuyRequests_BuyRequestId] FOREIGN KEY ([BuyRequestId]) REFERENCES [BuyRequests] ([Id]) ON DELETE CASCADE,
    CONSTRAINT [FK_BuyRequestItems_Vehicles_VehicleId] FOREIGN KEY ([VehicleId]) REFERENCES [Vehicles] ([Id]) ON DELETE NO ACTION
);
CREATE INDEX [IX_BuyRequestItems_BuyRequestId] ON [BuyRequestItems] ([BuyRequestId]);
CREATE UNIQUE INDEX [IX_BuyRequestItems_VehicleId] ON [BuyRequestItems] ([VehicleId]);
--rollback DROP TABLE [BuyRequestItems];

--changeset supadupa:manufacturer-001-drop-ef-history
--comment: The schema is no longer managed by EF Core migrations.
DROP TABLE IF EXISTS [__EFMigrationsHistory];
--rollback empty
