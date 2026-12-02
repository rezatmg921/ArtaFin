using ArtaFin.Application.Abstractions.Persistence;
using ArtaFin.Application.Abstractions.Security;
using ArtaFin.Application.Features.Accounts.CreateAccount;
using ArtaFin.Domain.Finance;

namespace ArtaFin.Application.Features.FixedAssets.CreateFixedAsset;

public sealed class CreateFixedAssetCommandHandler(
    ICurrentUser currentUser,
    IFinancialBookRepository financialBookRepository,
    IAccountRepository accountRepository,
    IFixedAssetRepository fixedAssetRepository,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
{
    public async Task<Guid> HandleAsync(CreateFixedAssetCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command.FinancialBookId == Guid.Empty)
            throw new ArgumentException("Financial book id cannot be empty.", nameof(command));

        var book = await financialBookRepository.GetByIdAsync(command.FinancialBookId, cancellationToken);
        if (book is null)
            throw new FinancialBookAccessDeniedException();

        var now = timeProvider.GetUtcNow();
        if (!book.IsOwnedBy(currentUser.UserId))
        {
            var membership = await financialBookRepository.GetMemberAsync(book.Id, currentUser.UserId, cancellationToken);
            if (membership is null || !membership.CanCreateAccountsAt(now))
                throw new FinancialBookAccessDeniedException();
        }

        var currency = Currency.FromCode(command.Currency);
        if (!string.Equals(currency.Code, book.BaseCurrency.Code, StringComparison.Ordinal))
            throw new ArgumentException("Fixed asset currency must match the financial book base currency.");

        var cost = await GetRequiredAccount(command.CostAccountId, book.Id, cancellationToken);
        var accumulated = await GetRequiredAccount(command.AccumulatedDepreciationAccountId, book.Id, cancellationToken);
        var expense = await GetRequiredAccount(command.DepreciationExpenseAccountId, book.Id, cancellationToken);
        if (cost.Type != AccountType.Asset || cost.NormalBalance != AccountNormalBalance.Debit)
            throw new FixedAssetAccountInvalidException("Cost account must be a debit-normal Asset account.");
        if (accumulated.Type != AccountType.Asset || accumulated.NormalBalance != AccountNormalBalance.Credit)
            throw new FixedAssetAccountInvalidException("Accumulated-depreciation account must be a credit-normal contra-asset account.");
        if (expense.Type != AccountType.Expense || expense.NormalBalance != AccountNormalBalance.Debit)
            throw new FixedAssetAccountInvalidException("Depreciation-expense account must be a debit-normal Expense account.");

        if (command.AccumulatedImpairmentAccountId.HasValue != command.ImpairmentExpenseAccountId.HasValue)
            throw new FixedAssetAccountInvalidException("Accumulated-impairment and impairment-expense accounts must be configured together.");
        if (command.AccumulatedImpairmentAccountId is Guid impairmentReserveId)
        {
            var impairmentReserve = await GetRequiredAccount(impairmentReserveId, book.Id, cancellationToken);
            if (impairmentReserve.Type != AccountType.Asset || impairmentReserve.NormalBalance != AccountNormalBalance.Credit)
                throw new FixedAssetAccountInvalidException("Accumulated-impairment account must be a credit-normal contra-asset account.");
        }
        if (command.ImpairmentExpenseAccountId is Guid impairmentExpenseId)
        {
            var impairmentExpense = await GetRequiredAccount(impairmentExpenseId, book.Id, cancellationToken);
            if (impairmentExpense.Type != AccountType.Expense || impairmentExpense.NormalBalance != AccountNormalBalance.Debit)
                throw new FixedAssetAccountInvalidException("Impairment-expense account must be a debit-normal Expense account.");
        }

        if (command.DisposalGainLossAccountId is Guid disposalId)
        {
            var disposal = await GetRequiredAccount(disposalId, book.Id, cancellationToken);
            if (disposal.Type is not (AccountType.Income or AccountType.Expense))
                throw new FixedAssetAccountInvalidException("Disposal gain/loss account must be an Income or Expense account.");
        }

        var normalizedNumber = command.AssetNumber?.Trim()
            ?? throw new ArgumentNullException(nameof(command.AssetNumber));
        if (await fixedAssetRepository.ExistsByAssetNumberAsync(book.Id, normalizedNumber, cancellationToken))
            throw new FixedAssetNumberAlreadyExistsException(normalizedNumber);

        var asset = FixedAsset.Create(
            Guid.NewGuid(), book.Id, normalizedNumber, command.Name, command.AssetClass,
            command.AcquisitionDate, command.InServiceDate, command.AcquisitionCost,
            command.ResidualValue, command.UsefulLifeMonths, currency.Code,
            command.CostAccountId, command.AccumulatedDepreciationAccountId,
            command.DepreciationExpenseAccountId, now, command.Description,
            command.Location, command.Custodian, command.DisposalGainLossAccountId,
            command.AccumulatedImpairmentAccountId, command.ImpairmentExpenseAccountId);

        await fixedAssetRepository.AddAsync(asset, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return asset.Id;
    }

    private async Task<Account> GetRequiredAccount(Guid accountId, Guid financialBookId, CancellationToken cancellationToken)
    {
        if (accountId == Guid.Empty)
            throw new FixedAssetAccountInvalidException("All required fixed-asset accounts must be selected.");
        var account = await accountRepository.GetByIdAsync(financialBookId, accountId, cancellationToken);
        if (account is null || account.Status != AccountStatus.Active)
            throw new FixedAssetAccountInvalidException("Every selected account must be active and belong to this financial book.");
        return account;
    }
}