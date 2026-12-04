namespace Hampcoders.Electrolink.API.Analytics.Domain.Model.Compliance;

/// <summary>
///     A person who performs the weekly safety inspection of a store, saved once so every checklist can reuse it.
///     At most one inspector of a store is the default; a checklist that names no inspector uses it. Checklists keep a
///     snapshot of the code and name they were signed with, so editing or deleting an inspector never rewrites history.
/// </summary>
public sealed class ChecklistInspector
{
    public const int MaxPerStore = 50;
    public const int StaffCodeMax = 60;
    public const int FullNameMax = 120;
    public const int JobTitleMax = 120;

    public string Id { get; private set; } = null!;
    public string StoreId { get; private set; } = null!;
    /// <summary>The code the checklist records as <c>inspectorStaffId</c> (DNI, employee code...). Unique per store, case-insensitive.</summary>
    public string StaffCode { get; private set; } = null!;
    /// <summary>Upper-case form of <see cref="StaffCode"/>, used for the uniqueness check.</summary>
    public string StaffCodeKey { get; private set; } = null!;
    public string FullName { get; private set; } = null!;
    public string? JobTitle { get; private set; }
    public bool IsDefault { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }
    private ChecklistInspector() { }

    public static ChecklistInspector Register(string storeId, string staffCode, string fullName, string? jobTitle, bool isDefault, DateTime nowUtc)
    {
        var inspector = new ChecklistInspector { Id = "inspector-" + Guid.NewGuid().ToString("N"), StoreId = storeId, CreatedAtUtc = nowUtc };
        inspector.Apply(staffCode, fullName, jobTitle, isDefault, nowUtc);
        return inspector;
    }

    public void Revise(string staffCode, string fullName, string? jobTitle, bool isDefault, DateTime nowUtc) =>
        Apply(staffCode, fullName, jobTitle, isDefault, nowUtc);

    public void ClearDefault(DateTime nowUtc)
    {
        if (!IsDefault) return;
        IsDefault = false;
        UpdatedAtUtc = nowUtc;
    }

    public static string KeyOf(string staffCode) => (staffCode ?? "").Trim().ToUpperInvariant();

    private void Apply(string staffCode, string fullName, string? jobTitle, bool isDefault, DateTime nowUtc)
    {
        StaffCode = Text(staffCode, 1, StaffCodeMax, "staffCode");
        StaffCodeKey = KeyOf(StaffCode);
        FullName = Text(fullName, 2, FullNameMax, "fullName");
        var title = (jobTitle ?? "").Trim();
        if (title.Length > JobTitleMax) throw new ArgumentException($"jobTitle must contain at most {JobTitleMax} characters.");
        JobTitle = title.Length == 0 ? null : title;
        IsDefault = isDefault;
        UpdatedAtUtc = nowUtc;
    }

    private static string Text(string? value, int min, int max, string field)
    {
        var text = (value ?? "").Trim();
        if (text.Length < min || text.Length > max)
            throw new ArgumentException($"{field} is required and must contain {(min > 1 ? $"between {min} and {max}" : $"at most {max}")} characters.");
        return text;
    }
}
