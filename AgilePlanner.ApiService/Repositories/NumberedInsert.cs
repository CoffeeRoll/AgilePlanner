using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities;
using Microsoft.EntityFrameworkCore;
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
/// the same moment would read the same value, so the read is made holding the project's row: a
/// second request numbering in the same project waits until the first one's transaction ends, and
/// then reads a highest that counts what the first one saved. However many arrive at once, each
/// gets the next number, in turn. The unique index on project and number stays, and refuses a
/// duplicate from anything that numbers a row some other way.
/// </remarks>
internal static class NumberedInsert
{
    /// <param name="context">The context the rows are saved through.</param>
    /// <param name="rows">New rows, all of one project. They are numbered in this order.</param>
    /// <param name="highest">Reads the highest number the project has had, deleted rows counted.</param>
    public static Task SaveAsync<T>(ApplicationDbContext context, IReadOnlyList<T> rows, Func<Task<int>> highest)
        where T : class, INumberedInProject
    {
        if (rows.Count == 0)
        {
            return Task.CompletedTask;
        }

        // The hold lasts as long as the transaction it is taken in. Inside the caller's, the
        // numbers stay taken until the caller commits, which is what keeps the next request from
        // reading past them; with no transaction open, this opens one around the read and the save.
        return new PlannerTransaction(context).RunAsync(async () =>
        {
            await HoldProjectAsync(context, rows[0].ProjectId);
            var number = await highest();
            foreach (var row in rows)
            {
                row.Number = ++number;
            }
            await context.Set<T>().AddRangeAsync(rows);
            await context.SaveChangesAsync();
        });
    }

    /// <summary>
    /// Locks the project's row until the transaction ends, so that nobody else numbers in it
    /// meanwhile.
    /// </summary>
    /// <remarks>
    /// <c>FOR NO KEY UPDATE</c> rather than <c>FOR UPDATE</c>. Inserting any row that refers to the
    /// project takes a key-share lock on the project's row, which <c>FOR UPDATE</c> waits for and
    /// this does not. An import adds its sprints before its cards, so two imports into one project
    /// under <c>FOR UPDATE</c> would each wait for the other. This waits only for other numbering
    /// and for a change to the project itself.
    /// </remarks>
    private static async Task HoldProjectAsync(ApplicationDbContext context, long projectId)
    {
        if (!context.Database.IsRelational())
        {
            // The in-memory provider most tests use has no locks, and nothing to wait for.
            return;
        }
        await context.Database.ExecuteSqlAsync(
            $"""SELECT 1 FROM "Projects" WHERE "Id" = {projectId} FOR NO KEY UPDATE""");
    }
}
