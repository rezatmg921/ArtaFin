using ArtaFin.Application.Abstractions.Persistence;
using MediatR;

namespace ArtaFin.Application.Features.Accounts.ChangeAccountParent;

/// <summary>Assigns or removes an account parent within its financial book.</summary>
public sealed record ChangeAccountParentCommand(
    Guid FinancialBookId,
    Guid AccountId,
    Guid? ParentAccountId, string Reason) : IRequest<bool>;
