using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hampcoders.Electrolink.API.Shared.Infrastructure.Persistence.EFC.Migrations
{
    /// <inheritdoc />
    public partial class Baseline : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "alert_management");

            migrationBuilder.EnsureSchema(
                name: "store_management");

            migrationBuilder.EnsureSchema(
                name: "audit");

            migrationBuilder.EnsureSchema(
                name: "iot_device_management");

            migrationBuilder.EnsureSchema(
                name: "analytics");

            migrationBuilder.EnsureSchema(
                name: "platform");

            migrationBuilder.EnsureSchema(
                name: "profiles");

            migrationBuilder.EnsureSchema(
                name: "iam");

            migrationBuilder.EnsureSchema(
                name: "subscriptions");

            migrationBuilder.CreateTable(
                name: "audit_log_entries",
                schema: "audit",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    UserId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    StoreId = table.Column<string>(type: "character varying(38)", maxLength: 38, nullable: true),
                    Action = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Resource = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    HttpMethod = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    Path = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    StatusCode = table.Column<int>(type: "integer", nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    IpAddress = table.Column<string>(type: "character varying(45)", maxLength: 45, nullable: true),
                    TimestampUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_audit_log_entries", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "outbox_messages",
                schema: "platform",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_on_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    type = table.Column<string>(type: "text", nullable: false),
                    content = table.Column<string>(type: "text", nullable: false),
                    processed_on_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    error = table.Column<string>(type: "text", nullable: true),
                    attempt_count = table.Column<int>(type: "integer", nullable: false),
                    next_attempt_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    dead_lettered_on_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_outbox_messages", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "pending_cloudinary_deletions",
                schema: "platform",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    provider_id = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    folder = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    retry_count = table.Column<int>(type: "integer", nullable: false),
                    max_retries = table.Column<int>(type: "integer", nullable: false),
                    last_error = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_pending_cloudinary_deletions", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "profiles",
                schema: "profiles",
                columns: table => new
                {
                    profile_id = table.Column<string>(type: "text", nullable: false),
                    user_id = table.Column<string>(type: "text", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    first_name = table.Column<string>(type: "text", nullable: true),
                    last_name = table.Column<string>(type: "text", nullable: true),
                    phone_number = table.Column<string>(type: "text", nullable: true),
                    dni = table.Column<string>(type: "text", nullable: true),
                    date_of_birth = table.Column<DateOnly>(type: "date", nullable: true),
                    street = table.Column<string>(type: "text", nullable: true),
                    number = table.Column<string>(type: "text", nullable: true),
                    district = table.Column<string>(type: "text", nullable: true),
                    city = table.Column<string>(type: "text", nullable: true),
                    country = table.Column<string>(type: "text", nullable: true),
                    postal_code = table.Column<string>(type: "text", nullable: true),
                    photo_public_url = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    photo_provider_id = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    photo_uploaded_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_profiles", x => x.profile_id);
                });

            migrationBuilder.CreateTable(
                name: "refresh_tokens",
                schema: "iam",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    user_id = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    token_hash = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    expires_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    revoked_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    replaced_by_token_hash = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_refresh_tokens", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "sp_contact_requests",
                schema: "subscriptions",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    company = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: false),
                    phone = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    message = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    source_ip = table.Column<string>(type: "character varying(45)", maxLength: 45, nullable: true),
                    received_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    notified_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_sp_contact_requests", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "sp_processed_webhook_events",
                schema: "subscriptions",
                columns: table => new
                {
                    event_id = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    event_type = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    received_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_sp_processed_webhook_events", x => x.event_id);
                });

            migrationBuilder.CreateTable(
                name: "sp_subscriptions",
                schema: "subscriptions",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    user_id = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    profile_id = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    plan_type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    billing_cycle = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    cancel_at_period_end = table.Column<bool>(type: "boolean", nullable: false),
                    stripe_customer_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    stripe_subscription_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    period_start = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    period_end = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    grace_period_ends_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_date = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_sp_subscriptions", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "stores",
                schema: "store_management",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(38)", maxLength: 38, nullable: false),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Address = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    OwnerUserId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    LastEdgeSyncAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LayoutWidth = table.Column<double>(type: "double precision", nullable: false, defaultValue: 1000.0),
                    LayoutHeight = table.Column<double>(type: "double precision", nullable: false, defaultValue: 600.0)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_stores", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "users",
                schema: "iam",
                columns: table => new
                {
                    id = table.Column<string>(type: "text", nullable: false),
                    email = table.Column<string>(type: "text", nullable: false),
                    password_hash = table.Column<string>(type: "text", nullable: false),
                    role = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<int>(type: "integer", nullable: false),
                    password_reset_token = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    password_reset_token_expires_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_users", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "sp_payment_records",
                schema: "subscriptions",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    subscription_id = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    stripe_invoice_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    stripe_payment_intent_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    amount = table.Column<int>(type: "integer", nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    processed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_sp_payment_records", x => x.id);
                    table.ForeignKey(
                        name: "f_k_sp_payment_records_sp_subscriptions_subscription_id",
                        column: x => x.subscription_id,
                        principalSchema: "subscriptions",
                        principalTable: "sp_subscriptions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "areas",
                schema: "store_management",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(37)", maxLength: 37, nullable: false),
                    StoreId = table.Column<string>(type: "character varying(38)", maxLength: 38, nullable: false),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_areas", x => x.Id);
                    table.ForeignKey(
                        name: "FK_areas_stores_StoreId",
                        column: x => x.StoreId,
                        principalSchema: "store_management",
                        principalTable: "stores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "compliance_signatures",
                schema: "store_management",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(42)", maxLength: 42, nullable: false),
                    StoreId = table.Column<string>(type: "character varying(38)", maxLength: 38, nullable: false),
                    SignerName = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    SignerTitle = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    ImagePng = table.Column<byte[]>(type: "bytea", nullable: false),
                    Sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    WidthPx = table.Column<int>(type: "integer", nullable: false),
                    HeightPx = table.Column<int>(type: "integer", nullable: false),
                    SignedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    SignedByUserId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_compliance_signatures", x => x.Id);
                    table.ForeignKey(
                        name: "FK_compliance_signatures_stores_StoreId",
                        column: x => x.StoreId,
                        principalSchema: "store_management",
                        principalTable: "stores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "devices",
                schema: "iot_device_management",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(36)", maxLength: 36, nullable: false),
                    OwnerUserId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    StoreId = table.Column<string>(type: "character varying(38)", maxLength: 38, nullable: false),
                    SerialNumber = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    FirmwareVersion = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    KeyHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ConnectionState = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    LastSeenAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ConnectionChangedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    RegisteredAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    KeyIssuedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    DecommissionedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_devices", x => x.Id);
                    table.ForeignKey(
                        name: "FK_devices_stores_StoreId",
                        column: x => x.StoreId,
                        principalSchema: "store_management",
                        principalTable: "stores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "energy_reports",
                schema: "analytics",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(39)", maxLength: 39, nullable: false),
                    StoreId = table.Column<string>(type: "character varying(38)", maxLength: 38, nullable: false),
                    RequestedByUserId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Format = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    FileName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ContentType = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Content = table.Column<byte[]>(type: "bytea", nullable: false),
                    SizeBytes = table.Column<long>(type: "bigint", nullable: false),
                    FromUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ToUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    GeneratedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ExpiresAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_energy_reports", x => x.Id);
                    table.ForeignKey(
                        name: "FK_energy_reports_stores_StoreId",
                        column: x => x.StoreId,
                        principalSchema: "store_management",
                        principalTable: "stores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "notification_preferences",
                schema: "store_management",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(42)", maxLength: 42, nullable: false),
                    StoreId = table.Column<string>(type: "character varying(38)", maxLength: 38, nullable: false),
                    Channel = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Destination = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: true),
                    RecipientRole = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    RecipientName = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    UrgencyLevels = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Enabled = table.Column<bool>(type: "boolean", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_notification_preferences", x => x.Id);
                    table.ForeignKey(
                        name: "FK_notification_preferences_stores_StoreId",
                        column: x => x.StoreId,
                        principalSchema: "store_management",
                        principalTable: "stores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ohs_reports",
                schema: "store_management",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(42)", maxLength: 42, nullable: false),
                    StoreId = table.Column<string>(type: "character varying(38)", maxLength: 38, nullable: false),
                    RequestedByUserId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    FileName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ContentType = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Content = table.Column<byte[]>(type: "bytea", nullable: false),
                    SizeBytes = table.Column<long>(type: "bigint", nullable: false),
                    FromUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ToUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    GeneratedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ComplianceScore = table.Column<double>(type: "double precision", nullable: false),
                    SignatureId = table.Column<string>(type: "character varying(42)", maxLength: 42, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ohs_reports", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ohs_reports_stores_StoreId",
                        column: x => x.StoreId,
                        principalSchema: "store_management",
                        principalTable: "stores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "panel_pause_sessions",
                schema: "store_management",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(38)", maxLength: 38, nullable: false),
                    StoreId = table.Column<string>(type: "character varying(38)", maxLength: 38, nullable: false),
                    PanelId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    StartedByUserId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    StartedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    EndsAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    EndedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    EndReason = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    OverridingAlertId = table.Column<string>(type: "character varying(70)", maxLength: 70, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_panel_pause_sessions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_panel_pause_sessions_stores_StoreId",
                        column: x => x.StoreId,
                        principalSchema: "store_management",
                        principalTable: "stores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "shift_handover_logs",
                schema: "store_management",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(41)", maxLength: 41, nullable: false),
                    StoreId = table.Column<string>(type: "character varying(38)", maxLength: 38, nullable: false),
                    WorkerId = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    WorkerName = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    ShiftDate = table.Column<DateOnly>(type: "date", nullable: false),
                    EquipmentSnapshotsJson = table.Column<string>(type: "jsonb", nullable: false),
                    GridStatus = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ActiveCriticalAlerts = table.Column<int>(type: "integer", nullable: false),
                    ActiveNonCriticalAlerts = table.Column<int>(type: "integer", nullable: false),
                    Notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    RecordedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    RecordedByUserId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    ManagerNotified = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_shift_handover_logs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_shift_handover_logs_stores_StoreId",
                        column: x => x.StoreId,
                        principalSchema: "store_management",
                        principalTable: "stores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "staff_shift_assignments",
                schema: "store_management",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(38)", maxLength: 38, nullable: false),
                    StoreId = table.Column<string>(type: "character varying(38)", maxLength: 38, nullable: false),
                    WorkerCode = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    WorkerName = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Role = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    StartsAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    EndsAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedByUserId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_staff_shift_assignments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_staff_shift_assignments_stores_StoreId",
                        column: x => x.StoreId,
                        principalSchema: "store_management",
                        principalTable: "stores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "store_alert_sequences",
                schema: "alert_management",
                columns: table => new
                {
                    store_id = table.Column<string>(type: "character varying(38)", maxLength: 38, nullable: false),
                    last_sequence = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_store_alert_sequences", x => x.store_id);
                    table.ForeignKey(
                        name: "FK_store_alert_sequences_stores_store_id",
                        column: x => x.store_id,
                        principalSchema: "store_management",
                        principalTable: "stores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "store_energy_budgets",
                schema: "analytics",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(39)", maxLength: 39, nullable: false),
                    StoreId = table.Column<string>(type: "character varying(38)", maxLength: 38, nullable: false),
                    Year = table.Column<int>(type: "integer", nullable: false),
                    Month = table.Column<int>(type: "integer", nullable: false),
                    TargetKWh = table.Column<double>(type: "double precision", nullable: false),
                    AlertThresholdPercentage = table.Column<double>(type: "double precision", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedByUserId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_store_energy_budgets", x => x.Id);
                    table.ForeignKey(
                        name: "FK_store_energy_budgets_stores_StoreId",
                        column: x => x.StoreId,
                        principalSchema: "store_management",
                        principalTable: "stores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "store_opening_hours",
                schema: "analytics",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(38)", maxLength: 38, nullable: false),
                    StoreId = table.Column<string>(type: "character varying(38)", maxLength: 38, nullable: false),
                    DayOfWeek = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    OpenTime = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    CloseTime = table.Column<TimeOnly>(type: "time without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_store_opening_hours", x => x.Id);
                    table.ForeignKey(
                        name: "FK_store_opening_hours_stores_StoreId",
                        column: x => x.StoreId,
                        principalSchema: "store_management",
                        principalTable: "stores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "weekly_safety_checklists",
                schema: "store_management",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(42)", maxLength: 42, nullable: false),
                    StoreId = table.Column<string>(type: "character varying(38)", maxLength: 38, nullable: false),
                    InspectorStaffId = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    InspectorName = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    WeekStartDate = table.Column<DateOnly>(type: "date", nullable: false),
                    ItemsJson = table.Column<string>(type: "jsonb", nullable: false),
                    Score = table.Column<double>(type: "double precision", nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Observations = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    SubmittedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedByUserId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_weekly_safety_checklists", x => x.Id);
                    table.ForeignKey(
                        name: "FK_weekly_safety_checklists_stores_StoreId",
                        column: x => x.StoreId,
                        principalSchema: "store_management",
                        principalTable: "stores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "equipment",
                schema: "store_management",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(42)", maxLength: 42, nullable: false),
                    AreaId = table.Column<string>(type: "character varying(37)", maxLength: 37, nullable: false),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Thresholds_NominalVoltage = table.Column<float>(type: "real", nullable: false),
                    Thresholds_MaxConsumptionWatts = table.Column<float>(type: "real", nullable: false),
                    Thresholds_MaxCurrentAmps = table.Column<float>(type: "real", nullable: false),
                    Thresholds_MinPowerFactor = table.Column<float>(type: "real", nullable: false),
                    Thresholds_NominalFrequency = table.Column<float>(type: "real", nullable: false),
                    Thresholds_DisconnectionThresholdMin = table.Column<int>(type: "integer", nullable: false),
                    Thresholds_NormalLimitAmps = table.Column<float>(type: "real", nullable: false),
                    Thresholds_AlertLimitAmps = table.Column<float>(type: "real", nullable: false),
                    CoordinateX = table.Column<double>(type: "double precision", nullable: true),
                    CoordinateY = table.Column<double>(type: "double precision", nullable: true),
                    Width = table.Column<double>(type: "double precision", nullable: true),
                    Height = table.Column<double>(type: "double precision", nullable: true),
                    ZIndex = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_equipment", x => x.Id);
                    table.ForeignKey(
                        name: "FK_equipment_areas_AreaId",
                        column: x => x.AreaId,
                        principalSchema: "store_management",
                        principalTable: "areas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "device_bindings",
                schema: "store_management",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    EquipmentId = table.Column<string>(type: "character varying(42)", maxLength: 42, nullable: false),
                    OwnerUserId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    DeviceId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    SerialNumber = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    LinkedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_device_bindings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_device_bindings_devices_DeviceId",
                        column: x => x.DeviceId,
                        principalSchema: "iot_device_management",
                        principalTable: "devices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_device_bindings_equipment_EquipmentId",
                        column: x => x.EquipmentId,
                        principalSchema: "store_management",
                        principalTable: "equipment",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "equipment_protocols",
                schema: "store_management",
                columns: table => new
                {
                    EquipmentId = table.Column<string>(type: "character varying(42)", maxLength: 42, nullable: false),
                    ShutdownSteps = table.Column<string[]>(type: "text[]", nullable: false),
                    EmergencyIsolationSteps = table.Column<string[]>(type: "text[]", nullable: false),
                    safe_to_clean_max_current_amps = table.Column<float>(type: "real", nullable: false),
                    safe_to_clean_max_reading_age_min = table.Column<int>(type: "integer", nullable: false),
                    safe_to_clean_requires_no_critical_alerts = table.Column<bool>(type: "boolean", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    UpdatedByUserId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_equipment_protocols", x => x.EquipmentId);
                    table.ForeignKey(
                        name: "FK_equipment_protocols_equipment_EquipmentId",
                        column: x => x.EquipmentId,
                        principalSchema: "store_management",
                        principalTable: "equipment",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "maintenance_certificates",
                schema: "store_management",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(37)", maxLength: 37, nullable: false),
                    StoreId = table.Column<string>(type: "character varying(38)", maxLength: 38, nullable: false),
                    EquipmentId = table.Column<string>(type: "character varying(42)", maxLength: 42, nullable: false),
                    TechnicianName = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    CertificationNumber = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    WorkDescription = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    IssuedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ExpiresAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    DocumentFileUrl = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    RegisteredByUserId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    RegisteredAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LastExpiryNoticeDays = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_maintenance_certificates", x => x.Id);
                    table.ForeignKey(
                        name: "FK_maintenance_certificates_equipment_EquipmentId",
                        column: x => x.EquipmentId,
                        principalSchema: "store_management",
                        principalTable: "equipment",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_maintenance_certificates_stores_StoreId",
                        column: x => x.StoreId,
                        principalSchema: "store_management",
                        principalTable: "stores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "measurements",
                schema: "store_management",
                columns: table => new
                {
                    BindingId = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    ReadingId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    CapturedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ReceivedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    TimestampBasis = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Voltage = table.Column<float>(type: "real", nullable: false),
                    Current = table.Column<float>(type: "real", nullable: false),
                    PowerFactor = table.Column<float>(type: "real", nullable: false),
                    Frequency = table.Column<float>(type: "real", nullable: false),
                    Source = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    AnomalyType = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    Severity = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    LeakageCurrentAmps = table.Column<float>(type: "real", nullable: true),
                    RelativeHumidityPercent = table.Column<float>(type: "real", nullable: true),
                    PanelSurfaceMoistureDetected = table.Column<bool>(type: "boolean", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_measurements", x => new { x.BindingId, x.ReadingId });
                    table.ForeignKey(
                        name: "FK_measurements_device_bindings_BindingId",
                        column: x => x.BindingId,
                        principalSchema: "store_management",
                        principalTable: "device_bindings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "alerts",
                schema: "alert_management",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(70)", maxLength: 70, nullable: false),
                    BindingId = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    ReadingId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    EquipmentId = table.Column<string>(type: "character varying(42)", maxLength: 42, nullable: false),
                    OwnerUserId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Source = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false, defaultValue: "TELEMETRY"),
                    AnomalyType = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    DetectionSeverity = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Severity = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    CapturedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    ReportCategory = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    Description = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    ReportedByWorkerCode = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    ReportedByWorkerName = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    OnDutyWorkerCode = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    OnDutyWorkerName = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    AcknowledgedByUserId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    AcknowledgedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    AssignedTechnicianId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    AssignedTechnicianName = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    AssignedByUserId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    AssignedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ResolvedByUserId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    ResolvedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ResolutionNotes = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Sequence = table.Column<long>(type: "bigint", nullable: false, defaultValue: 0L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_alerts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_alerts_equipment_EquipmentId",
                        column: x => x.EquipmentId,
                        principalSchema: "store_management",
                        principalTable: "equipment",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_alerts_measurements_BindingId_ReadingId",
                        columns: x => new { x.BindingId, x.ReadingId },
                        principalSchema: "store_management",
                        principalTable: "measurements",
                        principalColumns: new[] { "BindingId", "ReadingId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "alert_dispatches",
                schema: "alert_management",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(41)", maxLength: 41, nullable: false),
                    AlertId = table.Column<string>(type: "character varying(70)", maxLength: 70, nullable: false),
                    StoreId = table.Column<string>(type: "character varying(38)", maxLength: 38, nullable: false),
                    Channel = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Destination = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Attempts = table.Column<int>(type: "integer", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    NextAttemptAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    SentAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastError = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_alert_dispatches", x => x.Id);
                    table.ForeignKey(
                        name: "FK_alert_dispatches_alerts_AlertId",
                        column: x => x.AlertId,
                        principalSchema: "alert_management",
                        principalTable: "alerts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_alert_dispatches_AlertId_Channel_Destination",
                schema: "alert_management",
                table: "alert_dispatches",
                columns: new[] { "AlertId", "Channel", "Destination" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_alert_dispatches_Status_NextAttemptAtUtc",
                schema: "alert_management",
                table: "alert_dispatches",
                columns: new[] { "Status", "NextAttemptAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_alerts_BindingId_ReadingId",
                schema: "alert_management",
                table: "alerts",
                columns: new[] { "BindingId", "ReadingId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_alerts_EquipmentId_CreatedAtUtc",
                schema: "alert_management",
                table: "alerts",
                columns: new[] { "EquipmentId", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_alerts_Sequence",
                schema: "alert_management",
                table: "alerts",
                column: "Sequence");

            migrationBuilder.CreateIndex(
                name: "IX_alerts_Status_Severity_CreatedAtUtc",
                schema: "alert_management",
                table: "alerts",
                columns: new[] { "Status", "Severity", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_areas_StoreId",
                schema: "store_management",
                table: "areas",
                column: "StoreId");

            migrationBuilder.CreateIndex(
                name: "IX_audit_log_entries_StoreId_TimestampUtc",
                schema: "audit",
                table: "audit_log_entries",
                columns: new[] { "StoreId", "TimestampUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_audit_log_entries_UserId_TimestampUtc",
                schema: "audit",
                table: "audit_log_entries",
                columns: new[] { "UserId", "TimestampUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_compliance_signatures_StoreId_SignedAtUtc",
                schema: "store_management",
                table: "compliance_signatures",
                columns: new[] { "StoreId", "SignedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_device_bindings_DeviceId",
                schema: "store_management",
                table: "device_bindings",
                column: "DeviceId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_device_bindings_EquipmentId",
                schema: "store_management",
                table: "device_bindings",
                column: "EquipmentId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_devices_ConnectionState_LastSeenAtUtc",
                schema: "iot_device_management",
                table: "devices",
                columns: new[] { "ConnectionState", "LastSeenAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_devices_OwnerUserId_StoreId",
                schema: "iot_device_management",
                table: "devices",
                columns: new[] { "OwnerUserId", "StoreId" });

            migrationBuilder.CreateIndex(
                name: "IX_devices_SerialNumber",
                schema: "iot_device_management",
                table: "devices",
                column: "SerialNumber",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_devices_StoreId",
                schema: "iot_device_management",
                table: "devices",
                column: "StoreId");

            migrationBuilder.CreateIndex(
                name: "IX_energy_reports_ExpiresAtUtc",
                schema: "analytics",
                table: "energy_reports",
                column: "ExpiresAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_energy_reports_StoreId_GeneratedAtUtc",
                schema: "analytics",
                table: "energy_reports",
                columns: new[] { "StoreId", "GeneratedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_equipment_AreaId",
                schema: "store_management",
                table: "equipment",
                column: "AreaId");

            migrationBuilder.CreateIndex(
                name: "IX_maintenance_certificates_EquipmentId_CertificationNumber",
                schema: "store_management",
                table: "maintenance_certificates",
                columns: new[] { "EquipmentId", "CertificationNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_maintenance_certificates_ExpiresAtUtc",
                schema: "store_management",
                table: "maintenance_certificates",
                column: "ExpiresAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_maintenance_certificates_StoreId_ExpiresAtUtc",
                schema: "store_management",
                table: "maintenance_certificates",
                columns: new[] { "StoreId", "ExpiresAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_measurements_BindingId_CapturedAtUtc",
                schema: "store_management",
                table: "measurements",
                columns: new[] { "BindingId", "CapturedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_notification_preferences_StoreId",
                schema: "store_management",
                table: "notification_preferences",
                column: "StoreId");

            migrationBuilder.CreateIndex(
                name: "IX_ohs_reports_StoreId_GeneratedAtUtc",
                schema: "store_management",
                table: "ohs_reports",
                columns: new[] { "StoreId", "GeneratedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_panel_pause_sessions_StoreId_StartedAtUtc",
                schema: "store_management",
                table: "panel_pause_sessions",
                columns: new[] { "StoreId", "StartedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "i_x_refresh_tokens_token_hash",
                schema: "iam",
                table: "refresh_tokens",
                column: "token_hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "i_x_refresh_tokens_user_id",
                schema: "iam",
                table: "refresh_tokens",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "IX_shift_handover_logs_StoreId_RecordedAtUtc",
                schema: "store_management",
                table: "shift_handover_logs",
                columns: new[] { "StoreId", "RecordedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "i_x_sp_contact_requests_email_received_at_utc",
                schema: "subscriptions",
                table: "sp_contact_requests",
                columns: new[] { "email", "received_at_utc" });

            migrationBuilder.CreateIndex(
                name: "i_x_sp_contact_requests_received_at_utc",
                schema: "subscriptions",
                table: "sp_contact_requests",
                column: "received_at_utc");

            migrationBuilder.CreateIndex(
                name: "ix_sp_payment_records_subscription",
                schema: "subscriptions",
                table: "sp_payment_records",
                column: "subscription_id");

            migrationBuilder.CreateIndex(
                name: "uix_sp_payment_records_invoice",
                schema: "subscriptions",
                table: "sp_payment_records",
                column: "stripe_invoice_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_sp_subscriptions_status",
                schema: "subscriptions",
                table: "sp_subscriptions",
                column: "status");

            migrationBuilder.CreateIndex(
                name: "ix_sp_subscriptions_stripe_cust",
                schema: "subscriptions",
                table: "sp_subscriptions",
                column: "stripe_customer_id");

            migrationBuilder.CreateIndex(
                name: "ix_sp_subscriptions_stripe_sub",
                schema: "subscriptions",
                table: "sp_subscriptions",
                column: "stripe_subscription_id");

            migrationBuilder.CreateIndex(
                name: "uix_sp_subscriptions_profile",
                schema: "subscriptions",
                table: "sp_subscriptions",
                column: "profile_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "uix_sp_subscriptions_user",
                schema: "subscriptions",
                table: "sp_subscriptions",
                column: "user_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_staff_shift_assignments_StoreId_StartsAtUtc_EndsAtUtc",
                schema: "store_management",
                table: "staff_shift_assignments",
                columns: new[] { "StoreId", "StartsAtUtc", "EndsAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_store_energy_budgets_StoreId_Year_Month",
                schema: "analytics",
                table: "store_energy_budgets",
                columns: new[] { "StoreId", "Year", "Month" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_store_opening_hours_StoreId_DayOfWeek",
                schema: "analytics",
                table: "store_opening_hours",
                columns: new[] { "StoreId", "DayOfWeek" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_stores_OwnerUserId_Id",
                schema: "store_management",
                table: "stores",
                columns: new[] { "OwnerUserId", "Id" });

            migrationBuilder.CreateIndex(
                name: "i_x_users_email",
                schema: "iam",
                table: "users",
                column: "email",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_weekly_safety_checklists_StoreId_WeekStartDate",
                schema: "store_management",
                table: "weekly_safety_checklists",
                columns: new[] { "StoreId", "WeekStartDate" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "alert_dispatches",
                schema: "alert_management");

            migrationBuilder.DropTable(
                name: "audit_log_entries",
                schema: "audit");

            migrationBuilder.DropTable(
                name: "compliance_signatures",
                schema: "store_management");

            migrationBuilder.DropTable(
                name: "energy_reports",
                schema: "analytics");

            migrationBuilder.DropTable(
                name: "equipment_protocols",
                schema: "store_management");

            migrationBuilder.DropTable(
                name: "maintenance_certificates",
                schema: "store_management");

            migrationBuilder.DropTable(
                name: "notification_preferences",
                schema: "store_management");

            migrationBuilder.DropTable(
                name: "ohs_reports",
                schema: "store_management");

            migrationBuilder.DropTable(
                name: "outbox_messages",
                schema: "platform");

            migrationBuilder.DropTable(
                name: "panel_pause_sessions",
                schema: "store_management");

            migrationBuilder.DropTable(
                name: "pending_cloudinary_deletions",
                schema: "platform");

            migrationBuilder.DropTable(
                name: "profiles",
                schema: "profiles");

            migrationBuilder.DropTable(
                name: "refresh_tokens",
                schema: "iam");

            migrationBuilder.DropTable(
                name: "shift_handover_logs",
                schema: "store_management");

            migrationBuilder.DropTable(
                name: "sp_contact_requests",
                schema: "subscriptions");

            migrationBuilder.DropTable(
                name: "sp_payment_records",
                schema: "subscriptions");

            migrationBuilder.DropTable(
                name: "sp_processed_webhook_events",
                schema: "subscriptions");

            migrationBuilder.DropTable(
                name: "staff_shift_assignments",
                schema: "store_management");

            migrationBuilder.DropTable(
                name: "store_alert_sequences",
                schema: "alert_management");

            migrationBuilder.DropTable(
                name: "store_energy_budgets",
                schema: "analytics");

            migrationBuilder.DropTable(
                name: "store_opening_hours",
                schema: "analytics");

            migrationBuilder.DropTable(
                name: "users",
                schema: "iam");

            migrationBuilder.DropTable(
                name: "weekly_safety_checklists",
                schema: "store_management");

            migrationBuilder.DropTable(
                name: "alerts",
                schema: "alert_management");

            migrationBuilder.DropTable(
                name: "sp_subscriptions",
                schema: "subscriptions");

            migrationBuilder.DropTable(
                name: "measurements",
                schema: "store_management");

            migrationBuilder.DropTable(
                name: "device_bindings",
                schema: "store_management");

            migrationBuilder.DropTable(
                name: "devices",
                schema: "iot_device_management");

            migrationBuilder.DropTable(
                name: "equipment",
                schema: "store_management");

            migrationBuilder.DropTable(
                name: "areas",
                schema: "store_management");

            migrationBuilder.DropTable(
                name: "stores",
                schema: "store_management");
        }
    }
}
