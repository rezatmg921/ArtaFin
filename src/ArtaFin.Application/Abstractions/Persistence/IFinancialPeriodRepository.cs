using ArtaFin.Domain.Finance;

namespace ArtaFin.Application.Abstractions.Persistence;

public interface IFinancialPeriodRepository
{
    Task<IReadOnlyList<FinancialPeriod>> GetAllAsync(Guid financialBookId, CancellationToken cancellationToken);
    Task<FinancialPeriod?> GetByIdAsync(Guid financialBookId, Guid financialPeriodId, CancellationToken cancellationToken);
    Task<FinancialPeriod?> GetByIdForUpdateAsync(Guid financialBookId, Guid financialPeriodId, CancellationToken cancellationToken);
    Task<bool> HasOverlapAsync(Guid financialBookId, DateOnly startDate, DateOnly endDate, CancellationToken cancellationToken);
    Task<IReadOnlyList<FinancialPeriodEvent>> GetEventsAsync(Guid financialBookId, Guid financialPeriodId, CancellationToken cancellationToken);
    Task AddAsync(FinancialPeriod period, CancellationToken cancellationToken);
    Task AddEventAsync(FinancialPeriodEvent periodEvent, CancellationToken cancellationToken);
}
