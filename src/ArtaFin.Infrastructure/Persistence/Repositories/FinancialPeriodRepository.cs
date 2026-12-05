using ArtaFin.Application.Abstractions.Persistence;
using ArtaFin.Domain.Finance;
using Microsoft.EntityFrameworkCore;

namespace ArtaFin.Infrastructure.Persistence.Repositories;

internal sealed class FinancialPeriodRepository(ArtaFinDbContext dbContext) : IFinancialPeriodRepository
{
    public async Task<IReadOnlyList<FinancialPeriod>> GetAllAsync(Guid financialBookId, CancellationToken cancellationToken) =>
        await dbContext.FinancialPeriods.AsNoTracking()
            .Where(period => period.FinancialBookId == financialBookId)
            .OrderBy(period => period.StartDate)
            .ThenBy(period => period.Id)
            .ToListAsync(cancellationToken);

    public Task<FinancialPeriod?> GetByIdAsync(Guid financialBookId, Guid financialPeriodId, CancellationToken cancellationToken) =>
        dbContext.FinancialPeriods.AsNoTracking().SingleOrDefaultAsync(
            period => period.FinancialBookId == financialBookId && period.Id == financialPeriodId,
            cancellationToken);

    public Task<FinancialPeriod?> GetByIdForUpdateAsync(Guid financialBookId, Guid financialPeriodId, CancellationToken cancellationToken) =>
        dbContext.FinancialPeriods
            .FromSqlInterpolated($@"SELECT * FROM [FinancialPeriods] WITH (UPDLOCK, HOLDLOCK)
                WHERE [FinancialBookId] = {financialBookId} AND [Id] = {financialPeriodId}")
            .SingleOrDefaultAsync(cancellationToken);

    public Task<bool> HasOverlapAsync(Guid financialBookId, DateOnly startDate, DateOnly endDate, CancellationToken cancellationToken) =>
        dbContext.FinancialPeriods
            .FromSqlInterpolated($@"SELECT * FROM [FinancialPeriods] WITH (UPDLOCK, HOLDLOCK)
                WHERE [FinancialBookId] = {financialBookId}
                  AND [StartDate] <= {endDate} AND [EndDate] >= {startDate}")
            .AsNoTracking()
            .AnyAsync(cancellationToken);

    public async Task<IReadOnlyList<FinancialPeriodEvent>> GetEventsAsync(Guid financialBookId, Guid financialPeriodId, CancellationToken cancellationToken) =>
        await dbContext.FinancialPeriodEvents.AsNoTracking()
            .Where(item => item.FinancialBookId == financialBookId && item.FinancialPeriodId == financialPeriodId)
            .OrderBy(item => item.OccurredAt)
            .ThenBy(item => item.Id)
            .ToListAsync(cancellationToken);

    public async Task AddAsync(FinancialPeriod period, CancellationToken cancellationToken) =>
        await dbContext.FinancialPeriods.AddAsync(period, cancellationToken);

    public async Task AddEventAsync(FinancialPeriodEvent periodEvent, CancellationToken cancellationToken) =>
        await dbContext.FinancialPeriodEvents.AddAsync(periodEvent, cancellationToken);
}
