using System;

namespace AgilePlanner.DataAccess.PlannerContext.Entities.Account;

/// <summary>
/// A system-level key/value setting (e.g. "plugin:MyPlugin:enabled" = "false"),
/// managed by system administrators on the System settings page.
/// </summary>
public class SystemSetting
{
    public long Id { get; set; }
    public string Key { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
    public DateTime UpdatedAt { get; set; }
    public string UpdatedByName { get; set; } = string.Empty;
}
