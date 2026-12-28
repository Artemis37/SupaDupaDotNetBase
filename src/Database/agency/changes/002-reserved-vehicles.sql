--liquibase formatted sql

-- ImportedVehicles.Status gets the value Reserved=2.

--changeset supadupa:agency-002-reserved-by-order
--comment: The order (Sales service) a Reserved vehicle is held for.
ALTER TABLE [ImportedVehicles] ADD [ReservedByOrderId] int NULL;
--rollback ALTER TABLE [ImportedVehicles] DROP COLUMN [ReservedByOrderId];
