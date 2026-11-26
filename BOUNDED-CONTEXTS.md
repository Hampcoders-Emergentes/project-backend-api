# ElectroLink bounded contexts

One deployable (modular monolith), one `ElectroLinkDbContext`, one PostgreSQL schema per context group
(see `Shared/Infrastructure/Persistence/README.md`). Each top-level folder is one bounded context:

| Folder | Context | Owns |
|---|---|---|
| `IAM/` | Identity & Access | Managers (email + password, JWT + refresh, password reset), Workers (DNI + PIN), request authorization, audit log |
| `Profiles/` | Profiles | Personal profile, US40 compliance signature |
| `Subscriptions/` | Subscriptions & Billing | Plans, Stripe checkout/webhooks, payment history, sales contact requests |
| `StoreAssets/` | Store & Electrical Asset Management | Stores, areas, equipment, thresholds, floor plan, shutdown protocols, staff shifts, handovers, panel pause |
| `IoTDevices/` | IoT Device Management | Device registry, X-Device-Key credentials, heartbeats, 30 s connectivity monitor |
| `ElectricalMonitoring/` | Electrical Monitoring | Device bindings, measurements, deterministic anomaly rules, risk, grid status, dashboards |
| `AlertManagement/` | Alert Management | Alert lifecycle (OPEN, ASSIGNED, RESOLVED...), manual reports, shift attribution |
| `Notifications/` | Notifications | Store routes, SignalR hub, email/SMS/webhook channels, durable dispatch queue |
| `EnergyMaintenance/` | Energy & Maintenance | Opening hours, budgets, off-hours detection, predictive maintenance, certificates |
| `Analytics/` | Analytics & Compliance Reporting | Consumption, cost, forecasts, reports, weekly checklists, compliance score, OHS PDF |

`Shared/` is the shared kernel: value objects (`UserId`), energy math (`Shared/Domain/Energy`), paging, persistence.

## Collaboration rules

- A context never uses another context's `Application` layer. It calls the other context's **ACL facade**
  (`<Context>/Interfaces/ACL`), or reacts to its **contract events** (`<Context>/Interfaces/Events`).
- Outbound needs are declared as ports in the consumer's `Application` layer and implemented by adapters in its
  `Infrastructure/ACL`, which call the provider's facade.
- Accepted exceptions (conformist relationships to an upstream published model):
  - EF mappings may reference another context's entity type, only to declare foreign keys.
  - Downstream contexts may use upstream domain value types (e.g. `ThresholdConfig`, `EquipmentRiskLevel`).
  - Controllers use IAM's authorization attributes and `AccessRole`.

## Published facades

| Provider | Facade | Main consumers |
|---|---|---|
| StoreAssets | `IStoreAccessFacade`, `IStaffRosterFacade` | every context that scopes data to a store |
| IoTDevices | `IIoTDeviceFacade`, `IDeviceCredentialAuthenticator` | ElectricalMonitoring, IAM middleware |
| ElectricalMonitoring | `IStoreMeasurementFacade`, `IEquipmentLiveStatusFacade` | Analytics, EnergyMaintenance, StoreAssets kitchen views |
| AlertManagement | `IAlertIntakeFacade`, `IAlertDescriptionFacade`, `IStoreAlertSummaryFacade`, `IStoreAlertHistoryFacade` | ElectricalMonitoring, Notifications, Analytics |
| Notifications | `IAlertNotificationsFacade`, `IStoreManagerNotifier`, `IStoreRealtimeChannel`, `IStoreNotificationRoutesFacade`, `IEmailSender` | AlertManagement, StoreAssets, EnergyMaintenance, IAM |
| EnergyMaintenance | `IMaintenanceCertificateFacade` | Analytics |
| Profiles | `IComplianceSignatureFacade` | Analytics |
