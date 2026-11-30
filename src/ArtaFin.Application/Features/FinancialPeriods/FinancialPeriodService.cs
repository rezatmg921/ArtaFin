using ArtaFin.Application.Abstractions.Persistence;
using ArtaFin.Application.Abstractions.Security;
using ArtaFin.Application.Features.FinancialBooks.InviteMember;
using ArtaFin.Domain.Finance;

namespace ArtaFin.Application.Features.FinancialPeriods;

public sealed class FinancialPeriodService(
    ICurrentUser currentUser,
    IFinancialBookRepository financialBookRepository,
    IFinancialPeriodRepository periodRepository,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
{
    public async Task<IReadOnlyList<FinancialPeriodResult>> GetAllAsync(Guid financialBookId, CancellationToken cancellationToken)
    {
        await EnsureCanReadAsync(financialBookId, cancellationToken);
        var periods = await periodRepository.GetAllAsync(financialBookId, cancellationToken);
        return periods.Select(ToResult).ToArray();
    }

    public async Task<IReadOnlyList<FinancialPeriodEventResult>> GetEventsAsync(Guid financialBookId, Guid financialPeriodId, CancellationToken cancellationToken)
    {
        await EnsureCanReadAsync(financialBookId, cancellationToken);
        if (await periodRepository.GetByIdForUpdateAsync(financialBookId, financialPeriodId, cancellationToken) is null)
            throw new FinancialPeriodNotFoundException();
        var events = await periodRepository.GetEventsAsync(financialBookId, financialPeriodId, cancellationToken);
        return events.Select(item => new FinancialPeriodEventResult(item.Id, item.EventType.ToString(), item.PerformedByUserId, item.OccurredAt, item.Reason)).ToArray();
    }

    public async Task<FinancialPeriodResult> CreateAsync(Guid financialBookId, string name, DateOnly startDate, DateOnly endDate, CancellationToken cancellationToken)
    {
        await EnsureCanManageAsync(financialBookId, cancellationToken);
        FinancialPeriod? created = null;
        await unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            await unitOfWork.AcquireFinancialBookPeriodLockAsync(financialBookId, token);
            if (await periodRepository.HasOverlapAsync(financialBookId, startDate, endDate, token))
                throw new FinancialPeriodOverlapException();
            created = FinancialPeriod.Create(Guid.NewGuid(), financialBookId, name, startDate, endDate, timeProvider.GetUtcNow());
            await periodRepository.AddAsync(created, token);
            await unitOfWork.SaveChangesAsync(token);
        }, cancellationToken);
        return ToResult(created!);
    }

    public async Task<FinancialPeriodResult> CloseAsync(Guid financialBookId, Guid financialPeriodId, CancellationToken cancellationToken)
    {
        await EnsureCanManageAsync(financialBookId, cancellationToken);
        FinancialPeriod? updated = null;
        await unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            await unitOfWork.AcquireFinancialBookPeriodLockAsync(financialBookId, token);
            var period = await periodRepository.GetByIdForUpdateAsync(financialBookId, financialPeriodId, token)
                ?? throw new FinancialPeriodNotFoundException();
            var now = timeProvider.GetUtcNow();
            period.Close(currentUser.UserId, now);
            await periodRepository.AddEventAsync(FinancialPeriodEvent.Record(Guid.NewGuid(), period,
                FinancialPeriodEventType.Closed, currentUser.UserId, now), token);
            await unitOfWork.SaveChangesAsync(token);
            updated = period;
        }, cancellationToken);
        return ToResult(updated!);
    }

    public async Task<FinancialPeriodResult> ReopenAsync(Guid financialBookId, Guid financialPeriodId, string reason, CancellationToken cancellationToken)
    {
        await EnsureCanManageAsync(financialBookId, cancellationToken);
        FinancialPeriod? updated = null;
        await unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            await unitOfWork.AcquireFinancialBookPeriodLockAsync(financialBookId, token);
            var period = await periodRepository.GetByIdForUpdateAsync(financialBookId, financialPeriodId, token)
                ?? throw new FinancialPeriodNotFoundException();
            var now = timeProvider.GetUtcNow();
            period.Reopen(currentUser.UserId, now, reason);
            await periodRepository.AddEventAsync(FinancialPeriodEvent.Record(Guid.NewGuid(), period,
                FinancialPeriodEventType.Reopened, currentUser.UserId, now, reason), token);
            await unitOfWork.SaveChangesAsync(token);
            updated = period;
        }, cancellationToken);
        return ToResult(updated!);
    }

    private async Task EnsureCanManageAsync(Guid financialBookId, CancellationToken cancellationToken)
    {
        if (financialBookId == Guid.Empty)
            throw new ArgumentException("Financial book id cannot be empty.", nameof(financialBookId));
        var book = await financialBookRepository.GetByIdAsync(financialBookId, cancellationToken);
        if (book is null || !book.IsOwnedBy(currentUser.UserId))
            throw new FinancialBookManagementDeniedException();
    }

    private async Task EnsureCanReadAsync(Guid financialBookId, CancellationToken cancellationToken)
    {
        if (financialBookId == Guid.Empty)
            throw new ArgumentException("Financial book id cannot be empty.", nameof(financialBookId));
        var book = await financialBookRepository.GetByIdAsync(financialBookId, cancellationToken);
        if (book is null)
            throw new FinancialPeriodNotFoundException();
        if (book.IsOwnedBy(currentUser.UserId))
            return;
        var member = await financialBookRepository.GetMemberAsync(financialBookId, currentUser.UserId, cancellationToken);
        if (member is null || !member.IsActiveAt(timeProvider.GetUtcNow()))
            throw new FinancialBookManagementDeniedException();
    }

    private static FinancialPeriodResult ToResult(FinancialPeriod period) => new(
        period.Id, period.FinancialBookId, period.Name, period.StartDate, period.EndDate,
        period.Status.ToString(), period.CreatedAt, period.ClosedAt, period.ClosedByUserId,
        period.ReopenedAt, period.ReopenedByUserId, period.ReopenReason);
}

public sealed record FinancialPeriodResult(Guid Id, Guid FinancialBookId, string Name, DateOnly StartDate,
    DateOnly EndDate, string Status, DateTimeOffset CreatedAt, DateTimeOffset? ClosedAt,
    Guid? ClosedByUserId, DateTimeOffset? ReopenedAt, Guid? ReopenedByUserId, string? ReopenReason);

public sealed record FinancialPeriodEventResult(Guid Id, string EventType, Guid PerformedByUserId,
    DateTimeOffset OccurredAt, string? Reason);

public sealed class FinancialPeriodNotFoundException : Exception { }
public sealed class FinancialPeriodOverlapException : Exception { }
