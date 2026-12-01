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

        var receivables = accountRepository.AddedAccounts.Single(
            account => account.FinancialBookId == firstBookId && account.Code == "1100");
        var notesReceivable = accountRepository.AddedAccounts.Single(
            account => account.FinancialBookId == firstBookId && account.Code == "1101");
        Assert.Equal(receivables.Id, notesReceivable.ParentAccountId);

        var administrativeSuppliesExpense = accountRepository.AddedAccounts.Single(
            account => account.FinancialBookId == firstBookId && account.Code == "6001");
        var administrativeExpenses = accountRepository.AddedAccounts.Single(
            account => account.FinancialBookId == firstBookId && account.Code == "6000");
        Assert.Equal(administrativeExpenses.Id, administrativeSuppliesExpense.ParentAccountId);

        // Virtual group parents are not persisted as ledger accounts.
        Assert.Null(accountRepository.AddedAccounts.Single(
            account => account.FinancialBookId == firstBookId && account.Code == "1000").ParentAccountId);

        Assert.DoesNotContain(accountRepository.AddedAccounts,
            account => account.Code is "1" or "2" or "3" or "4" or "5");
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

    [Fact]
    public void StandardChartCatalogMetadata_ValidatesBuiltInCatalogWithoutIssues()
    {
        var issues = StandardChartCatalogMetadata.Validate();

        Assert.Empty(issues);
    }

    [Fact]
    public void StandardChartCatalogValidator_ReportsDuplicateAndIncompatibleDefinitions()
    {
        var definitions = new[]
        {
            new StandardChartAccountDefinition(
                " 1000 ", "Cash", AccountType.Asset),
            new StandardChartAccountDefinition(
                "1000", "Duplicate cash", AccountType.Asset),
            new StandardChartAccountDefinition(
                "5000", "Expense with balance sheet classification", AccountType.Expense,
                CashFlowAccountType: CashFlowAccountType.Cash,
                FinancingLiabilityType: FinancingLiabilityType.Borrowings,
                BalanceSheetClassification: BalanceSheetClassification.Current),
            new StandardChartAccountDefinition(
                "7000", "Invalid enum", (AccountType)999,
                NormalBalance: (AccountNormalBalance)999)
        };

        var issues = StandardChartCatalogValidator.Validate(definitions);

        Assert.Contains(issues, issue => issue.Code == "1000" && issue.Message.Contains("duplicated"));
        Assert.Contains(issues, issue => issue.Code == " 1000 " && issue.Message.Contains("whitespace"));
        Assert.Contains(issues, issue => issue.Code == "5000" && issue.Message.Contains("Only asset and liability"));
        Assert.Contains(issues, issue => issue.Code == "5000" && issue.Message.Contains("Only asset accounts"));
        Assert.Contains(issues, issue => issue.Code == "5000" && issue.Message.Contains("Only liability accounts"));
        Assert.Contains(issues, issue => issue.Code == "7000" && issue.Message.Contains("Unknown account type"));
        Assert.Contains(issues, issue => issue.Code == "7000" && issue.Message.Contains("Unknown normal balance"));
    }

    [Fact]
    public void StandardChartCatalogValidator_AcceptsAValidFourLevelHierarchy()
    {
        var definitions = new[]
        {
            new StandardChartAccountDefinition(
                "1", "دارایی‌ها", AccountType.Asset,
                Level: StandardChartAccountLevel.Group),
            new StandardChartAccountDefinition(
                "10", "دارایی‌های جاری", AccountType.Asset,
                ParentCode: "1", Level: StandardChartAccountLevel.Control),
            new StandardChartAccountDefinition(
                "100", "موجودی نقد", AccountType.Asset,
                ParentCode: "10", Level: StandardChartAccountLevel.Subsidiary),
            new StandardChartAccountDefinition(
                "1001", "بانک", AccountType.Asset,
                ParentCode: "100", Level: StandardChartAccountLevel.Detail)
        };

        var issues = StandardChartCatalogValidator.Validate(definitions);

        Assert.Empty(issues);
    }

    [Fact]
    public void StandardChartCatalogValidator_ReportsInvalidHierarchyRelationships()
    {
        var definitions = new[]
        {
            new StandardChartAccountDefinition(
                "1", "دارایی‌ها", AccountType.Asset,
                Level: StandardChartAccountLevel.Group),
            new StandardChartAccountDefinition(
                "2", "بدهی‌ها", AccountType.Liability,
                Level: StandardChartAccountLevel.Group),
            new StandardChartAccountDefinition(
                "101", "حساب بدون والد", AccountType.Asset,
                ParentCode: "999", Level: StandardChartAccountLevel.Detail),
            new StandardChartAccountDefinition(
                "102", "والد خودش", AccountType.Asset,
                ParentCode: "102", Level: StandardChartAccountLevel.Detail),
            new StandardChartAccountDefinition(
                "103", "سطح نامعتبر نسبت به والد", AccountType.Asset,
                ParentCode: "1", Level: StandardChartAccountLevel.Group),
            new StandardChartAccountDefinition(
                "201", "نوع ناسازگار", AccountType.Asset,
                ParentCode: "2", Level: StandardChartAccountLevel.Detail),
            new StandardChartAccountDefinition(
                "202", "والد خالی", AccountType.Asset,
                ParentCode: " ", Level: StandardChartAccountLevel.Detail)
        };

        var issues = StandardChartCatalogValidator.Validate(definitions);

        Assert.Contains(issues, issue => issue.Code == "101" && issue.Message.Contains("does not exist"));
        Assert.Contains(issues, issue => issue.Code == "102" && issue.Message.Contains("own parent"));
        Assert.Contains(issues, issue => issue.Code == "103" && issue.Message.Contains("higher hierarchy level"));
        Assert.Contains(issues, issue => issue.Code == "201" && issue.Message.Contains("same accounting type"));
        Assert.Contains(issues, issue => issue.Code == "202" && issue.Message.Contains("cannot be empty"));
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

        public Task<IReadOnlyList<Account>> GetForHierarchyAsync(
            Guid financialBookId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<Account>>(AddedAccounts
                .Where(account => account.FinancialBookId == financialBookId)
                .ToArray());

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
