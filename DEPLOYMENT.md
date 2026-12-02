# Deploying ElectroLink API on Railway

Railway builds the root `Dockerfile` (see `railway.json`), health-checks `GET /health` and restarts on failure.
The container listens on Railway's `PORT` (fallback 8080), runs as a non-root user in `Production`, and applies the EF Core
migrations on startup (`Database:MigrateOnStartup=true`, guarded by EF's migration lock, so concurrent replicas are safe).

## Environment variables

### Required

| Variable | Example / source | Notes |
|---|---|---|
| `DATABASE_URL` | `${{Postgres.DATABASE_URL}}` | Railway reference. Alternatively set `ConnectionStrings__DefaultConnection` (Npgsql format), which wins when both exist. |
| `TokenSettings__Secret` | 64 random characters | JWT signing key (min. 32). The app refuses to start without it. |
| `InternalApi__Key` | 32+ random characters | `X-Internal-Key` of `POST /api/v1/alerts/dispatch` (n8n / internal callers). Empty = endpoint unusable. |
| `Cors__AdditionalOrigins` | `https://app.example.com,https://admin.example.com` | Frontend origins added to the defaults in appsettings (comma separated). |

### n8n automation (recommended)

| Variable | Example | Notes |
|---|---|---|
| `N8n__BaseUrl` | `http://n8n.railway.internal:5678` | Private network URL of the n8n service (or any https URL). Empty = webhooks disabled. |
| `N8n__SigningSecret` | 32+ random characters | Required (16+) whenever `N8n__BaseUrl` is set; verify `X-Electrolink-Signature` in n8n with it. |
| `N8n__DefaultPath` | `/webhook/electrolink/events` (default) | One n8n Webhook node; switch on header `X-Electrolink-Event`. Use `/webhook/{event}` for one path per event. |
| `N8n__Routes__<event>` | `N8n__Routes__alert_critical_created=/webhook/critical` | Optional per-event override (path or absolute URL); use `_` instead of `.` in the event name. |

### Product features (optional, set as needed)

| Variable | Purpose |
|---|---|
| `PasswordReset__FrontendUrl` | Frontend URL used in password-reset emails |
| `Email__FromAddress`, `Email__FromName`, `Email__Smtp__Host`, `Email__Smtp__Port`, `Email__Smtp__Username`, `Email__Smtp__Password`, `Email__Smtp__EnableSsl` | SMTP delivery (without a host, emails are only logged) |
| `Stripe__SecretKey`, `Stripe__WebhookSecret`, `Stripe__PublishableKey`, `Stripe__SuccessUrl`, `Stripe__CancelUrl`, `Stripe__BaseUrl`, `Stripe__Prices__PremiumMonthly`, `Stripe__Prices__PremiumAnnual` | Premium checkout; or `ExternalProviders__Payment=disabled` |
| `Cloudinary__CloudName`, `Cloudinary__ApiKey`, `Cloudinary__ApiSecret` | Profile photos and anomaly report photos (without them the report photo endpoints answer 503); or `ExternalProviders__FileStorage=disabled` |
| `ReportPhotos__UrlLifetimeMinutes`, `ReportPhotos__AttachWindowAfterResolutionHours`, `ReportPhotos__RetentionDays` | Report photo links (60), photos accepted after resolution (24 h), retention after resolution (365 days, 0 = forever) |
| `WorkerInvites__LifetimeDays` | Days a store worker QR invite stays valid before a new one is issued (7, range 1–90) |
| `Subscriptions__DemoRequests__SalesInbox` | Email that receives demo requests |
| `Subscriptions__Plans__PremiumMonthlyPerStore`, `Subscriptions__Plans__PremiumAnnualPerStore`, `Subscriptions__Plans__Currency` | Public prices of `GET /api/v1/subscriptions/plans` |
| `Notifications__Sms__GatewayUrl`, `Notifications__Sms__ApiKey` | SMS gateway (without it SMS are logged) |
| `Notifications__CriticalEscalation__WebhookUrl`, `Notifications__CriticalEscalation__SmsNumber` | Extra destinations for every critical alert |
| `Database__MigrateOnStartup` | `false` to run migrations as a separate release step |

Railway sets `PORT` automatically; do not set `ASPNETCORE_URLS`. `ASPNETCORE_ENVIRONMENT` defaults to `Production` in the image.

## Wokwi / ESP32

Register a device (`POST /api/v1/stores/{storeId}/devices`), keep the returned key, and send it as `X-Device-Key` to
`https://<railway-domain>/api/v1/devices/me/readings` and `/heartbeat`.
