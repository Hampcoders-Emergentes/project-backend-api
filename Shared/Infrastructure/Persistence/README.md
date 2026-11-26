# Persistence

`ElectroLinkDbContext` (`Shared/Infrastructure/Persistence/EFC/Configuration`) is the only EF Core context. One context keeps
every write of a request in one transaction (a telemetry reading and the alert it raises; a state change and its outbox
message). Each bounded context owns a PostgreSQL schema:

| Schema | Owner |
|---|---|
| `iam` | users, refresh tokens |
| `audit` | store audit trail (US41) |
| `profiles` | user profiles |
| `subscriptions` | subscriptions, payments, Stripe webhook inbox, demo requests |
| `store_management` | stores, areas, equipment, thresholds, bindings, measurements, kitchen operations, compliance |
| `iot_device_management` | ESP32 device registry |
| `alert_management` | alerts, dispatch queue, change sequences |
| `analytics` | energy reports, opening hours, budgets |
| `platform` | outbox, pending file deletions |

IAM, Profiles, Subscriptions and platform tables use snake_case names; the store-centric tables keep their explicit names.
No PostGIS or other extension is required (plain PostgreSQL 16+).

The schema comes only from the migrations in `Shared/Infrastructure/Persistence/EFC/Migrations` (a fresh database starts
from `Baseline`). `Program.cs` applies them at startup unless `Database:MigrateOnStartup=false`.

```bash
dotnet tool restore
dotnet ef migrations add <Name> --context ElectroLinkDbContext --output-dir Shared/Infrastructure/Persistence/EFC/Migrations
# apply manually (otherwise startup does it)
dotnet ef database update --context ElectroLinkDbContext --connection "<connection string>"
```

`ElectroLinkDbContextFactory` lets `dotnet ef` generate migrations without starting the host or a database.
