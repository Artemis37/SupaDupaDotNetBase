--liquibase formatted sql

-- Enums are stored as int: VehicleStatus (Available=0, Sold=1), SyncTrigger (Manual=0, Schedule=1),
-- SyncRunStatus (Running=0, Succeeded=1, Failed=2, Stopped=3).

--changeset supadupa:sync-001-synced-vehicles
--comment: Copy of every Manufacturer vehicle (same ids), written by the sync.
CREATE TABLE [SyncedVehicles] (
    [Id] int NOT NULL,
    [ManufacturerId] uniqueidentifier NOT NULL,
    [ManufacturerName] nvarchar(200) NOT NULL,
    [ModelName] nvarchar(100) NOT NULL,
    [VariantId] int NOT NULL,
    [VariantName] nvarchar(100) NOT NULL,
    [Price] decimal(18,2) NOT NULL,
    [Vin] nvarchar(17) NOT NULL,
    [Color] nvarchar(50) NOT NULL,
    [Status] int NOT NULL,
    [SyncedAt] datetime2 NOT NULL,
    CONSTRAINT [PK_SyncedVehicles] PRIMARY KEY ([Id])
);
--rollback DROP TABLE [SyncedVehicles];

--changeset supadupa:sync-001-sync-runs
--comment: One row per sync, started by hand or by the schedule.
CREATE TABLE [SyncRuns] (
    [Id] int NOT NULL IDENTITY,
    [Trigger] int NOT NULL,
    [Status] int NOT NULL,
    [StartedAt] datetime2 NOT NULL,
    [FinishedAt] datetime2 NULL,
    [VehiclesRead] int NOT NULL,
    [Error] nvarchar(1000) NULL,
    CONSTRAINT [PK_SyncRuns] PRIMARY KEY ([Id])
);
--rollback DROP TABLE [SyncRuns];
