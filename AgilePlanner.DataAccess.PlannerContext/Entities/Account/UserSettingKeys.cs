namespace AgilePlanner.DataAccess.PlannerContext.Entities.Account;

/// <summary>
/// The keys a <see cref="UserSetting"/> may carry.
/// </summary>
/// <remarks>
/// Constants rather than an enum, because the column is a string that gets persisted. An enum member
/// renamed in code would silently orphan every row stored under its old name; here the stored string
/// is the declared one, and changing it is visibly a data migration.
/// </remarks>
public static class UserSettingKeys
{
    /// <summary>
    /// A BCP 47 tag from the deployment's supported locales, e.g. "en-US".
    /// </summary>
    public const string Locale = "locale";
}
