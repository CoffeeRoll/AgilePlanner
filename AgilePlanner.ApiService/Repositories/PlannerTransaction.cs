using AgilePlanner.DataAccess.PlannerContext.Data;
using Microsoft.EntityFrameworkCore;
using System;
using System.Runtime.ExceptionServices;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories;

/// <summary>
/// Runs one service operation as one database transaction: everything it saves lands, or none of
/// it does.
/// </summary>
/// <remarks>
/// A repository method saves as soon as it is called, so an operation that calls several used to
/// commit several times. Creating a card saved the card, then a sprint scope event, then what a
/// plugin hook returned, then the epic it reopened, and a failure between any two left the
/// earlier ones in place.
///
/// Three things about how it runs:
///
/// <list type="bullet">
/// <item>
/// An operation that starts inside another joins it. Deleting a card deletes its subtasks, each
/// through the same method, and the whole of that is one transaction.
/// </item>
/// <item>
/// Nothing inside is tried again. The API's database connection is set up to retry a statement
/// that fails for a passing reason, and it would retry this whole block the same way, running the
/// operation's code a second time over a context that still holds what the first run changed. So
/// a failure here is caught, the transaction is abandoned, and the failure is thrown again once
/// the retry logic can no longer see it. The request fails, and leaves nothing behind.
/// </item>
/// <item>
/// A provider with no transactions runs the operation as it is. That is the in-memory provider
/// most tests use, where there is nothing to roll back to.
/// </item>
/// </list>
/// </remarks>
public sealed class PlannerTransaction(ApplicationDbContext _db)
{
    public async Task<T> RunAsync<T>(Func<Task<T>> operation)
    {
        if (_db.Database.CurrentTransaction is not null || !_db.Database.IsRelational())
        {
            return await operation();
        }

        var result = default(T)!;
        ExceptionDispatchInfo? failure = null;

        // The strategy has to be the one to start the transaction: with retries configured, EF
        // Core refuses a transaction begun outside it.
        await _db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            await using var transaction = await _db.Database.BeginTransactionAsync();
            try
            {
                result = await operation();
                await transaction.CommitAsync();
            }
            catch (Exception ex)
            {
                // Leaving this block without committing rolls the transaction back.
                failure = ExceptionDispatchInfo.Capture(ex);
            }
        });

        failure?.Throw();
        return result;
    }

    public Task RunAsync(Func<Task> operation) => RunAsync(async () =>
    {
        await operation();
        return true;
    });
}
