using Eleven.Domain.Common;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using System.Data;

namespace Eleven.Infrastructure.Catalog.Admissions;

internal static class AdmissionTransaction
{
    internal static IQueryable<Guid> ActiveStudents(this ElevenDbContext db) =>
        from u in db.Users
        join membership in db.UserRoles on u.Id equals membership.UserId
        join role in db.Roles on membership.RoleId equals role.Id
        where u.IsActive && role.Name == Domain.Constants.Roles.Student
        select u.Id;

    // One transaction-owned SQL lock orders multi-seat purchases, quota edits, cash and expiry across API replicas.
    internal static Task LockAsync(this ElevenDbContext db, CancellationToken ct) =>
        db.Database.ExecuteSqlRawAsync("""
            DECLARE @result int;
            EXEC @result = sys.sp_getapplock @Resource = 'Eleven.Admissions', @LockMode = 'Exclusive',
                @LockOwner = 'Transaction', @LockTimeout = 15000;
            IF @result < 0 THROW 51001, 'Admissions.Busy', 1;
            """, ct);

    internal static async Task<Result<T>> WriteAsync<T>(this ElevenDbContext db, Func<Task<Result<T>>> work, CancellationToken ct)
    {
        try
        {
            return await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
            {
                db.ChangeTracker.Clear();
                await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
                await db.LockAsync(ct);
                var result = await work();
                if (result.IsSuccess)
                {
                    await db.SaveChangesAsync(ct);
                    await tx.CommitAsync(ct);
                }
                return result;
            });
        }
        catch (DbUpdateConcurrencyException)
        {
            return Error.Conflict("Admission.Stale", "");
        }
        catch (Microsoft.Data.SqlClient.SqlException ex) when (ex.Number == 51001)
        {
            return Error.Conflict("Admission.Busy", "");
        }
    }
}
