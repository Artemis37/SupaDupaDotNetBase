--liquibase formatted sql

-- Baseline schema, applied to every agency shard. Each changeset is skipped (MARK_RAN) when its table
-- already exists, so databases created earlier by the EF Core migrations are adopted as they are.
-- Enums are stored as int: VehicleType (Motorcycle=0, Car=1), ImportedVehicleStatus (InStock=0, Sold=1),
-- TransactionType (Import=0, Sale=1).

--changeset supadupa:agency-001-agencies
--preconditions onFail:MARK_RAN
--precondition-sql-check expectedResult:0 SELECT COUNT(*) FROM sys.tables WHERE name = 'Agencies'
--comment: Agency profiles. Id is the tenant id of the agency account (and the shard key).
CREATE TABLE [Agencies] (
    [Id] uniqueidentifier NOT NULL,
    [Name] nvarchar(200) NOT NULL,
    [Address] nvarchar(300) NULL,
    [CreatedBy] int NULL,
    [CreatedAt] datetime2 NULL,
    [UpdatedBy] int NULL,
    [UpdatedAt] datetime2 NULL,
    [IsDeleted] bit NOT NULL,
    CONSTRAINT [PK_Agencies] PRIMARY KEY ([Id])
);
--rollback DROP TABLE [Agencies];

--changeset supadupa:agency-001-vehicle-models
--preconditions onFail:MARK_RAN
--precondition-sql-check expectedResult:0 SELECT COUNT(*) FROM sys.tables WHERE name = 'VehicleModels'
--comment: Local copy of Manufacturer models (same ids), so the agency keeps working while Manufacturer is down.
CREATE TABLE [VehicleModels] (
    [Id] int NOT NULL,
    [ManufacturerId] uniqueidentifier NOT NULL,
    [ManufacturerName] nvarchar(200) NOT NULL,
    [Name] nvarchar(100) NOT NULL,
    [Type] int NOT NULL,
    [SyncedAt] datetime2 NOT NULL,
    CONSTRAINT [PK_VehicleModels] PRIMARY KEY ([Id])
);
--rollback DROP TABLE [VehicleModels];

--changeset supadupa:agency-001-customers
--preconditions onFail:MARK_RAN
--precondition-sql-check expectedResult:0 SELECT COUNT(*) FROM sys.tables WHERE name = 'Customers'
CREATE TABLE [Customers] (
    [Id] int NOT NULL IDENTITY,
    [AgencyId] uniqueidentifier NOT NULL,
    [FullName] nvarchar(200) NOT NULL,
    [Email] nvarchar(254) NULL,
    [PhoneNumber] nvarchar(30) NULL,
    [CreatedBy] int NULL,
    [CreatedAt] datetime2 NULL,
    [UpdatedBy] int NULL,
    [UpdatedAt] datetime2 NULL,
    [IsDeleted] bit NOT NULL,
    CONSTRAINT [PK_Customers] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_Customers_Agencies_AgencyId] FOREIGN KEY ([AgencyId]) REFERENCES [Agencies] ([Id]) ON DELETE NO ACTION
);
CREATE INDEX [IX_Customers_AgencyId] ON [Customers] ([AgencyId]);
--rollback DROP TABLE [Customers];

--changeset supadupa:agency-001-vehicle-variants
--preconditions onFail:MARK_RAN
--precondition-sql-check expectedResult:0 SELECT COUNT(*) FROM sys.tables WHERE name = 'VehicleVariants'
--comment: Local copy of Manufacturer variants (same ids).
CREATE TABLE [VehicleVariants] (
    [Id] int NOT NULL,
    [ModelId] int NOT NULL,
    [Name] nvarchar(100) NOT NULL,
    [ManufacturerPrice] decimal(18,2) NOT NULL,
    [SyncedAt] datetime2 NOT NULL,
    CONSTRAINT [PK_VehicleVariants] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_VehicleVariants_VehicleModels_ModelId] FOREIGN KEY ([ModelId]) REFERENCES [VehicleModels] ([Id]) ON DELETE NO ACTION
);
CREATE INDEX [IX_VehicleVariants_ModelId] ON [VehicleVariants] ([ModelId]);
--rollback DROP TABLE [VehicleVariants];

--changeset supadupa:agency-001-vehicles
--preconditions onFail:MARK_RAN
--precondition-sql-check expectedResult:0 SELECT COUNT(*) FROM sys.tables WHERE name = 'Vehicles'
--comment: Local copy of the Manufacturer vehicles this agency bought (same ids).
CREATE TABLE [Vehicles] (
    [Id] int NOT NULL,
    [VariantId] int NOT NULL,
    [Vin] nvarchar(17) NOT NULL,
    [Color] nvarchar(50) NOT NULL,
    [SyncedAt] datetime2 NOT NULL,
    CONSTRAINT [PK_Vehicles] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_Vehicles_VehicleVariants_VariantId] FOREIGN KEY ([VariantId]) REFERENCES [VehicleVariants] ([Id]) ON DELETE NO ACTION
);
CREATE INDEX [IX_Vehicles_VariantId] ON [Vehicles] ([VariantId]);
CREATE UNIQUE INDEX [IX_Vehicles_Vin] ON [Vehicles] ([Vin]);
--rollback DROP TABLE [Vehicles];

--changeset supadupa:agency-001-imported-vehicles
--preconditions onFail:MARK_RAN
--precondition-sql-check expectedResult:0 SELECT COUNT(*) FROM sys.tables WHERE name = 'ImportedVehicles'
--comment: The agency's stock. ConcurrencyStamp is the optimistic concurrency token.
CREATE TABLE [ImportedVehicles] (
    [Id] int NOT NULL IDENTITY,
    [AgencyId] uniqueidentifier NOT NULL,
    [VehicleId] int NOT NULL,
    [BuyRequestId] int NOT NULL,
    [PurchasePrice] decimal(18,2) NOT NULL,
    [SalePrice] decimal(18,2) NULL,
    [Status] int NOT NULL,
    [ImportedAt] datetime2 NOT NULL,
    [SoldAt] datetime2 NULL,
    [CustomerId] int NULL,
    [ConcurrencyStamp] uniqueidentifier NOT NULL,
    [CreatedBy] int NULL,
    [CreatedAt] datetime2 NULL,
    [UpdatedBy] int NULL,
    [UpdatedAt] datetime2 NULL,
    [IsDeleted] bit NOT NULL,
    CONSTRAINT [PK_ImportedVehicles] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_ImportedVehicles_Agencies_AgencyId] FOREIGN KEY ([AgencyId]) REFERENCES [Agencies] ([Id]) ON DELETE NO ACTION,
    CONSTRAINT [FK_ImportedVehicles_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([Id]) ON DELETE NO ACTION,
    CONSTRAINT [FK_ImportedVehicles_Vehicles_VehicleId] FOREIGN KEY ([VehicleId]) REFERENCES [Vehicles] ([Id]) ON DELETE NO ACTION
);
CREATE INDEX [IX_ImportedVehicles_AgencyId_Status] ON [ImportedVehicles] ([AgencyId], [Status]);
CREATE INDEX [IX_ImportedVehicles_CustomerId] ON [ImportedVehicles] ([CustomerId]);
CREATE UNIQUE INDEX [IX_ImportedVehicles_VehicleId] ON [ImportedVehicles] ([VehicleId]);
--rollback DROP TABLE [ImportedVehicles];

--changeset supadupa:agency-001-vehicle-transactions
--preconditions onFail:MARK_RAN
--precondition-sql-check expectedResult:0 SELECT COUNT(*) FROM sys.tables WHERE name = 'VehicleTransactions'
--comment: One row per import and per sale of a stock vehicle.
CREATE TABLE [VehicleTransactions] (
    [Id] int NOT NULL IDENTITY,
    [AgencyId] uniqueidentifier NOT NULL,
    [ImportedVehicleId] int NOT NULL,
    [Type] int NOT NULL,
    [Amount] decimal(18,2) NOT NULL,
    [OccurredAt] datetime2 NOT NULL,
    [BuyRequestId] int NULL,
    [CustomerId] int NULL,
    [CreatedBy] int NULL,
    [CreatedAt] datetime2 NULL,
    [UpdatedBy] int NULL,
    [UpdatedAt] datetime2 NULL,
    [IsDeleted] bit NOT NULL,
    CONSTRAINT [PK_VehicleTransactions] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_VehicleTransactions_Agencies_AgencyId] FOREIGN KEY ([AgencyId]) REFERENCES [Agencies] ([Id]) ON DELETE NO ACTION,
    CONSTRAINT [FK_VehicleTransactions_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([Id]) ON DELETE NO ACTION,
    CONSTRAINT [FK_VehicleTransactions_ImportedVehicles_ImportedVehicleId] FOREIGN KEY ([ImportedVehicleId]) REFERENCES [ImportedVehicles] ([Id]) ON DELETE NO ACTION
);
CREATE INDEX [IX_VehicleTransactions_AgencyId_OccurredAt] ON [VehicleTransactions] ([AgencyId], [OccurredAt]);
CREATE INDEX [IX_VehicleTransactions_CustomerId] ON [VehicleTransactions] ([CustomerId]);
CREATE INDEX [IX_VehicleTransactions_ImportedVehicleId] ON [VehicleTransactions] ([ImportedVehicleId]);
--rollback DROP TABLE [VehicleTransactions];

--changeset supadupa:agency-001-drop-ef-history
--comment: The schema is no longer managed by EF Core migrations.
DROP TABLE IF EXISTS [__EFMigrationsHistory];
--rollback empty
