using Hampcoders.Electrolink.API.IAM.Infrastructure.Auditing;

namespace Electrolink.Backend.UnitTests.IAM.Infrastructure;

public class AuditRouteCatalogTests
{
    [Theory]
    [InlineData("PUT", "api/v1/stores/{storeId}/areas/{areaId}/equipment/{equipmentId}/thresholds", "THRESHOLD_UPDATED", "CONFIGURATION", "equipmentId")]
    [InlineData("POST", "api/v1/alerts/{alertId}/resolve", "ALERT_RESOLVED", "ALERTS", "alertId")]
    [InlineData("POST", "api/v1/workers/me/alerts/{alertId}/acknowledge", "ALERT_ACKNOWLEDGED", "ALERTS", "alertId")]
    [InlineData("POST", "api/v1/workers/me/panel-pause", "PANEL_PAUSED", "OPERATIONS", null)]
    [InlineData("POST", "api/v1/stores/{storeId}/panel/pause", "PANEL_PAUSED", "OPERATIONS", null)]
    [InlineData("DELETE", "api/v1/stores/{storeId}/areas/{areaId}/equipment/{equipmentId}/device-binding", "SENSOR_UNBOUND", "CONFIGURATION", "equipmentId")]
    [InlineData("POST", "api/v1/stores/{storeId}/workers", "WORKER_CREATED", "SECURITY", null)]
    [InlineData("POST", "api/v1/stores/{storeId}/compliance/checklists", "COMPLIANCE_SUBMITTED", "COMPLIANCE", null)]
    [InlineData("GET", "api/v1/stores/{storeId}/compliance/reports/{reportId}/download", "REPORT_EXPORTED", "COMPLIANCE", "reportId")]
    [InlineData("POST", "api/v1/stores/{storeId}/compliance/inspectors", "INSPECTOR_CREATED", "COMPLIANCE", null)]
    [InlineData("PUT", "api/v1/stores/{storeId}/compliance/inspectors/{inspectorId}", "INSPECTOR_UPDATED", "COMPLIANCE", "inspectorId")]
    [InlineData("DELETE", "api/v1/stores/{storeId}/compliance/inspectors/{inspectorId}", "INSPECTOR_DELETED", "COMPLIANCE", "inspectorId")]
    public void Describe_WithKnownEndpoint_ReturnsItsBusinessEvent(string method, string template, string eventType, string category, string? key)
    {
        // Act
        var description = AuditRouteCatalog.Describe(method, template);

        // Assert
        Assert.Equal((eventType, category, key), (description.EventType, description.Category, description.TargetRouteKey));
    }

    [Theory]
    [InlineData("POST", "api/v1/stores/{storeId}/areas", "AREA_CREATED", "Area")]
    [InlineData("DELETE", "api/v1/stores/{storeId}/technicians/{technicianId}", "TECHNICIAN_DELETED", "Technician")]
    [InlineData("PATCH", "api/v1/stores/{storeId}/areas/{areaId}/equipment/{equipmentId}", "EQUIPMENT_UPDATED", "Equipment")]
    public void Describe_WithGenericCrudEndpoint_DerivesTheEventFromTheResource(string method, string template, string eventType, string target)
    {
        // Act
        var description = AuditRouteCatalog.Describe(method, template);

        // Assert
        Assert.Equal((eventType, target), (description.EventType, description.TargetType));
    }

    [Fact]
    public void Describe_WithPlainRead_IsHttpReadCategory()
    {
        // Act
        var description = AuditRouteCatalog.Describe("GET", "api/v1/stores/{storeId}/alerts");

        // Assert
        Assert.Equal(("RESOURCE_READ", "HTTP_READ"), (description.EventType, description.Category));
    }
}
