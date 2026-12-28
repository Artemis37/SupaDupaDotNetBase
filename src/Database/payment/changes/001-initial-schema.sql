--liquibase formatted sql

-- PaymentStatus is stored as int: Charged=0, Declined=1.

--changeset supadupa:payment-001-payments
--comment: One charge attempt for an order of the Sales service.
CREATE TABLE [Payments] (
    [Id] int NOT NULL IDENTITY,
    [AgencyId] uniqueidentifier NOT NULL,
    [OrderId] int NOT NULL,
    [Amount] decimal(18,2) NOT NULL,
    [Status] int NOT NULL,
    [CreatedAt] datetime2 NOT NULL,
    CONSTRAINT [PK_Payments] PRIMARY KEY ([Id])
);
CREATE INDEX [IX_Payments_AgencyId] ON [Payments] ([AgencyId]);
--rollback DROP TABLE [Payments];
