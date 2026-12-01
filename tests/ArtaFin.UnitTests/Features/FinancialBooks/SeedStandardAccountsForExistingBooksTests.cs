using ArtaFin.Application.Abstractions.Persistence;
using ArtaFin.Application.Features.FinancialBooks.CreateFinancialBook;
using ArtaFin.Domain.Finance;
using Xunit;

namespace ArtaFin.UnitTests.Features.FinancialBooks;

public sealed class SeedStandardAccountsForExistingBooksTests
{
    [Fact]
    public async Task SeedAsync_IsSafeToRerun_AndPreservesExistingAccounts()
    {
        var firstBookId = Guid.NewGuid();
        var secondBookId = Guid.NewGuid();
        var accountRepository = new FakeAccountRepository();
        var existingAccount = Account.Create(
            Guid.NewGuid(),
            firstBookId,
            "1000",
            "صندوق سفارشی",
            AccountType.Asset,
            DateTimeOffset.UtcNow);
        existingAccount.ConfigureCashFlowClassification(CashFlowAccountType.Cash);
        accountRepository.AddedAccounts.Add(existingAccount);

        var service = new SeedStandardAccountsForExistingBooksService(
            new FakeFinancialBookIdReadRepository(firstBookId, secondBookId),
            accountRepository,
            new FakeUnitOfWork(),
            TimeProvider.System);

        var firstRun = await service.SeedAsync();
        var countAfterFirstRun = accountRepository.AddedAccounts.Count;
        var secondRun = await service.SeedAsync();

        Assert.Equal(2, firstRun.FinancialBooksProcessed);
        Assert.True(firstRun.AccountsCreated > 0);
        Assert.Equal(0, secondRun.AccountsCreated);
        Assert.Equal(countAfterFirstRun, accountRepository.AddedAccounts.Count);
        Assert.Equal("صندوق سفارشی", accountRepository.AddedAccounts
            .Single(account => account.FinancialBookId == firstBookId && account.Code == "1000").Name);
        Assert.Contains(accountRepository.AddedAccounts,
            account => account.FinancialBookId == firstBookId && account.Code == "1100" &&
                       account.Type == AccountType.Asset);
        Assert.Contains(accountRepository.AddedAccounts,
            account => account.FinancialBookId == secondBookId && account.Code == "2000" &&
                       account.Type == AccountType.Liability);
    }


    [Fact]
    public async Task PlanAsync_ReportsConflictingStandardAccountWithoutChangingIt()
    {
        var bookId = Guid.NewGuid();
        var repository = new FakeAccountRepository();
        var conflictingAccount = Account.Create(
            Guid.NewGuid(), bookId, "1510", "استهلاک انباشته سفارشی", AccountType.Asset,
            DateTimeOffset.UtcNow, balanceSheetClassification: BalanceSheetClassification.NonCurrent);
        repository.AddedAccounts.Add(conflictingAccount);

        var service = new SeedStandardAccountsForExistingBooksService(
            new FakeFinancialBookIdReadRepository(bookId), repository,
            new FakeUnitOfWork(), TimeProvider.System);

        var plan = await service.PlanAsync(bookId);

        Assert.Equal(StandardChartCatalogMetadata.Version, plan.CatalogVersion);
        var conflict = Assert.Single(plan.Conflicts);
        Assert.Equal("1510", conflict.Code);
        Assert.Contains(conflict.Differences, difference => difference.Contains("NormalBalance"));
        Assert.Equal("استهلاک انباشته سفارشی", conflictingAccount.Name);
        Assert.Equal(AccountNormalBalance.Debit, conflictingAccount.NormalBalance);
        Assert.Single(repository.AddedAccounts);
    }


    [Fact]
    public async Task SeedAsync_RefusesToApplyWhenStandardAccountConflictExists()
    {
        var bookId = Guid.NewGuid();
        var repository = new FakeAccountRepository();
        repository.AddedAccounts.Add(Account.Create(
            Guid.NewGuid(), bookId, "1510", "حساب استهلاک با ماهیت نادرست", AccountType.Asset,
            DateTimeOffset.UtcNow, balanceSheetClassification: BalanceSheetClassification.NonCurrent));

        var service = new SeedStandardAccountsForExistingBooksService(
            new FakeFinancialBookIdReadRepository(bookId), repository,
            new FakeUnitOfWork(), TimeProvider.System);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.SeedAsync(bookId));

        Assert.Contains("1510", exception.Message);
        Assert.Single(repository.AddedAccounts);
    }


    [Fact]
    public async Task SeedAsync_RechecksForConflictsInsideApplyTransaction()
    {
        var bookId = Guid.NewGuid();
        var repository = new FakeAccountRepository();
        var unitOfWork = new FakeUnitOfWork
        {
            BeforeTransaction = () => repository.AddedAccounts.Add(Account.Create(
                Guid.NewGuid(), bookId, "1510", "حساب استهلاک با ماهیت نادرست", AccountType.Asset,
                DateTimeOffset.UtcNow, balanceSheetClassification: BalanceSheetClassification.NonCurrent))
        };
        var service = new SeedStandardAccountsForExistingBooksService(
            new FakeFinancialBookIdReadRepository(bookId), repository,
            unitOfWork, TimeProvider.System);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.SeedAsync(bookId));

        Assert.Contains("1510", exception.Message);
        Assert.Contains("during apply", exception.Message);
        Assert.Single(repository.AddedAccounts);
        Assert.Equal(0, unitOfWork.SaveChangesCalls);
    }

    [Fact]
    public async Task SeedAsync_PreflightsAllBooksAndCreatesNothingWhenAnyBookHasConflict()
    {
        var firstBookId = Guid.NewGuid();
        var secondBookId = Guid.NewGuid();
        var repository = new FakeAccountRepository();
        var conflictingAccount = Account.Create(
            Guid.NewGuid(), secondBookId, "1510", "حساب استهلاک با ماهیت نادرست", AccountType.Asset,
            DateTimeOffset.UtcNow, balanceSheetClassification: BalanceSheetClassification.NonCurrent);
        repository.AddedAccounts.Add(conflictingAccount);

        var unitOfWork = new FakeUnitOfWork();
        var service = new SeedStandardAccountsForExistingBooksService(
            new FakeFinancialBookIdReadRepository(firstBookId, secondBookId),
            repository, unitOfWork, TimeProvider.System);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.SeedAsync());

        Assert.Contains(secondBookId.ToString(), exception.Message);
        Assert.Contains("1510", exception.Message);
        Assert.Single(repository.AddedAccounts);
        Assert.Same(conflictingAccount, repository.AddedAccounts[0]);
        Assert.Equal(0, unitOfWork.SaveChangesCalls);
    }

    private sealed class FakeFinancialBookIdReadRepository(params Guid[] ids)
        : IFinancialBookIdReadRepository
    {
        public Task<IReadOnlyList<Guid>> GetAllIdsAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<Guid>>(ids);
    }

    private sealed class FakeAccountRepository : IAccountRepository
    {
        public List<Account> AddedAccounts { get; } = [];

        public Task<Account?> GetByIdAsync(Guid financialBookId, Guid accountId, CancellationToken cancellationToken)
            => Task.FromResult<Account?>(null);

        public Task<AccountReadSnapshot?> GetReadSnapshotByIdAsync(Guid financialBookId, Guid accountId, CancellationToken cancellationToken)
            => Task.FromResult<AccountReadSnapshot?>(null);

        public Task<AccountReadSnapshot?> GetForUpdateAsync(
            Guid financialBookId, Guid accountId, byte[]? expectedRowVersion, CancellationToken cancellationToken)
            => Task.FromResult<AccountReadSnapshot?>(null);

        public Task<Account?> GetByCodeAsync(Guid financialBookId, string normalizedCode, CancellationToken cancellationToken)
            => Task.FromResult(AddedAccounts.SingleOrDefault(account =>
                account.FinancialBookId == financialBookId && account.Code == normalizedCode));

        public Task<bool> ExistsByCodeAsync(Guid financialBookId, string normalizedCode, CancellationToken cancellationToken)
            => Task.FromResult(AddedAccounts.Any(account =>
                account.FinancialBookId == financialBookId && account.Code == normalizedCode));

        public Task<bool> DeleteIfUnusedAsync(Account account, CancellationToken cancellationToken)
            => Task.FromResult(false);

        public Task AddAsync(Account account, CancellationToken cancellationToken)
        {
            AddedAccounts.Add(account);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeUnitOfWork : IUnitOfWork
    {
        public int SaveChangesCalls { get; private set; }
        public Action? BeforeTransaction { get; init; }

        public Task<int> SaveChangesAsync(CancellationToken cancellationToken)
        {
            SaveChangesCalls++;
            return Task.FromResult(1);
        }

        public async Task ExecuteInTransactionAsync(
            Func<CancellationToken, Task> operation,
            CancellationToken cancellationToken)
        {
            BeforeTransaction?.Invoke();
            await operation(cancellationToken);
        }
    }
}
