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

## Events

- **In-process:** `IDomainEventBus` (Shared) wraps MediatR. `UnitOfWork.CompleteAsync` saves, then publishes the domain
  events of the saved aggregates; a handler failure after the commit is logged and never fails the request.
- **n8n automation:** contexts call `IWebhookEventPublisher.Enqueue` (Notifications ACL) *before* their save. The event is
  written to `notifications.webhook_deliveries` in the same transaction (transactional outbox) and posted by
  `WebhookDeliveryWorker` every 5 s with retries (30 s doubling, max 1 h, dead-lettered as FAILED after 8 attempts).

### Webhook contract

`POST {endpoint}` with `Content-Type: application/json` and headers `X-Electrolink-Event`, `X-Electrolink-Delivery`,
`X-Electrolink-Timestamp` (unix seconds) and `X-Electrolink-Signature: sha256=<hex HMAC-SHA256(N8n:SigningSecret, raw body)>`.
Body: `{ "id", "event", "occurredAtUtc", "storeId", "data" }`; `id` is stable across retries (use it to de-duplicate).

Configuration (`N8n` section; env vars `N8n__BaseUrl`, `N8n__SigningSecret`, `N8n__Routes__<event with _ instead of .>`):
- `BaseUrl`: e.g. `http://n8n.railway.internal:5678` (Railway private network) or any https URL. Plain http is accepted only
  for `*.railway.internal` and localhost. Empty = webhooks disabled (nothing is queued).
- `Routes`: per-event absolute URL or path relative to `BaseUrl`; default `{BaseUrl}/webhook/{event}`.
- `SigningSecret`: required (16+ characters) whenever n8n is enabled; invalid settings stop the app at startup.

| Event | Raised by |
|---|---|
| `alert.critical.created` | AlertManagement, critical sensor alert staged with its measurement |
| `alert.manual.reported` | AlertManagement, staff anomaly report |
| `maintenance.requested` | AlertManagement, alert assigned to a technician |
| `alert.resolved` | AlertManagement, alert resolved |
| `device.offline` / `device.online` | Notifications handler of IoTDevices connectivity events |
| `maintenance.certificate.expiring` | EnergyMaintenance, certificate expiry notifier |
| `maintenance.recommended` | EnergyMaintenance, predictive maintenance evaluator (US26) |
| `energy.budget.threshold_reached` | EnergyMaintenance, budget evaluator (US29) |
| `energy.offhours.detected` | EnergyMaintenance, off-hours evaluator (US22) |
| `report.ohs.generated` | Analytics, OHS dossier generated |
| `shift.handover.logged` | StoreAssets, shift handover recorded |
| `sales.demo.requested` | Subscriptions, demo request submitted |
| `subscription.suspended` | Subscriptions, grace period expired (premium suspended) |
