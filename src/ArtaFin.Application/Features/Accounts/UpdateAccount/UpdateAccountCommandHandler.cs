using ArtaFin.Application.Abstractions.Persistence;
using ArtaFin.Application.Abstractions.Security;
using ArtaFin.Application.Features.Accounts.CreateAccount;
using ArtaFin.Domain.Finance;
using MediatR;

namespace ArtaFin.Application.Features.Accounts.UpdateAccount;

/// <summary>
/// Renames an account after checking book access and the client's If-Match condition.
/// The database concurrency token protects the interval between the read and the commit.
/// </summary>
public sealed class UpdateAccountCommandHandler(
    ICurrentUser currentUser,
    IFinancialBookRepository financialBookRepository,
    IAccountRepository accountRepository,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
    : IRequestHandler<UpdateAccountCommand, AccountReadSnapshot?>
{
    public async Task<AccountReadSnapshot?> Handle(
        UpdateAccountCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (command.FinancialBookId == Guid.Empty)
            throw new ArgumentException("Financial book id cannot be empty.", nameof(command));
        if (command.AccountId == Guid.Empty)
            throw new ArgumentException("Account id cannot be empty.", nameof(command));

        var book = await financialBookRepository.GetByIdAsync(
            command.FinancialBookId,
            cancellationToken);

        if (book is null)
            throw new FinancialBookAccessDeniedException();

        if (!book.IsOwnedBy(currentUser.UserId))
        {
            var membership = await financialBookRepository.GetMemberAsync(
                book.Id,
                currentUser.UserId,
                cancellationToken);

            if (membership is null ||
                !membership.CanCreateAccountsAt(timeProvider.GetUtcNow()))
            {
                throw new FinancialBookAccessDeniedException();
            }
        }

        AccountReadSnapshot? result = null;
        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            if (command.CashFlowAccountType.HasValue)
                await unitOfWork.AcquireFinancialBookPeriodLockAsync(book.Id, ct);

            // Keep EF's loaded RowVersion as OriginalValue. It will detect a race
            // even when the client supplied multiple acceptable entity tags.
            var snapshot = await accountRepository.GetForUpdateAsync(
                book.Id,
                command.AccountId,
                expectedRowVersion: null,
                ct);
    
            if (snapshot is null)
                return;
    
            if (!command.MatchAny &&
                (command.ExpectedRowVersions is null ||
                 !command.ExpectedRowVersions.Any(expected =>
                     snapshot.RowVersion.AsSpan().SequenceEqual(expected))))
            {
                throw new AccountPreconditionFailedException();
            }
    
            snapshot.Account.Rename(command.Name);
            if (command.BalancePolicy.HasValue)
                snapshot.Account.ChangeBalancePolicy(command.BalancePolicy.Value);
            if (command.CashFlowAccountType.HasValue)
            {
                if (!command.CashFlowClassificationEffectiveFrom.HasValue)
                    throw new ArgumentException(
                        "Cash-flow classification changes require an explicit effective-from accounting date.");
    
                var effectiveFrom = command.CashFlowClassificationEffectiveFrom.Value;
                var today = book.GetAccountingDate(timeProvider.GetUtcNow());
                if (effectiveFrom < today)
                    throw new ArgumentException(
                        "Cash-flow classification cannot be backdated. Use today or a future accounting date.");
    
                var latest = await accountRepository.GetLatestCashFlowClassificationAsync(
                    book.Id, snapshot.Account.Id, ct)
                    ?? AccountCashFlowClassification.Create(
                        snapshot.Account, DateOnly.MinValue, snapshot.Account.CashFlowAccountType,
                        snapshot.Account.CashEquivalentMaturityDays,
                        snapshot.Account.CashEquivalentRiskInsignificant);
    
                var classificationChanged =
                    latest.CashFlowAccountType != command.CashFlowAccountType.Value ||
                    latest.CashEquivalentMaturityDays != command.CashEquivalentMaturityDays ||
                    latest.CashEquivalentRiskInsignificant != command.CashEquivalentRiskInsignificant;
    
                if (classificationChanged)
                    await unitOfWork.EnsureAccountingDateIsOpenAsync(book.Id, effectiveFrom, ct);
    
                if (classificationChanged && effectiveFrom <= latest.EffectiveFrom)
                    throw new ArgumentException(
                        "A cash-flow classification change must be later than the latest effective classification.");
    
                snapshot.Account.ConfigureCashFlowClassification(
                    command.CashFlowAccountType.Value,
                    command.CashEquivalentMaturityDays,
                    command.CashEquivalentRiskInsignificant);
    
                if (classificationChanged)
                {
                    var history = AccountCashFlowClassification.Create(
                        snapshot.Account, effectiveFrom, command.CashFlowAccountType.Value,
                        command.CashEquivalentMaturityDays,
                        command.CashEquivalentRiskInsignificant);
                    await accountRepository.AddCashFlowClassificationAsync(history, ct);
                }
            }
            if (command.FinancingLiabilityType.HasValue)
                snapshot.Account.ConfigureFinancingLiabilityClassification(command.FinancingLiabilityType.Value);
            if (command.BalanceSheetClassification.HasValue)
                snapshot.Account.ConfigureBalanceSheetClassification(command.BalanceSheetClassification.Value);
    
            await unitOfWork.SaveChangesAsync(ct);
    
            // Read the database-generated row version after SaveChanges so the caller
            // receives the new ETag, not the version observed before the update.
            result = await accountRepository.GetReadSnapshotByIdAsync(
                book.Id,
                command.AccountId,
                cancellationToken);
        }, cancellationToken);

        return result;
    }
}
