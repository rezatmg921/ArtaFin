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

        return await CreatePlanAsync(financialBookIds, cancellationToken);
    }

    public async Task<SeedStandardAccountsResult> SeedAsync(
        Guid? financialBookId = null,
        CancellationToken cancellationToken = default)
    {
        // Preflight every selected book before making any change. This prevents
        // --all from partially applying to earlier books when a later book conflicts.
        var financialBookIds = await GetTargetFinancialBookIdsAsync(
            financialBookId, cancellationToken);
        var plan = await CreatePlanAsync(financialBookIds, cancellationToken);
        if (plan.Conflicts.Count > 0)
        {
            var details = string.Join("; ", plan.Conflicts.Select(conflict =>
                $"book '{conflict.FinancialBookId}', code '{conflict.Code}'"));
            throw new InvalidOperationException(
                $"Standard chart conflicts were found. No accounts were created. Conflicts: {details}.");
        }

        var accountsCreated = 0;

        foreach (var bookId in financialBookIds)
        {
            var createdForBook = 0;

            await unitOfWork.ExecuteInTransactionAsync(async token =>
            {
                // Revalidate while the serializable transaction is active. The initial
                // all-books preflight gives an early, global failure for known conflicts;
                // this second check closes the race with account creation or modification
                // between preflight and this book's apply transaction.
                var transactionalPlan = await StandardChartOfAccounts.GetPlanAsync(
                    bookId, accountRepository, token);
                if (transactionalPlan.Conflicts.Count > 0)
                {
                    var details = string.Join("; ", transactionalPlan.Conflicts.Select(conflict =>
                        $"code '{conflict.Code}'"));
                    throw new InvalidOperationException(
                        $"Standard chart conflicts were found during apply. No accounts were created for financial book '{bookId}'. Conflicts: {details}.");
                }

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

    private async Task<SeedStandardAccountsPlan> CreatePlanAsync(
        IReadOnlyList<Guid> financialBookIds,
        CancellationToken cancellationToken)
    {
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

        return new SeedStandardAccountsPlan(
            StandardChartCatalogMetadata.Version,
            financialBookIds.Count,
            accountsToCreate,
            conflicts);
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
    string CatalogVersion,
    int FinancialBooksProcessed,
    IReadOnlyList<StandardAccountToCreate> AccountsToCreate,
    IReadOnlyList<StandardAccountConflictPlan> Conflicts);

public sealed record SeedStandardAccountsResult(
    int FinancialBooksProcessed,
    int AccountsCreated);
