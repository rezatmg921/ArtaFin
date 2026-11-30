using ArtaFin.Application.Abstractions.Persistence;
using ArtaFin.Application.Abstractions.Security;
using ArtaFin.Application.Features.Accounts.CreateAccount;
using ArtaFin.Domain.Finance;
using MediatR;

namespace ArtaFin.Application.Features.Reports.GetGeneralLedgerReconciliation;

public sealed class GetGeneralLedgerReconciliationQueryHandler(
    ICurrentUser currentUser,
    IFinancialBookRepository financialBookRepository,
    IChangesInEquityReadRepository changesInEquityReadRepository,
    ITrialBalanceReadRepository trialBalanceReadRepository,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
    : IRequestHandler<GetGeneralLedgerReconciliationQuery, GeneralLedgerReconciliationResult>
{
    public async Task<GeneralLedgerReconciliationResult> Handle(
        GetGeneralLedgerReconciliationQuery query,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        if (query.FinancialBookId == Guid.Empty)
            throw new ArgumentException("Financial book id cannot be empty.", nameof(query));

        if (query.From >= query.To)
            throw new ArgumentException("From must be earlier than To.", nameof(query));

        // Authorization and both report reads share one serializable transaction.
        // This prevents membership revocation or journal posting from interleaving
        // between the access check and the reconciliation snapshot.
        GeneralLedgerReconciliationResult? result = null;
        await unitOfWork.ExecuteInTransactionAsync(async transactionToken =>
        {
            var book = await financialBookRepository.GetByIdAsync(
                query.FinancialBookId, transactionToken);

            if (book is null)
                throw new FinancialBookAccessDeniedException();

            if (!book.IsOwnedBy(currentUser.UserId))
            {
                var member = await financialBookRepository.GetMemberAsync(
                    book.Id, currentUser.UserId, transactionToken);

                if (member is null || !member.IsActiveAt(timeProvider.GetUtcNow()))
                    throw new FinancialBookAccessDeniedException();
            }

            var changes = await changesInEquityReadRepository.GetPeriodAsync(
                book.Id, query.From, query.To, transactionToken);

            var trialBalance = await trialBalanceReadRepository.GetBeforeAsync(
                book.Id, query.To, transactionToken);

            var ledgerByAccountId = trialBalance.ToDictionary(account => account.AccountId);

            var equityAccounts = changes.Accounts
                .Where(account => account.Type == AccountType.Equity)
                .Select(account =>
                {
                    var ledgerBalance = ledgerByAccountId.TryGetValue(
                        account.AccountId, out var ledgerAccount)
                        ? GetSignedBalance(ledgerAccount)
                        : 0m;
                    var expectedBalance = account.ClosingCredits - account.ClosingDebits;
                    var difference = expectedBalance - ledgerBalance;

                    return new GeneralLedgerReconciliationAccountResult(
                        account.AccountId,
                        account.Code,
                        account.Name,
                        expectedBalance,
                        ledgerBalance,
                        difference,
                        difference == 0m);
                })
                .OrderBy(account => account.AccountCode, StringComparer.Ordinal)
                .ToArray();

            var expectedEquity = equityAccounts.Sum(account => account.ExpectedBalance);
            var ledgerEquity = trialBalance
                .Where(account => account.Type == AccountType.Equity)
                .Sum(GetSignedBalance);

            var ledgerUnclosedNetIncome = trialBalance
                .Where(account => account.Type is AccountType.Income or AccountType.Expense)
                .Sum(account => account.TotalCredits - account.TotalDebits);

            var expectedUnclosedNetIncome = changes.ClosingUnclosedNetIncome;
            var equityDifference = expectedEquity - ledgerEquity;
            var unclosedNetIncomeDifference =
                expectedUnclosedNetIncome - ledgerUnclosedNetIncome;

            var expectedTotalEquity = expectedEquity + expectedUnclosedNetIncome;
            var ledgerTotalEquity = ledgerEquity + ledgerUnclosedNetIncome;
            var totalEquityDifference = expectedTotalEquity - ledgerTotalEquity;

            var isReconciled =
                equityAccounts.All(account => account.IsReconciled) &&
                equityDifference == 0m &&
                unclosedNetIncomeDifference == 0m &&
                totalEquityDifference == 0m;

            result = new GeneralLedgerReconciliationResult(
                query.From,
                query.To,
                query.To,
                book.BaseCurrency.Code,
                equityAccounts,
                expectedEquity,
                ledgerEquity,
                equityDifference,
                expectedUnclosedNetIncome,
                ledgerUnclosedNetIncome,
                unclosedNetIncomeDifference,
                expectedTotalEquity,
                ledgerTotalEquity,
                totalEquityDifference,
                isReconciled);
        }, cancellationToken);

        return result ?? throw new InvalidOperationException(
            "The reconciliation transaction completed without producing a result.");
    }

    private static decimal GetSignedBalance(TrialBalanceAccountSnapshot account) =>
        account.NormalBalance == AccountNormalBalance.Credit
            ? account.TotalCredits - account.TotalDebits
            : account.TotalDebits - account.TotalCredits;
}
