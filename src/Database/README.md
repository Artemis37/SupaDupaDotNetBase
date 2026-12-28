# Database (Liquibase)

Assumes Liquibase 5 is installed. Liquibase 5 doesn't ship database drivers, so install the SQL Server one once,
from a PowerShell run as Administrator (it writes to the Liquibase install folder):

```powershell
liquibase lpm add mssql --global
```

Each database has a settings file here with its server, username, password and changelog:

| Settings file | Database | Changelog |
|---------------|----------|-----------|
| `identity.properties` | `SupaDupaIdentity` | `identity/changelog.yaml` |
| `manufacturer.properties` | `SupaDupaManufacturer` | `manufacturer/changelog.yaml` |
| `agency-shard1.properties` | `SupaDupaAgencyShard1` | `agency/changelog.yaml` |
| `agency-shard2.properties` | `SupaDupaAgencyShard2` | `agency/changelog.yaml` |
| `sync.properties` | `SupaDupaSync` | `sync/changelog.yaml` |
| `sales.properties` | `SupaDupaSales` | `sales/changelog.yaml` |
| `payment.properties` | `SupaDupaPayment` | `payment/changelog.yaml` |

Identity and Manufacturer are on `localhost:1434` (`sql-manufacturer`), the others on `localhost:1435` (`sql-agency`), as
`sa` / `Password@1`, like `appsettings.Development.json` and the compose files in `docker/`.
Edit them for another server. Don't commit real passwords.

## First time

From the repository root, start the two SQL Server instances, then create the databases and apply the schema. The script
skips what already exists, so run it again after pulling new changesets. Add `-Stack manufacturer` or `-Stack agency` to set
up only one of them.

```powershell
docker compose -f docker/manufacturer/docker-compose.yml up -d sql-manufacturer
docker compose -f docker/agency/docker-compose.yml up -d sql-agency
.\src\Database\setup-databases.ps1
```

## Apply the schema to one database

From this folder (`src/Database`):

```powershell
liquibase --defaults-file=identity.properties update
liquibase --defaults-file=manufacturer.properties update
liquibase --defaults-file=agency-shard1.properties update
liquibase --defaults-file=agency-shard2.properties update
liquibase --defaults-file=sync.properties update
liquibase --defaults-file=sales.properties update
liquibase --defaults-file=payment.properties update
```

## Test data

`Seeder/` is a console app (`Database.Seeder` in the solution) that wipes the Identity, Manufacturer and Agency databases and fills them with
millions of skewed rows for query performance testing. See `Seeder/README.md`.

## Other commands

```powershell
liquibase --defaults-file=identity.properties status --verbose          # what's pending
liquibase --defaults-file=identity.properties update-sql                # SQL update would run, without running it
liquibase --defaults-file=identity.properties history                   # what's applied
liquibase --defaults-file=identity.properties rollback-count --count=1  # undo the last changeset
```

## Tag and roll back

Rollback undoes applied changesets, newest first, and removes them from `DATABASECHANGELOG`. Run it for each database
(every shard for Agency). Each rollback command has a `-sql` version that prints the SQL without running it: preview
with that first.

```powershell
liquibase --defaults-file=identity.properties tag --tag=before-release-12             # mark the current state, before an update
liquibase --defaults-file=identity.properties rollback-sql --tag=before-release-12    # preview: SQL to get back to the tag
liquibase --defaults-file=identity.properties rollback --tag=before-release-12        # undo everything applied after the tag
liquibase --defaults-file=identity.properties rollback-count-sql --count=1            # preview: SQL to undo the last changeset
liquibase --defaults-file=identity.properties rollback-count --count=1                # undo the last N changesets
liquibase --defaults-file=identity.properties rollback-to-date --date=2026-11-30T09:00:00  # undo everything applied after that time
```

- Tag before every deployment, so a failed one can be undone with `rollback --tag`.
- After a rollback, remove the changeset file and its `include` from `changelog.yaml`, or the next `update` applies it
  again.
- Liquibase writes the undo itself for most YAML changes (`addColumn`, `createTable`, `createIndex`,
  `addForeignKeyConstraint`, ...). Changes it can't reverse (`dropColumn`, `dropTable`, `modifyDataType`, `sql`) need a
  `rollback:` block, and SQL changesets need a `--rollback` line, or the rollback fails. Rolling back a drop doesn't bring
  the data back.
- Only the newest changesets can be undone: rolling back a single changeset from the middle of the history needs the
  paid edition.
- Once a change has been in production for a while, prefer a new changeset that reverses it over a rollback.

## Changing the schema

1. Add a new file, e.g. `agency/changes/002-add-vin-to-transactions.sql`, with `--changeset author:id` blocks and
   `--rollback` statements. Include it at the end of that database's `changelog.yaml`. Never edit an applied changeset.
2. Make the same change to the EF Core model (entity + `OnModelCreating`). The services map with it, and the integration
   tests build their SQLite schema from it.
3. Run `update` for that database (every shard for Agency).

## Adding an Agency shard

Copy `agency-shard2.properties`, change `databaseName`, create the database and run `update`. Also add the shard to
`Sharding:Shards` in the Agency API settings.

Always run from this folder: Liquibase records each changeset with its changelog path (`agency/changelog.yaml`), and a
different path makes it treat applied changesets as new.
