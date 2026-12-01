using ArtaFin.Application.Abstractions.Persistence;

namespace ArtaFin.Application.Features.FinancialBooks.CreateFinancialBook;

/// <summary>
/// Plans and applies missing standard posting accounts to existing financial books.
/// Each book is processed in its own transaction so the operation can be safely retried.
/// </summary>
public sealed class SeedStandardAccountsForExistingBooksService(
    IFinancialBookIdReadRepository financialBookRepository,
    IAccountRepository accountRepository,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
{
    public async Task<SeedStandardAccountsPlan> PlanAsync(
        Guid? financialBookId = null,
        CancellationToken cancellationToken = default)
    {
        var financialBookIds = await GetTargetFinancialBookIdsAsync(
            financialBookId, cancellationToken);
        var accountsToCreate = new List<StandardAccountToCreate>();
        var conflicts = new List<StandardAccountConflictPlan>();

        foreach (var bookId in financialBookIds)
        {
            var bookPlan = await StandardChartOfAccounts.GetPlanAsync(
                bookId, accountRepository, cancellationToken);

            accountsToCreate.AddRange(bookPlan.MissingAccounts.Select(account =>
                new StandardAccountToCreate(bookId, account.Code, account.Name)));

            conflicts.AddRange(bookPlan.Conflicts.Select(conflict =>
                new StandardAccountConflictPlan(bookId, conflict.Code, conflict.ExistingName, conflict.Differences)));
        }

        return new SeedStandardAccountsPlan(financialBookIds.Count, accountsToCreate, conflicts);
    }

    public async Task<SeedStandardAccountsResult> SeedAsync(
        Guid? financialBookId = null,
        CancellationToken cancellationToken = default)
    {
        var financialBookIds = await GetTargetFinancialBookIdsAsync(
            financialBookId, cancellationToken);
        var accountsCreated = 0;

        foreach (var bookId in financialBookIds)
        {
            var bookPlan = await StandardChartOfAccounts.GetPlanAsync(
                bookId, accountRepository, cancellationToken);
            if (bookPlan.Conflicts.Count > 0)
            {
                var codes = string.Join(", ", bookPlan.Conflicts.Select(conflict => conflict.Code));
                throw new InvalidOperationException(
                    $"Standard chart conflicts were found in financial book '{bookId}'. No accounts were created for this book. Conflicting codes: {codes}.");
            }

            var createdForBook = 0;

            await unitOfWork.ExecuteInTransactionAsync(async token =>
            {
                createdForBook = await StandardChartOfAccounts.SeedAsync(
                    bookId,
                    accountRepository,
                    timeProvider,
                    token);

                await unitOfWork.SaveChangesAsync(token);
            }, cancellationToken);

            accountsCreated += createdForBook;
        }

        return new SeedStandardAccountsResult(financialBookIds.Count, accountsCreated);
    }

    private async Task<IReadOnlyList<Guid>> GetTargetFinancialBookIdsAsync(
        Guid? requestedFinancialBookId,
        CancellationToken cancellationToken)
    {
        var allIds = await financialBookRepository.GetAllIdsAsync(cancellationToken);

        if (requestedFinancialBookId is null)
            return allIds;

        if (requestedFinancialBookId == Guid.Empty ||
            !allIds.Contains(requestedFinancialBookId.Value))
        {
            throw new InvalidOperationException(
                $"Financial book '{requestedFinancialBookId}' was not found.");
        }

        return [requestedFinancialBookId.Value];
    }
}

public sealed record StandardAccountToCreate(
    Guid FinancialBookId,
    string Code,
    string Name);

public sealed record StandardAccountConflictPlan(
    Guid FinancialBookId,
    string Code,
    string ExistingName,
    IReadOnlyList<string> Differences);

public sealed record SeedStandardAccountsPlan(
    int FinancialBooksProcessed,
    IReadOnlyList<StandardAccountToCreate> AccountsToCreate,
    IReadOnlyList<StandardAccountConflictPlan> Conflicts);

public sealed record SeedStandardAccountsResult(
    int FinancialBooksProcessed,
    int AccountsCreated);
