using Microsoft.EntityFrameworkCore;

namespace DataAccessLayer.Bookings;

public sealed class BookingTransactions(IDbContextFactory<ClubDbContext> factory)
{
    public async Task<T> ExecuteAsync<T>(Func<ClubDbContext, Task<T>> command, CancellationToken ct)
    {
        // решение: новый контекст на команду исключает чтение старых сущностей после ожидания блокировки.
        await using var db = await factory.CreateDbContextAsync(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var result = await command(db);
        if (db.ChangeTracker.HasChanges())
            await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return result;
    }
}
