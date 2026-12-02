using ArtaFin.Application.Abstractions.Persistence;
using ArtaFin.Application.Abstractions.Security;
using ArtaFin.Domain.Finance;
using MediatR;

namespace ArtaFin.Application.Features.FixedAssets.CreateDepreciationPolicy;

public sealed class CreateFixedAssetDepreciationPolicyCommandHandler(
    ICurrentUser currentUser,
    IFinancialBookRepository financialBookRepository,
    IFixedAssetDepreciationPolicyRepository policyRepository,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
    : IRequestHandler<CreateFixedAssetDepreciationPolicyCommand, FixedAssetDepreciationPolicy>
{
    public async Task<FixedAssetDepreciationPolicy> Handle(
        CreateFixedAssetDepreciationPolicyCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command.FinancialBookId == Guid.Empty)
            throw new ArgumentException("Financial book id is required.", nameof(command));

        var book = await financialBookRepository.GetByIdAsync(command.FinancialBookId, cancellationToken);
        if (book is null || !book.IsOwnedBy(currentUser.UserId))
            throw new InvalidOperationException("Only the financial-book owner can manage depreciation policies.");

        var now = timeProvider.GetUtcNow();
        FixedAssetDepreciationPolicy? created = null;

        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            await unitOfWork.AcquireFinancialBookPeriodLockAsync(book.Id, ct);

            // The book-scoped lock serializes version allocation and prevents two
            // concurrent requests from creating the same next policy version.
            var latestVersion = await policyRepository.GetLatestVersionAsync(book.Id, ct);
            if (latestVersion > 0)
            {
                var latestPolicy = await policyRepository.GetByVersionAsync(book.Id, latestVersion, ct);
                if (latestPolicy is null || command.EffectiveFrom <= latestPolicy.EffectiveFrom)
                    throw new ArgumentException(
                        "A new depreciation policy must have an effective date later than the previous version.",
                        nameof(command.EffectiveFrom));
            }

            created = FixedAssetDepreciationPolicy.Create(
                Guid.NewGuid(), book.Id, checked(latestVersion + 1), command.EffectiveFrom,
                command.StartConvention, command.Rounding);

            await policyRepository.AddAsync(created, ct);
            await unitOfWork.SaveChangesAsync(ct);
        }, cancellationToken);

        return created!;
    }
}
