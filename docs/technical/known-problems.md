# Known problems

The Sync, Sales and Payment services, and the editing and deleting in Manufacturer and Agency, are the simplest version that works. No resilience or consistency pattern is applied yet. These are the problems that leaves, to fix one at a time.

Problems 1-5, 7, 8, 10, 13-16 and 19 were seen on the running Docker stack on 2026-12-25, problems 24 and 25 in load tests on
2026-12-28, problems 26, 28 and 30 on the services in memory on 2026-12-30, and problem 33 on a separate copy of the services on
2026-12-30. The others follow from reading the code.
Problems 1 and 2 also have a test (category `KnownProblem` in `tests/IntegrationTests`) that must change once they are fixed.

"Manufacturer", "Agency" and "Lab" below are the areas of the [test UI](../../src/Frontend/README.md). In the Lab, payments are set under **Sync and payments**. Sell under
**Sale across services**, which shows what Sales and Payment each recorded, or in Agency under **Inventory**.

To stop a service, name its stack: `docker compose -f docker/agency/docker-compose.yml stop agency`. Identity, Manufacturer and
`sql-manufacturer` are in `docker/manufacturer`, everything else is in `docker/agency`.

## Sale (Sales → Agency → Payment → Agency)

| # | Problem | How to see it |
|---|---------|---------------|
| 1 | The customer is charged but the order fails, because Payment answered too late. | Lab: set payments to "Charge, then never answer in time", then sell in the Lab |
| 2 | A failed sale leaves the vehicle reserved for good. Nothing releases it. | Lab: set payments to "Decline", then sell. Agency, Inventory shows the vehicle as reserved |
| 3 | The customer is charged but the vehicle is never marked sold, because Agency failed on the last step | Lab: set payments to "Approve after 5 seconds", sell, and stop `agency` within those 5 seconds |
| 4 | An order stays Pending forever if Sales stops in the middle of a sale | Same, but stop `sales` |
| 5 | Sending the same payment twice charges twice | `POST /api/payments` twice with the same `orderId` |
| 6 | Slow payments keep requests open in Sales, so one slow service slows its callers | Lab: set payments to "Approve after 5 seconds", then many sales at once |
| 7 | The customer is checked only in the last step, after the charge | `POST /api/orders` with a `customerId` that doesn't exist. The screens only offer existing customers |
| 26 | A customer who is deleted during a sale is charged, and then the order fails. The vehicle stays reserved. | Lab: set payments to "Approve after 5 seconds". Sell to a customer without purchases, and delete that customer in Agency, Customers within those 5 seconds (use a second tab, with the same account in Agency) |

## Sync (Manufacturer → Sync)

| # | Problem | How to see it |
|---|---------|---------------|
| 8 | Every sync reads all vehicles again, even when nothing changed | Lab: add 10,000 mock vehicles (Main control), then press "Sync now" twice (Sync and payments) |
| 9 | A failed or stopped sync starts again from the first vehicle | Lab: press "Stop" during a sync, then "Sync now" |
| 10 | Two syncs can run at once (manual and scheduled, or two copies of the service) and collide on the same rows | Press "Sync now" in two browser tabs on an empty Sync database |
| 11 | Vehicles deleted in Manufacturer stay in the copy | Delete a vehicle in Manufacturer, then sync. "Vehicles copied" in the Lab stays the same |
| 12 | Copies are up to one interval old, so a vehicle can look available after it was sold | Buy a vehicle in Agency, then compare before the next sync |
| 13 | One failed call fails the whole sync, and nothing tries again until the next interval | Stop `manufacturer` during a sync |
| 14 | More than about 50,000 vehicles (100 calls of 500) hits Manufacturer's limit of 100 requests a minute | Add that many mock vehicles, 10,000 at a time, and sync |
| 15 | A sync stays Running forever if the service stops in the middle | Stop `sync` during a sync |
| 16 | The start/stop choice is lost on restart, and applies to one copy of the service only | Stop the schedule, then restart `sync` |
| 19 | Manufacturer counts everything that comes through its published port as one caller, so your browser, Agency and Sync share its limit of 100 requests a minute | Call `GET /api/catalog` over 100 times in a minute, then sync |

## Existing import (Agency → Manufacturer)

| # | Problem | How to see it |
|---|---------|---------------|
| 17 | Vehicles are bought in Manufacturer but never reach the agency's stock if Agency fails to save them (`TODO` in `ImportVehiclesCommand.cs`) | Stop `sql-agency` while an agency buys vehicles |
| 21 | Two imports at the same moment that both bring in a new model collide when Agency saves its copy. One fails with a 500, and its vehicle is then lost as in problem 17. | Run a load test: the few failed `import` requests, and `PK_VehicleModels` in the log of `agency` |
| 23 | Under load, imports and the inventory list block each other in the Agency database until SQL Server cancels some of them. Every import writes a new `SyncedAt` to the rows of its model and variant, even when nothing else changed, so all imports of one model wait for the same row. An import locks the model first and then the variant; the inventory list, and the import when it reads back its result, go from the variant to the model. Cancelled queries are tried again up to 5 times, then the request fails with a 500. Vehicles of failed imports are lost as in problem 17. | Run a load test at 1,000 requests per second and look for "deadlocked" in the log of `agency`: the rate falls while the CPU has room. The test makes it look worse than real use, because it only has 3 models |
| 25 | An import fails, but Manufacturer still completes the order. Agency stops waiting after 10 seconds and answers 503 "try again later", while Manufacturer keeps working and marks the vehicles as sold. They never reach the agency's stock, and trying again can buy other vehicles on top. In the load tests, Manufacturer completed 542 of the 830 orders that Agency had given up on. | Run a load test and find "Manufacturer service timed out" in Kibana. Filter on its `trace.id`: `manufacturer-api` answers 200 later ([example](../../src/Observability/kibana-guide.html#one-request)) |

## Database connections (Agency and Manufacturer)

| # | Problem | How to see it |
|---|---------|---------------|
| 24 | Under load, an API uses up its database connections. It has 100 per database (the .NET default), and one load test had over 700 requests open at once. The rest wait in line, and after 15 seconds without a connection the request fails. The CPU of the API and its database can be almost idle meanwhile. Why the connections stay occupied that long isn't known yet. | Run a load test at 1,000 requests per second and look for "obtaining a connection from the pool" in the logs of `agency` and `manufacturer` ([example](../../src/Observability/kibana-guide.html#metrics)) |

## Editing and deleting (Manufacturer, Agency)

| # | Problem | How to see it |
|---|---------|---------------|
| 27 | A vehicle added while its variant is being deleted vanishes from all lists, but its VIN stays taken. The same happens to a variant added while its model is being deleted. | Read `DeleteVehicleVariantCommand.cs`: it counts the vehicles first and deletes after that. Pause it between the two in a debugger, and add a vehicle |
| 28 | Two models of one manufacturer can end up with the same name | `POST /api/models` twice at the same moment with the same `name` |
| 29 | Two windows edit the same record: the last save wins, and the other change is lost without a message | Open the same customer for editing in two tabs, change the name in one and the phone number in the other, and save both |
| 30 | A manufacturer or model that gets a new name keeps its old name in an agency's stock, until the agency imports vehicles of that model again | Buy a vehicle in Agency, change the name of its model in Manufacturer, and look at the inventory of the agency |
| 31 | An agency can pay another price than the one it agreed to, when the manufacturer changes the price in between. The agency is told only afterwards. | Agency, Buy vehicles: open the purchase of a variant. Change the price of that variant in Manufacturer in a second tab, then buy |
| 32 | A customer who is deleted in the last step of a sale leaves a sale without a customer | Read `CustomerAndSaleCommands.cs` and `DeleteCustomerCommand.cs`: one reads the customer, the other counts the sales, and both save after that. Pause both in a debugger before they save |

## Wiping all data (Lab → every service)

| # | Problem | How to see it |
|---|---------|---------------|
| 33 | A wipe can stop halfway, because each service is wiped by its own call. Until the next wipe, the services don't fit together: Sales can have orders of agencies that no longer exist. | Stop `sales`, then Lab, Main control: "Wipe all data". Identity, Manufacturer and Agency are empty, the others aren't |
| 34 | Whoever works during a wipe can leave rows behind, for example a sync that writes its last vehicles after the wipe. A login from before the wipe also keeps working until it expires, up to an hour, for an account that is gone. | Copy a manufacturer's token from the browser's `localStorage`, wipe, and call `POST /api/manufacturers` with it |

## Dashboard (Manufacturer, Agency)

| # | Problem | How to see it |
|---|---------|---------------|
| 35 | Everyone who opens the dashboard, and every change of the period, makes the databases count all sales or all stock again. No index fits these queries, so one month costs about as much as all time. With millions of vehicles a query can take longer than the 30 seconds it may run, and the figures are then unavailable. | Fill the databases with the [seeder](../../src/Database/Seeder/README.md), then open the dashboard |
| 36 | When one of the agency databases can't be read, the figures of all agencies are unavailable, also of those in the other databases | Take `SupaDupaAgencyShard2` offline in SSMS, then open the dashboard |
| 37 | Choosing another period doesn't stop the queries of the period before. Going through the months quickly keeps the databases busy with answers nobody sees. | With the seeded data, change the month a few times in a row and look at the running queries in SSMS |

## Load tests (LoadTest → Docker)

| # | Problem | How to see it |
|---|---------|---------------|
| 22 | LoadTest waits for Docker without a time limit. If one command hangs, nobody can start or stop a load test or change the mode until LoadTest restarts. | Read `DockerCli.cs`. It needs a Docker that hangs |

## Security shortcut

| # | Problem |
|---|---------|
| 18 | Every service holds the key that signs logins, so any one of them can create a token for any role. Sync uses this to call Manufacturer without a user. |
| 20 | LoadTest controls Docker to restart the other stacks, so whoever takes over that one service controls every container, and through them this computer. The hardware collector of the monitoring has the same access, to read CPU, memory and disk. |
