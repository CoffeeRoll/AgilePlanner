using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Text.RegularExpressions;
using static AgilePlanner.ApiService.Repositories.Search.CardExpressions;

namespace AgilePlanner.ApiService.Repositories.Search
{
    /// <summary>
    /// How a plugin field's stored text is read when it is compared or sorted.
    /// </summary>
    /// <remarks>
    /// Plugin values are stored as text whatever their declared type, and are never rewritten
    /// (Specs/AdvancedSearch.md D6). A value that does not read as its type still matches by its
    /// text and counts for <c>has:</c>; it just takes no part in comparisons.
    /// </remarks>
    public enum PluginValueType
    {
        /// <summary>
        /// Words, matched by "contains", ignoring case.
        /// </summary>
        Text,

        /// <summary>
        /// A number in invariant form, such as <c>12.5</c>.
        /// </summary>
        Number,

        /// <summary>
        /// An ISO day, such as <c>2026-10-29</c>.
        /// </summary>
        Day,

        /// <summary>
        /// One of a select's options, ranked in the order the plugin declares (or as listed, for
        /// sorting a select that is not a scale).
        /// </summary>
        Option,
    }

    /// <summary>
    /// One field a plugin declared, where a card stores it: <c>PluginState[Section][Key]</c>.
    /// </summary>
    /// <remarks>
    /// Made for each search, since which projects it applies in depends on what the search reads.
    /// </remarks>
    public sealed class PluginField : CardSearchField
    {
        /// <param name="section">The contributor key the plugin's values are stored under.</param>
        /// <param name="key">The field's key within that section, as declared.</param>
        /// <param name="readAs">How the stored text is read.</param>
        /// <param name="options">A select's options, lowest first: the order it compares and sorts in.
        /// Empty for every other type.</param>
        /// <param name="projectIds">The projects where the plugin is enabled. Everywhere else the
        /// field counts as empty, so a search shows nothing a disabled plugin's fields would not.</param>
        public PluginField(
            string section,
            string key,
            PluginValueType readAs,
            IReadOnlyList<string> options,
            IReadOnlyCollection<long> projectIds)
            : base($"{section}.{key}", Reading(c => c.PluginState), Reading(c => c.ProjectId))
        {
            Section = section;
            Key = key;
            ReadAs = readAs;
            Options = options;
            ProjectIds = projectIds;
        }

        public string Section { get; }

        public string Key { get; }

        public PluginValueType ReadAs { get; }

        public IReadOnlyList<string> Options { get; }

        public IReadOnlyCollection<long> ProjectIds { get; }

        /// <summary>
        /// Where an option ranks, ignoring case, for comparisons and sorting. Null for text that is
        /// none of the options, such as one the plugin has since renamed.
        /// </summary>
        public int? Rank(string value)
        {
            for (var i = 0; i < Options.Count; i++)
            {
                if (string.Equals(Options[i], value, StringComparison.OrdinalIgnoreCase))
                {
                    return i;
                }
            }
            return null;
        }

        /// <summary>
        /// The test, only in the projects where the plugin is enabled. Everywhere else the field
        /// counts as empty, which a negated clause then matches, as it would any empty field.
        /// </summary>
        public override Expression<Func<Card, bool>> Compile(
            SearchOperator op, IReadOnlyList<object> values, ApplicationDbContext db)
        {
            var projects = ProjectIds.ToList();
            return And(c => projects.Contains(c.ProjectId), Test(op, values, db.Database.IsNpgsql()));
        }

        /// <summary>
        /// Numbers numerically, days as days, a select's options by rank. Text that does not read as
        /// the type sorts with the empty values, last, and so does every card in a project where the
        /// plugin is off.
        /// </summary>
        public override IOrderedQueryable<Card> Order(
            IQueryable<Card> query, bool first, bool descending, ApplicationDbContext db)
        {
            var jsonb = db.Database.IsNpgsql();
            var projects = ProjectIds.ToList();
            Expression<Func<Card, bool>> enabled = c => projects.Contains(c.ProjectId);
            return ReadAs switch
            {
                PluginValueType.Number => EmptyLast(query, first, Gated(enabled, StoredNumber(jsonb)), descending),
                PluginValueType.Option => EmptyLast(query, first, Gated(enabled, OptionRank(jsonb)), descending),
                PluginValueType.Day => EmptyLast(query, first, Gated(enabled, StoredDay(jsonb)), descending),
                _ => base.Order(query, first, descending, db),
            };
        }

        private Expression<Func<Card, bool>> Test(SearchOperator op, IReadOnlyList<object> values, bool jsonb)
        {
            var text = StoredText(jsonb);
            switch (op)
            {
                case SearchOperator.Has:
                    return On(text, v => v != null && v != "");
                case SearchOperator.Contains:
                    return AnyOf(values.Cast<string>().Select(value =>
                    {
                        var lowered = value.ToLowerInvariant();
                        return On(text, v => v != null && v.ToLower().Contains(lowered));
                    }));
                case SearchOperator.In:
                {
                    // Matched as names are, ignoring case. A number also matches any stored text
                    // that reads as the same number, so 12.5 finds "12.50".
                    var names = values.OfType<string>().Select(v => v.ToLowerInvariant()).ToList();
                    var numbers = values.OfType<decimal>().ToList();
                    var byText = On(text, v => v != null && names.Contains(v.ToLower()));
                    return numbers.Count == 0
                        ? byText
                        : Or(byText, On(StoredNumber(jsonb), n => n != null && numbers.Contains(n.Value)));
                }
            }

            // A comparison: only stored text that reads as the field's type takes part.
            return ReadAs switch
            {
                PluginValueType.Number => Ordered(op, values, StoredNumber(jsonb)),
                PluginValueType.Option => Ordered(op, values, OptionRank(jsonb)),
                PluginValueType.Day => Days(op, values, StoredDay(jsonb)),
                _ => throw Unsupported(op),
            };
        }

        /// <summary>
        /// ISO days compared as text, which is date order for text in that one form.
        /// </summary>
        private Expression<Func<Card, bool>> Days(SearchOperator op, IReadOnlyList<object> values, Expression<Func<Card, string?>> day)
        {
            var first = (string)values[0];
            var last = (string)values[^1];
            return op switch
            {
                SearchOperator.GreaterThan => On(day, d => d != null && string.Compare(d, first) > 0),
                SearchOperator.GreaterOrEqual => On(day, d => d != null && string.Compare(d, first) >= 0),
                SearchOperator.LessThan => On(day, d => d != null && string.Compare(d, first) < 0),
                SearchOperator.LessOrEqual => On(day, d => d != null && string.Compare(d, first) <= 0),
                SearchOperator.Between => On(day, d => d != null && string.Compare(d, first) >= 0 && string.Compare(d, last) <= 0),
                _ => throw Unsupported(op),
            };
        }

        /// <summary>
        /// The stored text, or null. On PostgreSQL this is
        /// <c>"PluginState" -&gt; 'section' -&gt;&gt; 'key'</c>, which is null for anything missing;
        /// elsewhere the provider runs queries in .NET, and <see cref="PluginValues"/> reads it.
        /// </summary>
        private Expression<Func<Card, string?>> StoredText(bool jsonb)
        {
            var section = Section;
            var key = Key;
            return jsonb
                ? c => c.PluginState!.RootElement.GetProperty(section).GetProperty(key).GetString()
                : c => PluginValues.Read(c.PluginState, section, key);
        }

        /// <summary>
        /// The number the stored text reads as, or null. A guarded cast: the CASE casts only text
        /// that already has a number's form, so no stored value can make the query fail.
        /// </summary>
        private Expression<Func<Card, decimal?>> StoredNumber(bool jsonb) => jsonb
            ? Map(StoredText(jsonb), v => v != null && Regex.IsMatch(v, PluginValues.NumberPattern) ? Convert.ToDecimal(v) : (decimal?)null)
            : Map(StoredText(jsonb), v => PluginValues.Number(v));

        /// <summary>
        /// The stored text when it is an ISO day, or null.
        /// </summary>
        private Expression<Func<Card, string?>> StoredDay(bool jsonb) =>
            Map(StoredText(jsonb), v => v != null && Regex.IsMatch(v, PluginValues.DayPattern) ? v : null);

        /// <summary>
        /// Where the stored text ranks among the options (<see cref="Rank"/>), or null when it is
        /// none of them.
        /// </summary>
        private Expression<Func<Card, int?>> OptionRank(bool jsonb)
        {
            var text = StoredText(jsonb);
            var lowered = Expression.Call(text.Body, nameof(string.ToLower), System.Type.EmptyTypes);
            Expression rank = Expression.Constant(null, typeof(int?));
            foreach (var option in Options.Reverse())
            {
                rank = Expression.Condition(
                    Expression.Equal(lowered, Expression.Constant(option.ToLowerInvariant())),
                    Expression.Constant(Rank(option), typeof(int?)),
                    rank);
            }
            var known = Expression.Condition(
                Expression.NotEqual(text.Body, Expression.Constant(null, typeof(string))),
                rank,
                Expression.Constant(null, typeof(int?)));
            return Expression.Lambda<Func<Card, int?>>(known, text.Parameters);
        }
    }
}
