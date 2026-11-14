using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories;

/// <summary>
/// Saves new rows that are numbered within their project, and is the one place such a row is
/// given its number.
/// </summary>
/// <remarks>
/// A number is "the highest the project has had, plus one". Two requests that read the highest at
/// the same moment read the same value, and the table's unique index refuses the second insert.
/// That refusal is expected, so it is retried here: read again, number again, save again.
/// </remarks>
internal static class NumberedInsert
{
    /// <summary>
    /// How many times a set of new rows is numbered before giving up. Each failed attempt means
    /// another request created a row in the same project in the same instant, so more than two in
    /// a row is already unusual.
    /// </summary>
    internal const int MaxAttempts = 5;

    /// <param name="context">The context the rows are saved through.</param>
    /// <param name="rows">New rows, all of one project. They are numbered in this order.</param>
    /// <param name="highest">Reads the highest number the project has had, deleted rows counted.</param>
    /// <param name="numberIndex">The unique index on project and number, by its database name.</param>
    public static async Task SaveAsync<T>(
        ApplicationDbContext context, IReadOnlyList<T> rows, Func<Task<int>> highest, string numberIndex)
        where T : class, INumberedInProject
    {
        if (rows.Count == 0)
        {
            return;
        }
        await context.Set<T>().AddRangeAsync(rows);
        for (var attempt = 1; ; attempt++)
        {
            var number = await highest();
            foreach (var row in rows)
            {
                row.Number = ++number;
            }
            try
            {
                await context.SaveChangesAsync();
                return;
            }
            catch (DbUpdateException ex) when (attempt < MaxAttempts && IsNumberTaken(ex, numberIndex))
            {
                // Another row took one of these numbers between the read and the insert. Nothing
                // was saved and the rows are still waiting to be inserted, so the loop numbers
                // them again from what the project has now.
            }
        }
    }

    /// <summary>
    /// Whether a save was refused because a number was already taken, as opposed to anything else
    /// a save can be refused for.
    /// </summary>
    private static bool IsNumberTaken(DbUpdateException ex, string numberIndex) =>
        ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } refusal
        && refusal.ConstraintName == numberIndex;
}
