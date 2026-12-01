using ArtaFin.Application.Abstractions.Persistence;
using ArtaFin.Application.Abstractions.Security;
using ArtaFin.Application.Features.Accounts.CreateAccount;
using ArtaFin.Domain.Finance;
using MediatR;

namespace ArtaFin.Application.Features.Accounts.GetAccountHierarchy;

/// <summary>
/// Returns the explicit parent-child hierarchy for a financial book.
/// Accounts are never grouped by code prefixes.
/// </summary>
public sealed class GetAccountHierarchyQueryHandler(
    ICurrentUser currentUser,
    IFinancialBookRepository financialBookRepository,
    IAccountRepository accountRepository,
    TimeProvider timeProvider)
    : IRequestHandler<GetAccountHierarchyQuery, IReadOnlyList<AccountHierarchyNode>>
{
    public async Task<IReadOnlyList<AccountHierarchyNode>> Handle(
        GetAccountHierarchyQuery query,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        if (query.FinancialBookId == Guid.Empty)
            throw new ArgumentException("Financial book id cannot be empty.", nameof(query));

        var book = await financialBookRepository.GetByIdAsync(
            query.FinancialBookId,
            cancellationToken);

        if (book is null)
            throw new FinancialBookAccessDeniedException();

        if (!book.IsOwnedBy(currentUser.UserId))
        {
            var membership = await financialBookRepository.GetMemberAsync(
                book.Id,
                currentUser.UserId,
                cancellationToken);

            if (membership is null || !membership.IsActiveAt(timeProvider.GetUtcNow()))
                throw new FinancialBookAccessDeniedException();
        }

        var accounts = await accountRepository.GetForHierarchyAsync(
            book.Id,
            cancellationToken);

        var nodes = accounts.ToDictionary(
            account => account.Id,
            account => new MutableNode(account));

        foreach (var node in nodes.Values)
        {
            if (node.Account.ParentAccountId is not Guid parentId)
                continue;

            if (!nodes.TryGetValue(parentId, out var parent))
                throw new InvalidOperationException(
                    $"Account {node.Account.Id} references missing parent {parentId}.");

            parent.Children.Add(node);
        }

        var roots = nodes.Values
            .Where(node => node.Account.ParentAccountId is null)
            .OrderBy(node => node.Account.Code, StringComparer.OrdinalIgnoreCase)
            .ThenBy(node => node.Account.Id)
            .ToArray();

        var visited = new HashSet<Guid>();
        var result = roots
            .Select(root => ToResponse(root, 0, visited))
            .ToArray();

        if (visited.Count != nodes.Count)
            throw new InvalidOperationException(
                "The stored account hierarchy contains a cycle or disconnected component.");

        return result;
    }

    private static AccountHierarchyNode ToResponse(
        MutableNode node,
        int level,
        ISet<Guid> visited)
    {
        if (!visited.Add(node.Account.Id))
            throw new InvalidOperationException("The stored account hierarchy contains a cycle.");

        var children = node.Children
            .OrderBy(child => child.Account.Code, StringComparer.OrdinalIgnoreCase)
            .ThenBy(child => child.Account.Id)
            .Select(child => ToResponse(child, level + 1, visited))
            .ToArray();

        return new AccountHierarchyNode(
            node.Account.Id,
            node.Account.ParentAccountId,
            node.Account.Code,
            node.Account.Name,
            node.Account.Type.ToString(),
            node.Account.Status.ToString(),
            level,
            children);
    }

    private sealed class MutableNode(Account account)
    {
        public Account Account { get; } = account;
        public List<MutableNode> Children { get; } = [];
    }
}
