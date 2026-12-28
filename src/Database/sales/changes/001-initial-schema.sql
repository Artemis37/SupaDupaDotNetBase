--liquibase formatted sql

-- OrderStatus is stored as int: Pending=0, Completed=1, Failed=2.

--changeset supadupa:sales-001-orders
--comment: One sale of a stock vehicle. ImportedVehicleId and CustomerId belong to the Agency service, PaymentId to Payment.
CREATE TABLE [Orders] (
    [Id] int NOT NULL IDENTITY,
    [AgencyId] uniqueidentifier NOT NULL,
    [ImportedVehicleId] int NOT NULL,
    [CustomerId] int NOT NULL,
    [Amount] decimal(18,2) NOT NULL,
    [Status] int NOT NULL,
    [PaymentId] int NULL,
    [FailureReason] nvarchar(1000) NULL,
    [CreatedAt] datetime2 NOT NULL,
    [CompletedAt] datetime2 NULL,
    CONSTRAINT [PK_Orders] PRIMARY KEY ([Id])
);
CREATE INDEX [IX_Orders_AgencyId] ON [Orders] ([AgencyId]);
--rollback DROP TABLE [Orders];
