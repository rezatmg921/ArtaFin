using ArtaFin.Application.Abstractions.Persistence;

namespace ArtaFin.Application.Features.FinancialBooks.CreateFinancialBook;

/// <summary>
/// Produces read-only suggestions for existing account parents from explicit catalog metadata.
/// This service never changes accounts or writes hierarchy audit records.
/// </summary>
public sealed class StandardChartParentCorrectionService(
    IFinancialBookIdReadRepository financialBookRepository,
    IAccountRepository accountRepository)
{
    public async Task<StandardChartParentCorrectionPlan> PlanAsync(
        Guid? financialBookId = null,
        CancellationToken cancellationToken = default)
    {
        var allBookIds = await financialBookRepository.GetAllIdsAsync(cancellationToken);
        IReadOnlyList<Guid> targetBookIds;

        if (financialBookId is null)
        {
            targetBookIds = allBookIds.OrderBy(id => id).ToArray();
        }
        else
        {
            if (financialBookId == Guid.Empty || !allBookIds.Contains(financialBookId.Value))
                throw new InvalidOperationException($"Financial book '{financialBookId}' was not found.");

            targetBookIds = [financialBookId.Value];
        }

        var suggestions = new List<StandardChartParentCorrectionSuggestion>();
        var accountsAudited = 0;

        foreach (var bookId in targetBookIds)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var accounts = await accountRepository.GetForHierarchyAsync(bookId, cancellationToken);
            accountsAudited += accounts.Count;
            suggestions.AddRange(StandardChartOfAccounts.GetParentCorrectionSuggestions(bookId, accounts));
        }

        return new StandardChartParentCorrectionPlan(
            StandardChartCatalogMetadata.Version,
            targetBookIds.Count,
            accountsAudited,
            suggestions
                .OrderBy(item => item.FinancialBookId)
                .ThenBy(item => item.AccountCode, StringComparer.OrdinalIgnoreCase)
                .ToArray());
    }
}

public sealed record StandardChartParentCorrectionSuggestion(
    Guid FinancialBookId,
    Guid AccountId,
    string AccountCode,
    string AccountName,
    Guid? CurrentParentAccountId,
    string? CurrentParentCode,
    Guid ProposedParentAccountId,
    string ProposedParentCode,
    string ProposedParentName);

public sealed record StandardChartParentCorrectionPlan(
    string CatalogVersion,
    int FinancialBooksProcessed,
    int AccountsAudited,
    IReadOnlyList<StandardChartParentCorrectionSuggestion> Suggestions)
{
    public bool IsClean => Suggestions.Count == 0;
}
