# Database.Seeder

Fills the four dev databases with a large, uneven data set so slow queries show up: about 10M manufacturer
vehicles, 2–3M stock rows and 4–5M transactions per agency shard, and 1M customers per shard. It's for local
testing only.

**It deletes every row in the four databases first** (the schema and Liquibase's history tables are kept). It
refuses to run against any server other than localhost unless `Seed:AllowNonLocalServer` is `true`.

## Before you run it

1. SQL Server is running and the schema is applied with Liquibase (see `../README.md`).
2. Optional, but faster and keeps the log small: put the dev databases in the SIMPLE recovery model.

```sql
ALTER DATABASE [SupaDupaIdentity] SET RECOVERY SIMPLE;
ALTER DATABASE [SupaDupaManufacturer] SET RECOVERY SIMPLE;
ALTER DATABASE [SupaDupaAgencyShard1] SET RECOVERY SIMPLE;
ALTER DATABASE [SupaDupaAgencyShard2] SET RECOVERY SIMPLE;
```

Plan for about 10–15 GB of data and indexes at full scale, plus room for the log and tempdb.

## Run

In Visual Studio: set **Database.Seeder** (solution folder `src/Database`) as the startup project and pick a
launch profile: **Seed (full)**, **Seed (1% scale, quick check)** or **Wipe only**. Type `yes` in the console
window to confirm.

From the repository root:

```powershell
dotnet run --project src/Database/Seeder -- --scale 0.01    # quick check, a few seconds
dotnet run --project src/Database/Seeder                    # full data set, roughly 5 minutes
dotnet run --project src/Database/Seeder -- --wipe-only     # empty the databases
```

| Option | Meaning |
|--------|---------|
| `--yes` | Don't ask before wiping |
| `--scale 0.1` | Multiply every count (`Seed:Scale`) |
| `--seed 7` | A different but repeatable data set (`Seed:RandomSeed`) |
| `--Seed:Vehicles 2000000` | Override any setting in `appsettings.json` the same way |

Put machine-specific settings (another server, other counts) in `appsettings.Local.json` next to `appsettings.json`.
It overrides it and isn't needed by anyone else.

## Signing in

Every manufacturer and agency gets an account, all with the password in `Seed:AccountPassword`:

- `manufacturer-001` is the largest manufacturer (40% of all vehicles); `manufacturer-002`, `-003`, ... get smaller.
- `agency-s1-0001` and `agency-s2-0001` are the largest agency on each shard (40% of that shard's rows).
  The highest numbers are the smallest agencies. Compare query plans for both kinds: a plan cached for a small
  agency and reused for a large one is a typical slowdown.

## What the data looks like

| Database | Table | Rows (full scale) | Notes |
|----------|-------|-------------------|-------|
| Identity | Accounts | ~1.2k | One per tenant |
| Manufacturer | Manufacturers / VehicleModels / VehicleVariants | 200 / 5k / 50k | Bigger manufacturers have more models |
| | Vehicles | 10M | 50% sold; 30% of variants sold out, so they drop out of the catalog; 2% of unsold ones soft-deleted |
| | BuyRequests / BuyRequestItems | ~1M / 5M | All accepted, 1–9 vehicles each, mostly one variant per request |
| Each agency shard | Agencies | ~500 | The shard is picked by the same hash ring as the Agency API |
| | VehicleModels / Variants / Vehicles | copies | Only what that shard's agencies bought, same ids and VINs |
| | Customers | 1M | Names, emails and phones from 9 Bogus locales; 30% without email, 10% without phone, 2% soft-deleted |
| | ImportedVehicles | ~2.5M | One per vehicle bought; ~55% sold on to a customer |
| | VehicleTransactions | ~4M | One Import per stock row and one Sale per resale |

- **Dates:** spread over 5 years (`Seed:YearsOfHistory`), denser toward today. Ids grow with dates, like rows
  inserted by the APIs. A vehicle's sale, buy request and import share one moment, and a customer always exists
  before their purchase.
- **VINs:** realistic and unique: manufacturer code (3 characters), variant code (5), check digit, model year,
  serial. All of a manufacturer's VINs share their first 3 characters, so a search can match millions of rows or none.

## How it works

1. **Checks.** Each database must be on localhost, reachable, and have the Liquibase tables.
2. **Wipe.** For each database, in one transaction: drop the foreign keys, truncate every table (which also
   resets IDENTITY), re-create the same foreign keys.
3. **Plan in memory** (`Generation/SeedPlanner.cs`). Bogus supplies the text: company names, countries,
   addresses, model names and, later, customers. Plain seeded loops plan the large tables as arrays: which
   variant each vehicle is, who bought it, and which buy request it's in. A fixed random seed makes every run
   produce the same data.
4. **Load** (`Writers/*`). Nonclustered indexes are disabled, then rows stream into `SqlBulkCopy` with a table
   lock in batches of 100k. The four databases load in parallel.
5. **Finish** (`Sql/DatabaseMaintenance.cs`):
   - rebuild every index, which also refreshes its statistics
   - re-validate the foreign keys, because bulk copy skips the checks and the optimizer would otherwise treat
     them as untrusted
   - move each IDENTITY past the seeded ids, so the APIs can keep inserting

If a run fails part-way, run it again: it starts with the wipe.

## When the schema changes

The writers name their columns explicitly. When a Liquibase changeset adds a NOT NULL column without a
default, add it to the matching writer under `Writers/`.
