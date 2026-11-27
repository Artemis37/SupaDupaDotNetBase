--liquibase formatted sql

-- Baseline schema. Each changeset is skipped (MARK_RAN) when its table already exists, so databases
-- created earlier by the EF Core migrations are adopted as they are.

--changeset supadupa:identity-001-accounts
--preconditions onFail:MARK_RAN
--precondition-sql-check expectedResult:0 SELECT COUNT(*) FROM sys.tables WHERE name = 'Accounts'
--comment: Login accounts. TenantId is the manufacturer/agency id carried in the JWT.
CREATE TABLE [Accounts] (
    [Id] int NOT NULL IDENTITY,
    [TenantId] uniqueidentifier NOT NULL,
    [Username] nvarchar(255) NOT NULL,
    [PasswordHash] nvarchar(500) NOT NULL,
    [Role] nvarchar(32) NOT NULL,
    [CreatedAt] datetime2 NOT NULL,
    [UpdatedAt] datetime2 NULL,
    CONSTRAINT [PK_Accounts] PRIMARY KEY ([Id])
);
CREATE UNIQUE INDEX [IX_Accounts_TenantId] ON [Accounts] ([TenantId]);
CREATE UNIQUE INDEX [IX_Accounts_Username] ON [Accounts] ([Username]);
--rollback DROP TABLE [Accounts];

--changeset supadupa:identity-001-drop-ef-history
--comment: The schema is no longer managed by EF Core migrations.
DROP TABLE IF EXISTS [__EFMigrationsHistory];
--rollback empty
