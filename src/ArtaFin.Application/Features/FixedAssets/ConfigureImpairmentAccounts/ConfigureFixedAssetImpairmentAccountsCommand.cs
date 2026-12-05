using ArtaFin.Application.Abstractions.Persistence;
using ArtaFin.Application.Abstractions.Security;
using ArtaFin.Application.Features.Accounts.CreateAccount;
using ArtaFin.Domain.Common;
using ArtaFin.Domain.Finance;

namespace ArtaFin.Application.Features.FixedAssets.ConfigureImpairmentAccounts;

public sealed record ConfigureFixedAssetImpairmentAccountsCommand(
    Guid FinancialBookId,
    Guid FixedAssetId,
    Guid AccumulatedImpairmentAccountId,
    Guid ImpairmentExpenseAccountId);

public sealed class ConfigureFixedAssetImpairmentAccountsCommandHandler(
    ICurrentUser currentUser,
    IFinancialBookRepository financialBookRepository,
    IAccountRepository accountRepository,
    IFixedAssetRepository fixedAssetRepository,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
{
    public async Task<bool> HandleAsync(
        ConfigureFixedAssetImpairmentAccountsCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command.FinancialBookId == Guid.Empty || command.FixedAssetId == Guid.Empty)
            throw new ArgumentException("Financial book and fixed asset ids are required.");
        if (command.AccumulatedImpairmentAccountId == Guid.Empty || command.ImpairmentExpenseAccountId == Guid.Empty)
            throw new ArgumentException("Both impairment account ids are required.");

        var book = await financialBookRepository.GetByIdAsync(command.FinancialBookId, cancellationToken);
        if (book is null)
            throw new FinancialBookAccessDeniedException();

        var now = timeProvider.GetUtcNow();
        if (!book.IsOwnedBy(currentUser.UserId))
        {
            var member = await financialBookRepository.GetMemberAsync(book.Id, currentUser.UserId, cancellationToken);
            if (member is null || !member.CanCreateAccountsAt(now))
                throw new FinancialBookAccessDeniedException();
        }

        var asset = await fixedAssetRepository.GetForUpdateAsync(book.Id, command.FixedAssetId, cancellationToken);
        if (asset is null)
            return false;

        var accumulated = await GetRequiredAccount(book.Id, command.AccumulatedImpairmentAccountId, cancellationToken);
        var expense = await GetRequiredAccount(book.Id, command.ImpairmentExpenseAccountId, cancellationToken);
        if (accumulated.Type != AccountType.Asset || accumulated.NormalBalance != AccountNormalBalance.Credit)
            throw new DomainException("Accumulated-impairment account must be a credit-normal Asset account.");
        if (expense.Type != AccountType.Expense || expense.NormalBalance != AccountNormalBalance.Debit)
            throw new DomainException("Impairment-expense account must be a debit-normal Expense account.");

        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            await unitOfWork.AcquireFinancialBookPeriodLockAsync(book.Id, ct);
            var existingImpairment = await fixedAssetRepository.GetTotalEventAmountAsync(
                book.Id, asset.Id, FixedAssetEventType.ImpairmentPosted, ct);
            var isSameMapping = asset.AccumulatedImpairmentAccountId == command.AccumulatedImpairmentAccountId &&
                asset.ImpairmentExpenseAccountId == command.ImpairmentExpenseAccountId;
            if (existingImpairment > 0m && !isSameMapping)
                throw new DomainException(
                    "Impairment accounts cannot be changed after impairment has been posted. A reclassification journal is required.");

            asset.ConfigureImpairmentAccounts(
                command.AccumulatedImpairmentAccountId, command.ImpairmentExpenseAccountId);
            await unitOfWork.SaveChangesAsync(ct);
        }, cancellationToken);
        return true;
    }

    private async Task<Account> GetRequiredAccount(
        Guid financialBookId, Guid accountId, CancellationToken cancellationToken)
    {
        var account = await accountRepository.GetByIdAsync(financialBookId, accountId, cancellationToken);
        if (account is null || account.Status != AccountStatus.Active)
            throw new DomainException("Each impairment account must be active and belong to this financial book.");
        return account;
    }
}
