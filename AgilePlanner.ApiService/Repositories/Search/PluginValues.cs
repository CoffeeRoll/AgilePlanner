using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AgilePlanner.ApiService.Repositories.Search
{
    /// <summary>
    /// What counts as a number and as a day in a plugin's stored text, and the same reading done in
    /// .NET for a provider that runs queries there.
    /// </summary>
    /// <remarks>
    /// PostgreSQL reads plugin state with <c>-&gt;</c> and <c>-&gt;&gt;</c>, which give null for a
    /// missing key or a section that is not an object. The in-memory provider the test suite runs on
    /// evaluates queries in .NET instead, where <see cref="JsonElement.GetProperty(string)"/> throws
    /// for a missing key, so <see cref="CardSearchCompiler"/> gives it these methods, which read the
    /// same values the SQL does.
    /// </remarks>
    public static class PluginValues
    {
        /// <summary>
        /// A number in invariant form: digits, an optional minus sign and decimal point, no grouping.
        /// The form a number input writes, whatever the reader's locale.
        /// </summary>
        public const string NumberPattern = "^-?[0-9]+([.][0-9]+)?$";

        /// <summary>
        /// An ISO day, the form a date input writes. Days in this form sort as text in date order.
        /// </summary>
        public const string DayPattern = "^[0-9]{4}-[0-9]{2}-[0-9]{2}$";

        /// <summary>
        /// The text at <c>state[section][key]</c>, as <c>-&gt;&gt;</c> gives it: a string as is, any
        /// other JSON value as its JSON text, and null for JSON null or anything missing.
        /// </summary>
        public static string? Read(JsonDocument? state, string section, string key)
        {
            if (state is null
                || state.RootElement.ValueKind != JsonValueKind.Object
                || !state.RootElement.TryGetProperty(section, out var values)
                || values.ValueKind != JsonValueKind.Object
                || !values.TryGetProperty(key, out var value))
            {
                return null;
            }
            return value.ValueKind switch
            {
                JsonValueKind.String => value.GetString(),
                JsonValueKind.Null => null,
                _ => value.GetRawText(),
            };
        }

        /// <summary>
        /// The number stored text reads as, or null when it is not one.
        /// </summary>
        public static decimal? Number(string? text) =>
            text is not null
            && Regex.IsMatch(text, NumberPattern)
            && decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number)
                ? number
                : null;
    }
}
