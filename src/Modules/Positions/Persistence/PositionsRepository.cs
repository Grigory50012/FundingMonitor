using Microsoft.EntityFrameworkCore;

namespace FundingMonitor.Positions.Persistence;

internal sealed class PositionsRepository(IDbContextFactory<PositionsDbContext> contexts)
{
    public async Task<IReadOnlyList<PositionDb>> ListAsync(bool closed, CancellationToken cancellationToken)
    {
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        var query = context.Positions.AsNoTracking()
            .Where(position => closed ? position.ClosedAtUtc != null : position.ClosedAtUtc == null);
        var positions = closed
            ? query.OrderByDescending(position => position.ClosedAtUtc)
            : query.OrderByDescending(position => position.OpenedAtUtc);
        return await positions.ToListAsync(cancellationToken);
    }

    public async Task<PositionDb?> FindAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        return await context.Positions.AsNoTracking().SingleOrDefaultAsync(position => position.Id == id, cancellationToken);
    }

    public async Task AddAsync(PositionDb position, CancellationToken cancellationToken)
    {
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        context.Positions.Add(position);
        await context.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Applies the change to the stored position; null when there is no such position.</summary>
    public async Task<PositionDb?> UpdateAsync(Guid id, Action<PositionDb> change, CancellationToken cancellationToken)
    {
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        var position = await context.Positions.SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (position is null)
            return null;
        change(position);
        await context.SaveChangesAsync(cancellationToken);
        return position;
    }

    public async Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        return await context.Positions.Where(position => position.Id == id).ExecuteDeleteAsync(cancellationToken) > 0;
    }
}
