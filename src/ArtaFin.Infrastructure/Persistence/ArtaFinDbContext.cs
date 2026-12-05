using System.Data;
using System.Security.Cryptography;
using System.Text;
using ArtaFin.Application.Abstractions.Persistence;
using ArtaFin.Application.Features.Accounts.CreateAccount;
using ArtaFin.Application.Features.Accounts.DeleteAccount;
using ArtaFin.Application.Features.Accounts.UpdateAccount;
using ArtaFin.Application.Features.JournalEntries.CreateJournalEntry;
using ArtaFin.Application.Features.JournalEntries.ReverseJournalEntry;
using ArtaFin.Application.Features.FinancialPeriods;
using ArtaFin.Domain.Contacts;
using ArtaFin.Domain.Finance;
using ArtaFin.Domain.Obligations;
using ArtaFin.Domain.Security;
using ArtaFin.Infrastructure.Persistence.Configurations;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ArtaFin.Infrastructure.Persistence;

public sealed class ArtaFinDbContext(
    DbContextOptions<ArtaFinDbContext> options,
    ILogger<ArtaFinDbContext>? logger = null)
    : DbContext(options), IUnitOfWork
{
    private const string AccountCodeUniqueIndexName = "UX_Accounts_FinancialBookId_Code";
    private const string CashFlowClassificationPrimaryKeyName = "PK_AccountCashFlowClassifications";
    private const string JournalEntryReversalUniqueIndexName = "UX_JournalEntries_ReversesJournalEntryId";
    private const string JournalLineAccountForeignKeyName = "FK_JournalLines_Accounts_FinancialBookId_AccountId";

    public DbSet<Contact> Contacts => Set<Contact>();
    public DbSet<FinancialObligation> FinancialObligations => Set<FinancialObligation>();
    public DbSet<FinancialObligationInstallment> FinancialObligationInstallments => Set<FinancialObligationInstallment>();
    public DbSet<FinancialObligationPayment> FinancialObligationPayments => Set<FinancialObligationPayment>();
    public DbSet<FinancialObligationPaymentAllocation> FinancialObligationPaymentAllocations => Set<FinancialObligationPaymentAllocation>();
    public DbSet<FinancialBook> FinancialBooks => Set<FinancialBook>();
    public DbSet<FinancialPeriod> FinancialPeriods => Set<FinancialPeriod>();
    public DbSet<FinancialPeriodEvent> FinancialPeriodEvents => Set<FinancialPeriodEvent>();
    public DbSet<FixedAsset> FixedAssets => Set<FixedAsset>();
    public DbSet<FixedAssetEvent> FixedAssetEvents => Set<FixedAssetEvent>();
    public DbSet<FixedAssetDepreciationPolicy> FixedAssetDepreciationPolicies => Set<FixedAssetDepreciationPolicy>();
    public DbSet<FixedAssetDepreciationRun> FixedAssetDepreciationRuns => Set<FixedAssetDepreciationRun>();
    public DbSet<FinancialBookMember> FinancialBookMembers => Set<FinancialBookMember>();
    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<AccountHierarchyChange> AccountHierarchyChanges => Set<AccountHierarchyChange>();
    public DbSet<AccountCashFlowClassification> AccountCashFlowClassifications => Set<AccountCashFlowClassification>();
    public DbSet<JournalEntry> JournalEntries => Set<JournalEntry>();
    public DbSet<CashFlowAllocationSet> CashFlowAllocationSets => Set<CashFlowAllocationSet>();
    public DbSet<CashFlowNonCashDisclosure> CashFlowNonCashDisclosures => Set<CashFlowNonCashDisclosure>();
    public DbSet<EquityMovementCorrection> EquityMovementCorrections => Set<EquityMovementCorrection>();
    public DbSet<LeaseContract> LeaseContracts => Set<LeaseContract>();
    public DbSet<BankLoanContract> BankLoanContracts => Set<BankLoanContract>();
    public DbSet<LeasePaymentSchedule> LeasePaymentSchedules => Set<LeasePaymentSchedule>();
    public DbSet<LeasePaymentScheduleLine> LeasePaymentScheduleLines => Set<LeasePaymentScheduleLine>();
    public DbSet<BankLoanPaymentSchedule> BankLoanPaymentSchedules => Set<BankLoanPaymentSchedule>();
    public DbSet<BankLoanPaymentScheduleLine> BankLoanPaymentScheduleLines => Set<BankLoanPaymentScheduleLine>();
    public DbSet<BankLoanInstallmentPayment> BankLoanInstallmentPayments => Set<BankLoanInstallmentPayment>();
    public DbSet<BankLoanDisbursement> BankLoanDisbursements => Set<BankLoanDisbursement>();
    public DbSet<AppUser> Users => Set<AppUser>();
    public DbSet<UserCredential> UserCredentials => Set<UserCredential>();
    public DbSet<UserSession> UserSessions => Set<UserSession>();
    public DbSet<AppRole> Roles => Set<AppRole>();
    public DbSet<UserRole> UserRoles => Set<UserRole>();
    public DbSet<AppPermission> Permissions => Set<AppPermission>();
    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Contact>();
        modelBuilder.Entity<FinancialObligation>();
        modelBuilder.Entity<FinancialObligationInstallment>();
        modelBuilder.Entity<FinancialObligationPayment>();
        modelBuilder.Entity<FinancialObligationPaymentAllocation>();
        modelBuilder.Entity<FinancialBook>();
        modelBuilder.Entity<FinancialPeriod>();
        modelBuilder.Entity<FinancialPeriodEvent>();
        modelBuilder.Entity<FixedAsset>();
        modelBuilder.Entity<FixedAssetEvent>();
        modelBuilder.Entity<FixedAssetDepreciationPolicy>();
        modelBuilder.Entity<FixedAssetDepreciationRun>();
        modelBuilder.Entity<FinancialBookMember>();
        modelBuilder.Entity<Account>();
        modelBuilder.Entity<AccountHierarchyChange>();
        modelBuilder.Entity<AccountCashFlowClassification>();
        modelBuilder.Entity<JournalEntry>();
        modelBuilder.Entity<CashFlowAllocationSet>();
        modelBuilder.Entity<CashFlowNonCashDisclosure>();
        modelBuilder.Entity<EquityMovementCorrection>();
        modelBuilder.Entity<LeaseContract>();
        modelBuilder.Entity<BankLoanContract>();
        modelBuilder.Entity<LeasePaymentSchedule>();
        modelBuilder.Entity<LeasePaymentScheduleLine>();
        modelBuilder.Entity<BankLoanPaymentSchedule>();
        modelBuilder.Entity<BankLoanPaymentScheduleLine>();
        modelBuilder.Entity<BankLoanInstallmentPayment>();
        modelBuilder.Entity<BankLoanDisbursement>();
        modelBuilder.Entity<CashFlowAllocation>();
        modelBuilder.Entity<AppUser>();
        modelBuilder.Entity<UserCredential>();
        modelBuilder.Entity<UserSession>();
        modelBuilder.Entity<AppRole>();
        modelBuilder.Entity<UserRole>();
        modelBuilder.Entity<AppPermission>();
        modelBuilder.Entity<RolePermission>();

        modelBuilder.ApplyConfiguration(new ContactConfiguration());
        modelBuilder.ApplyConfiguration(new FinancialObligationConfiguration());
        modelBuilder.ApplyConfiguration(new FinancialObligationInstallmentConfiguration());
        modelBuilder.ApplyConfiguration(new FinancialObligationPaymentConfiguration());
        modelBuilder.ApplyConfiguration(new FinancialObligationPaymentAllocationConfiguration());
        modelBuilder.ApplyConfiguration(new FinancialBookConfiguration());
        modelBuilder.ApplyConfiguration(new FinancialPeriodConfiguration());
        modelBuilder.ApplyConfiguration(new FinancialPeriodEventConfiguration());
        modelBuilder.ApplyConfiguration(new FixedAssetConfiguration());
        modelBuilder.ApplyConfiguration(new FixedAssetEventConfiguration());
        modelBuilder.ApplyConfiguration(new FixedAssetDepreciationPolicyConfiguration());
        modelBuilder.ApplyConfiguration(new FixedAssetDepreciationRunConfiguration());
        modelBuilder.ApplyConfiguration(new FinancialBookMemberConfiguration());
        modelBuilder.ApplyConfiguration(new AccountConfiguration());
        modelBuilder.ApplyConfiguration(new AccountHierarchyChangeConfiguration());
        modelBuilder.ApplyConfiguration(new AccountCashFlowClassificationConfiguration());
        modelBuilder.ApplyConfiguration(new JournalEntryConfiguration());
        modelBuilder.ApplyConfiguration(new CashFlowAllocationSetConfiguration());
        modelBuilder.ApplyConfiguration(new CashFlowNonCashDisclosureConfiguration());
        modelBuilder.ApplyConfiguration(new EquityMovementCorrectionConfiguration());
        modelBuilder.ApplyConfiguration(new LeaseContractConfiguration());
        modelBuilder.ApplyConfiguration(new BankLoanContractConfiguration());
        modelBuilder.ApplyConfiguration(new LeasePaymentScheduleConfiguration());
        modelBuilder.ApplyConfiguration(new LeasePaymentScheduleLineConfiguration());
        modelBuilder.ApplyConfiguration(new BankLoanPaymentScheduleConfiguration());
        modelBuilder.ApplyConfiguration(new BankLoanPaymentScheduleLineConfiguration());
        modelBuilder.ApplyConfiguration(new BankLoanInstallmentPaymentConfiguration());
        modelBuilder.ApplyConfiguration(new BankLoanDisbursementConfiguration());
        modelBuilder.ApplyConfiguration(new CashFlowAllocationConfiguration());
        modelBuilder.ApplyConfiguration(new AppUserConfiguration());
        modelBuilder.ApplyConfiguration(new UserCredentialConfiguration());
        modelBuilder.ApplyConfiguration(new UserSessionConfiguration());
        modelBuilder.ApplyConfiguration(new AppRoleConfiguration());
        modelBuilder.ApplyConfiguration(new UserRoleConfiguration());
        modelBuilder.ApplyConfiguration(new AppPermissionConfiguration());
        modelBuilder.ApplyConfiguration(new RolePermissionConfiguration());
    }

    public override int SaveChanges() => SaveChanges(acceptAllChangesOnSuccess: true);

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        EnsureNewAccountClassificationBaselines();
        EnsureCashFlowAccountClassificationsAreImmutable();
        EnsurePostedJournalEntriesAreImmutable();
        EnsureNonCashDisclosuresAreImmutable();
        EnsureEquityMovementCorrectionsAreImmutable();
        EnsureLeasePaymentSchedulesAreImmutable();
        EnsureBankLoanPaymentSchedulesAreImmutable();
        EnsureBankLoanInstallmentPaymentsAreImmutable();
        EnsureBankLoanDisbursementsAreImmutable();
        EnsureFinancialObligationInstallmentsAreImmutable();
        EnsureFinancialObligationPaymentsAreImmutable();
        EnsureFinancialPeriodEventsAreImmutable();
        EnsureFixedAssetEventsAreImmutable();
        EnsureFixedAssetDepreciationRecordsAreImmutable();
        EnsureAccountHierarchyChangesAreImmutable();

        try
        {
            return base.SaveChanges(acceptAllChangesOnSuccess);
        }
        catch (DbUpdateException exception) when (IsAccountCodeUniqueViolation(exception))
        {
            throw new AccountCodeAlreadyExistsException();
        }
        catch (DbUpdateException exception) when (IsJournalEntryReversalUniqueViolation(exception))
        {
            throw new JournalEntryAlreadyReversedException();
        }
        catch (DbUpdateException exception) when (IsCashFlowClassificationUniqueViolation(exception))
        {
            throw new AccountPreconditionFailedException();
        }
        catch (DbUpdateException exception) when (IsAccountHierarchyParentForeignKeyViolation(exception))
        {
            throw new AccountHasChildAccountsException();
        }
        catch (DbUpdateException exception) when (IsAccountDeleteForeignKeyViolation(exception))
        {
            throw new AccountHasJournalEntriesException();
        }
        catch (DbUpdateConcurrencyException exception)
        {
            var diagnostics = DescribeConcurrencyConflict(exception);
            LogConcurrencyConflict(exception, diagnostics);
            throw new PersistenceConcurrencyException(
                "The record was changed by another operation. Reload it and retry.",
                exception,
                diagnostics);
        }
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) =>
        SaveChangesAsync(acceptAllChangesOnSuccess: true, cancellationToken: cancellationToken);

    public override async Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess,
        CancellationToken cancellationToken = default)
    {
        EnsureNewAccountClassificationBaselines();
        EnsureCashFlowAccountClassificationsAreImmutable();
        EnsurePostedJournalEntriesAreImmutable();
        EnsureNonCashDisclosuresAreImmutable();
        EnsureEquityMovementCorrectionsAreImmutable();
        EnsureLeasePaymentSchedulesAreImmutable();
        EnsureBankLoanPaymentSchedulesAreImmutable();
        EnsureBankLoanInstallmentPaymentsAreImmutable();
        EnsureBankLoanDisbursementsAreImmutable();
        EnsureFinancialObligationInstallmentsAreImmutable();
        EnsureFinancialObligationPaymentsAreImmutable();
        EnsureFinancialPeriodEventsAreImmutable();
        EnsureFixedAssetEventsAreImmutable();
        EnsureFixedAssetDepreciationRecordsAreImmutable();
        EnsureAccountHierarchyChangesAreImmutable();

        try
        {
            return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        }
        catch (DbUpdateException exception) when (IsAccountCodeUniqueViolation(exception))
        {
            throw new AccountCodeAlreadyExistsException();
        }
        catch (DbUpdateException exception) when (IsJournalEntryReversalUniqueViolation(exception))
        {
            throw new JournalEntryAlreadyReversedException();
        }
        catch (DbUpdateException exception) when (IsAccountHierarchyParentForeignKeyViolation(exception))
        {
            throw new AccountHasChildAccountsException();
        }
        catch (DbUpdateException exception) when (IsAccountDeleteForeignKeyViolation(exception))
        {
            throw new AccountHasJournalEntriesException();
        }
        catch (DbUpdateConcurrencyException exception)
        {
            var diagnostics = DescribeConcurrencyConflict(exception);
            LogConcurrencyConflict(exception, diagnostics);
            throw new PersistenceConcurrencyException(
                "The record was changed by another operation. Reload it and retry.",
                exception,
                diagnostics);
        }
    }

    public async Task AcquireAccountHierarchyLockAsync(Guid financialBookId, CancellationToken cancellationToken)
    {
        if (financialBookId == Guid.Empty)
            throw new ArgumentException("Financial book id cannot be empty.", nameof(financialBookId));
        if (Database.CurrentTransaction is null)
            throw new InvalidOperationException("An account-hierarchy lock requires an active transaction.");

        var resource = $"ArtaFin:AccountHierarchy:{financialBookId:N}";
        await Database.ExecuteSqlInterpolatedAsync(
            $"DECLARE @result int; EXEC @result = sys.sp_getapplock @Resource = {resource}, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 10000; IF @result < 0 THROW 51002, 'Unable to acquire account-hierarchy lock.', 1;",
            cancellationToken);
    }

    public async Task AcquireFinancialBookPeriodLockAsync(Guid financialBookId, CancellationToken cancellationToken)
    {
        if (financialBookId == Guid.Empty)
            throw new ArgumentException("Financial book id cannot be empty.", nameof(financialBookId));
        if (Database.CurrentTransaction is null)
            throw new InvalidOperationException("A financial-period lock requires an active transaction.");
        var resource = $"ArtaFin:FinancialBookPeriods:{financialBookId:N}";
        await Database.ExecuteSqlInterpolatedAsync(
            $"DECLARE @result int; EXEC @result = sys.sp_getapplock @Resource = {resource}, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 10000; IF @result < 0 THROW 51001, 'Unable to acquire financial-period lock.', 1;",
            cancellationToken);
    }

    public async Task EnsureAccountingDateIsOpenAsync(Guid financialBookId, DateOnly accountingDate, CancellationToken cancellationToken)
    {
        if (Database.CurrentTransaction is null)
            throw new InvalidOperationException("Financial-period validation requires an active transaction.");
        var closedPeriod = await FinancialPeriods
            .FromSqlInterpolated($@"SELECT * FROM [FinancialPeriods] WITH (UPDLOCK, HOLDLOCK)
                WHERE [FinancialBookId] = {financialBookId}
                  AND [StartDate] <= {accountingDate}
                  AND [EndDate] >= {accountingDate}")
            .AsNoTracking()
            .SingleOrDefaultAsync(period => period.Status == FinancialPeriodStatus.Closed, cancellationToken);
        if (closedPeriod is not null)
            throw new FinancialPeriodClosedException(financialBookId, closedPeriod.Id, accountingDate);
    }

    public async Task AcquireIdempotencyLockAsync(
        Guid financialBookId,
        Guid userId,
        string idempotencyKey,
        CancellationToken cancellationToken)
    {
        if (Database.CurrentTransaction is null)
            throw new InvalidOperationException("An idempotency lock requires an active transaction.");

        var lockIdentity = $"{financialBookId:N}:{userId:N}:{idempotencyKey}";
        var lockHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(lockIdentity)));
        var resource = $"ArtaFin:Idempotency:{lockHash}";

        await Database.ExecuteSqlInterpolatedAsync(
            $"DECLARE @result int; EXEC @result = sys.sp_getapplock @Resource = {resource}, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 10000; IF @result < 0 THROW 51000, 'Unable to acquire idempotency lock.', 1;",
            cancellationToken);
    }

    public async Task ExecuteInTransactionAsync(
        Func<CancellationToken, Task> operation,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(operation);

        await using var transaction = await Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);

        try
        {
            await operation(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            throw;
        }
    }

    /// <summary>
    /// Must be called inside ExecuteInTransactionAsync. The active membership row,
    /// or its key range when no active membership exists, remains locked until commit.
    /// This serializes posting against concurrent membership revocation.
    /// </summary>
    public async Task EnsureCanPostJournalEntriesAsync(
        Guid financialBookId,
        Guid ownerUserId,
        Guid userId,
        DateTimeOffset at,
        CancellationToken cancellationToken)
    {
        if (financialBookId == Guid.Empty)
            throw new ArgumentException("Financial book id cannot be empty.", nameof(financialBookId));
        if (ownerUserId == Guid.Empty)
            throw new ArgumentException("Owner user id cannot be empty.", nameof(ownerUserId));
        if (userId == Guid.Empty)
            throw new ArgumentException("User id cannot be empty.", nameof(userId));
        if (Database.CurrentTransaction is null)
            throw new InvalidOperationException("Posting authorization must run inside a posting transaction.");
        if (ownerUserId == userId)
            return;

        var membership = await FinancialBookMembers
            .FromSqlInterpolated($@"SELECT * FROM [FinancialBookMembers] WITH (UPDLOCK, HOLDLOCK)
                WHERE [FinancialBookId] = {financialBookId}
                  AND [UserId] = {userId}
                  AND [RevokedAt] IS NULL")
            .AsNoTracking()
            .SingleOrDefaultAsync(cancellationToken);

        if (membership is null || !membership.CanPostJournalEntriesAt(at))
            throw new JournalEntryAccessDeniedException();
    }

    /// <summary>
    /// Must be called inside ExecuteInTransactionAsync. Account rows are locked
    /// in deterministic order until the journal entry is committed, preventing
    /// concurrent postings from spending the same available balance.
    /// </summary>
    public async Task EnsureCanPostAsync(
        Guid financialBookId,
        IReadOnlyCollection<JournalLine> lines,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(lines);
        if (financialBookId == Guid.Empty || lines.Count == 0)
            return;
        if (Database.CurrentTransaction is null)
            throw new InvalidOperationException("Account balance validation must run inside a posting transaction.");

        // Posting and hierarchy changes must coordinate before either workflow
        // acquires account-row locks. Posting takes a transaction-scoped shared
        // lock; hierarchy changes take the matching exclusive lock. This prevents
        // a serializable hierarchy read from deadlocking with a posting lock
        // conversion while the journal entry's account foreign keys are checked.
        var hierarchyResource = $"ArtaFin:AccountHierarchy:{financialBookId:N}";
        await Database.ExecuteSqlInterpolatedAsync(
            $"DECLARE @result int; EXEC @result = sys.sp_getapplock @Resource = {hierarchyResource}, @LockMode = 'Shared', @LockOwner = 'Transaction', @LockTimeout = 10000; IF @result < 0 THROW 51003, 'Unable to acquire account-hierarchy posting lock.', 1;",
            cancellationToken);

        var proposedLines = lines
            .GroupBy(line => line.AccountId)
            .OrderBy(group => group.Key)
            .ToArray();

        foreach (var proposed in proposedLines)
        {
            var accountId = proposed.Key;

            // UPDLOCK + HOLDLOCK keeps a per-account write lock until transaction end.
            var lockedAccountId = await Accounts
                .FromSqlInterpolated($@"SELECT * FROM [Accounts] WITH (UPDLOCK, HOLDLOCK)
                    WHERE [FinancialBookId] = {financialBookId} AND [Id] = {accountId}")
                .AsNoTracking()
                .Select(account => account.Id)
                .SingleOrDefaultAsync(cancellationToken);

            if (lockedAccountId == Guid.Empty)
                throw new InvalidOperationException("A journal line references an account that no longer exists.");

            // Read policy after acquiring the lock; a tracked account loaded by the
            // command handler before the transaction may contain a stale policy.
            var account = await Accounts
                .AsNoTracking()
                .Where(item => item.FinancialBookId == financialBookId && item.Id == accountId)
                .Select(item => new { item.NormalBalance, item.BalancePolicy, item.Status })
                .SingleAsync(cancellationToken);

            if (account.Status != AccountStatus.Active)
                throw new JournalEntryAccountUnavailableException();

            if (account.BalancePolicy == AccountBalancePolicy.AllowNegative)
                continue;

            var totals = await JournalEntries
                .AsNoTracking()
                .Where(entry => entry.FinancialBookId == financialBookId)
                .SelectMany(entry => entry.Lines, (entry, line) => new
                {
                    line.AccountId,
                    line.Side,
                    Amount = EF.Property<decimal>(line, "_amount")
                })
                .Where(line => line.AccountId == accountId)
                .GroupBy(line => line.AccountId)
                .Select(group => new
                {
                    Debits = group.Sum(line =>
                        line.Side == PostingSide.Debit ? line.Amount : 0m),
                    Credits = group.Sum(line =>
                        line.Side == PostingSide.Credit ? line.Amount : 0m)
                })
                .SingleOrDefaultAsync(cancellationToken);

            var currentBalance = account.NormalBalance == AccountNormalBalance.Debit
                ? (totals?.Debits ?? 0m) - (totals?.Credits ?? 0m)
                : (totals?.Credits ?? 0m) - (totals?.Debits ?? 0m);

            var proposedDelta = proposed.Sum(line =>
            {
                var increasesNormalBalance = account.NormalBalance == AccountNormalBalance.Debit
                    ? line.Side == PostingSide.Debit
                    : line.Side == PostingSide.Credit;

                return increasesNormalBalance ? line.Amount.Amount : -line.Amount.Amount;
            });

            var projectedBalance = currentBalance + proposedDelta;
            // Existing negative balances may come from legacy history. Permit
            // corrective postings that improve them, but never worsen them.
            if (projectedBalance < 0m && proposedDelta < 0m)
                throw new AccountNegativeBalanceException(accountId, projectedBalance);
        }
    }

    private static string DescribeConcurrencyConflict(DbUpdateConcurrencyException exception) =>
        string.Join(" | ", exception.Entries.Select(entry =>
        {
            var key = entry.Properties
                .Where(property => property.Metadata.IsPrimaryKey())
                .Select(property => $"{property.Metadata.Name}={property.CurrentValue ?? property.OriginalValue}");
            var tokens = entry.Properties
                .Where(property => property.Metadata.IsConcurrencyToken)
                .Select(property => property.Metadata.Name);

            return $"{entry.Metadata.ClrType.Name} state={entry.State}; key=[{string.Join(", ", key)}]; concurrencyTokens=[{string.Join(", ", tokens)}]";
        }));

    private void LogConcurrencyConflict(
        DbUpdateConcurrencyException exception,
        string diagnostics)
    {
        logger?.LogError(
            exception,
            "EF Core optimistic concurrency conflict. Affected entries: {ConcurrencyEntries}",
            diagnostics);
    }

    private void EnsureAccountHierarchyChangesAreImmutable()
    {
        ChangeTracker.DetectChanges();
        if (ChangeTracker.Entries<AccountHierarchyChange>()
            .Any(entry => entry.State is EntityState.Modified or EntityState.Deleted))
        {
            throw new InvalidOperationException(
                "Account hierarchy audit records are append-only and cannot be modified or deleted.");
        }
    }

    private void EnsureFixedAssetEventsAreImmutable()
    {
        ChangeTracker.DetectChanges();
        if (ChangeTracker.Entries<FixedAssetEvent>()
            .Any(entry => entry.State is EntityState.Modified or EntityState.Deleted))
        {
            throw new InvalidOperationException(
                "Fixed-asset audit events are append-only and cannot be modified or deleted.");
        }
    }

    private void EnsureFixedAssetDepreciationRecordsAreImmutable()
    {
        ChangeTracker.DetectChanges();
        if (ChangeTracker.Entries<FixedAssetDepreciationPolicy>()
                .Any(entry => entry.State is EntityState.Modified or EntityState.Deleted) ||
            ChangeTracker.Entries<FixedAssetDepreciationRun>()
                .Any(entry => entry.State is EntityState.Modified or EntityState.Deleted))
        {
            throw new InvalidOperationException(
                "Fixed-asset depreciation policies and runs are immutable and append-only.");
        }
    }

    private void EnsureFinancialPeriodEventsAreImmutable()
    {
        ChangeTracker.DetectChanges();
        if (ChangeTracker.Entries<FinancialPeriodEvent>()
            .Any(entry => entry.State is EntityState.Modified or EntityState.Deleted))
        {
            throw new InvalidOperationException(
                "Financial period audit events are append-only and cannot be modified or deleted.");
        }
    }

    private void EnsureFinancialObligationPaymentsAreImmutable()
    {
        ChangeTracker.DetectChanges();
        foreach (var entry in ChangeTracker.Entries<FinancialObligationPayment>())
        {
            if (entry.State == EntityState.Deleted)
                throw new InvalidOperationException("Posted financial obligation payments cannot be deleted.");
            if (entry.State != EntityState.Modified)
                continue;

            var changedProperties = entry.Properties
                .Where(property => property.IsModified)
                .Select(property => property.Metadata.Name)
                .ToHashSet(StringComparer.Ordinal);
            var reversalProperties = new[]
            {
                nameof(FinancialObligationPayment.ReversedAt),
                nameof(FinancialObligationPayment.ReversedBy),
                nameof(FinancialObligationPayment.ReversalJournalEntryId),
                nameof(FinancialObligationPayment.ReversalReason),
                nameof(FinancialObligationPayment.ReversalIdempotencyKey),
                nameof(FinancialObligationPayment.ReversalRequestHash)
            };
            var isAllowedReversal = entry.Property(nameof(FinancialObligationPayment.ReversedAt)).OriginalValue is null &&
                entry.Property(nameof(FinancialObligationPayment.ReversedAt)).CurrentValue is not null &&
                changedProperties.Count == reversalProperties.Length &&
                reversalProperties.All(changedProperties.Contains);
            if (!isAllowedReversal)
                throw new InvalidOperationException(
                    "Posted financial obligation payment facts are immutable; only a one-way reversal transition is allowed.");
        }

        var changedAllocations = ChangeTracker.Entries<FinancialObligationPaymentAllocation>()
            .Any(entry => entry.State is EntityState.Modified or EntityState.Deleted);
        if (changedAllocations)
            throw new InvalidOperationException(
                "Posted financial obligation payment allocations are immutable and cannot be modified or deleted.");
    }

    private void EnsureBankLoanDisbursementsAreImmutable()
    {
        ChangeTracker.DetectChanges();
        var changed = ChangeTracker.Entries<BankLoanDisbursement>()
            .Any(entry => entry.State is EntityState.Modified or EntityState.Deleted);
        if (changed)
            throw new InvalidOperationException(
                "Bank loan disbursement records are immutable and cannot be modified or deleted.");
    }

    private void EnsureBankLoanInstallmentPaymentsAreImmutable()
    {
        ChangeTracker.DetectChanges();

        foreach (var entry in ChangeTracker.Entries<BankLoanInstallmentPayment>())
        {
            if (entry.State == EntityState.Deleted)
                throw new InvalidOperationException("Bank loan installment payments cannot be deleted.");

            if (entry.State != EntityState.Modified)
                continue;

            var changedProperties = entry.Properties
                .Where(property => property.IsModified)
                .Select(property => property.Metadata.Name)
                .ToArray();

            var reversalProperties = new[]
            {
                nameof(BankLoanInstallmentPayment.ReversedAt),
                nameof(BankLoanInstallmentPayment.ReversedBy),
                nameof(BankLoanInstallmentPayment.ReversalJournalEntryId),
                nameof(BankLoanInstallmentPayment.ReversalReason),
                nameof(BankLoanInstallmentPayment.ReversalIdempotencyKey),
                nameof(BankLoanInstallmentPayment.ReversalRequestHash)
            };

            var isAllowedReversal =
                entry.Property(nameof(BankLoanInstallmentPayment.ReversedAt)).OriginalValue is null &&
                entry.Property(nameof(BankLoanInstallmentPayment.ReversedAt)).CurrentValue is not null &&
                changedProperties.Length == reversalProperties.Length &&
                reversalProperties.All(changedProperties.Contains);

            if (!isAllowedReversal)
                throw new InvalidOperationException(
                    "Bank loan installment payments are immutable except for recording a single reversal.");
        }
    }

    private void EnsureFinancialObligationInstallmentsAreImmutable()
    {
        ChangeTracker.DetectChanges();
        var changedInstallments = ChangeTracker.Entries<FinancialObligationInstallment>()
            .Any(entry => entry.State is EntityState.Modified or EntityState.Deleted);
        if (changedInstallments)
            throw new InvalidOperationException(
                "Financial obligation installment terms are immutable and cannot be modified or deleted.");
    }

    private void EnsureBankLoanPaymentSchedulesAreImmutable()
    {
        ChangeTracker.DetectChanges();

        foreach (var installment in ChangeTracker.Entries<BankLoanPaymentScheduleLine>())
        {
            if (installment.State is EntityState.Modified or EntityState.Deleted)
                throw new InvalidOperationException(
                    "Bank loan payment schedule installments are immutable and cannot be modified or deleted.");
        }

        foreach (var entry in ChangeTracker.Entries<BankLoanPaymentSchedule>())
        {
            if (entry.State == EntityState.Deleted)
                throw new InvalidOperationException("Bank loan payment schedules cannot be deleted.");

            if (entry.State != EntityState.Modified)
                continue;

            var changedProperties = entry.Properties
                .Where(property => property.IsModified)
                .Select(property => property.Metadata.Name)
                .ToArray();

            var originalStatus = entry.Property(nameof(BankLoanPaymentSchedule.Status)).OriginalValue;
            var currentStatus = entry.Property(nameof(BankLoanPaymentSchedule.Status)).CurrentValue;
            var isAllowedFinalization =
                originalStatus is BankLoanPaymentScheduleStatus.Draft &&
                currentStatus is BankLoanPaymentScheduleStatus.Finalized &&
                changedProperties.Length == 3 &&
                changedProperties.Contains(nameof(BankLoanPaymentSchedule.Status)) &&
                changedProperties.Contains(nameof(BankLoanPaymentSchedule.FinalizedBy)) &&
                changedProperties.Contains(nameof(BankLoanPaymentSchedule.FinalizedAt));
            var isAllowedSupersession =
                originalStatus is BankLoanPaymentScheduleStatus.Finalized &&
                currentStatus is BankLoanPaymentScheduleStatus.Superseded &&
                changedProperties.Length == 1 &&
                changedProperties[0] == nameof(BankLoanPaymentSchedule.Status);

            if (!isAllowedFinalization && !isAllowedSupersession)
                throw new InvalidOperationException(
                    "Bank loan payment schedules are immutable except for finalization and supersession.");
        }
    }

    private void EnsureLeasePaymentSchedulesAreImmutable()
    {
        ChangeTracker.DetectChanges();

        foreach (var paymentEntry in ChangeTracker.Entries<LeasePaymentScheduleLine>())
        {
            if (paymentEntry.State == EntityState.Deleted)
                throw new InvalidOperationException("Lease payment schedule rows cannot be deleted.");

            if (paymentEntry.State != EntityState.Modified)
                continue;

            var changedProperties = paymentEntry.Properties
                .Where(property => property.IsModified)
                .Select(property => property.Metadata.Name)
                .ToArray();

            var isAllowedPaymentTransition =
                paymentEntry.Property(nameof(LeasePaymentScheduleLine.IsPaid)).OriginalValue is false &&
                paymentEntry.Property(nameof(LeasePaymentScheduleLine.IsPaid)).CurrentValue is true &&
                changedProperties.Length == 4 &&
                changedProperties.Contains(nameof(LeasePaymentScheduleLine.IsPaid)) &&
                changedProperties.Contains(nameof(LeasePaymentScheduleLine.JournalEntryId)) &&
                changedProperties.Contains(nameof(LeasePaymentScheduleLine.PaidBy)) &&
                changedProperties.Contains(nameof(LeasePaymentScheduleLine.PaidAt));

            if (!isAllowedPaymentTransition)
                throw new InvalidOperationException(
                    "Lease payment schedule terms are immutable; only an unpaid installment may transition to paid.");
        }

        foreach (var entry in ChangeTracker.Entries<LeasePaymentSchedule>())
        {
            if (entry.State == EntityState.Deleted)
                throw new InvalidOperationException("Lease payment schedules cannot be deleted.");

            if (entry.State != EntityState.Modified)
                continue;

            var changedProperties = entry.Properties
                .Where(property => property.IsModified)
                .Select(property => property.Metadata.Name)
                .ToArray();

            var originalStatus = entry.Property(nameof(LeasePaymentSchedule.Status)).OriginalValue;
            var currentStatus = entry.Property(nameof(LeasePaymentSchedule.Status)).CurrentValue;
            var isAllowedFinalization =
                originalStatus is LeasePaymentScheduleStatus.Draft &&
                currentStatus is LeasePaymentScheduleStatus.Finalized &&
                changedProperties.Length == 3 &&
                changedProperties.Contains(nameof(LeasePaymentSchedule.Status)) &&
                changedProperties.Contains(nameof(LeasePaymentSchedule.FinalizedBy)) &&
                changedProperties.Contains(nameof(LeasePaymentSchedule.FinalizedAt));
            var isAllowedSupersession =
                originalStatus is LeasePaymentScheduleStatus.Finalized &&
                currentStatus is LeasePaymentScheduleStatus.Superseded &&
                changedProperties.Length == 1 &&
                changedProperties[0] == nameof(LeasePaymentSchedule.Status);

            if (!isAllowedFinalization && !isAllowedSupersession)
                throw new InvalidOperationException(
                    "Lease payment schedules are immutable except for superseding a finalized version.");
        }
    }

    private void EnsureNewAccountClassificationBaselines()
    {
        ChangeTracker.DetectChanges();
        var addedAccounts = ChangeTracker.Entries<Account>()
            .Where(entry => entry.State == EntityState.Added)
            .Select(entry => entry.Entity)
            .ToArray();

        foreach (var account in addedAccounts)
        {
            var alreadyTracked = ChangeTracker.Entries<AccountCashFlowClassification>()
                .Any(entry => entry.Entity.AccountId == account.Id);
            if (!alreadyTracked)
                Set<AccountCashFlowClassification>().Add(
                    AccountCashFlowClassification.CreateBaseline(account));
        }
    }

    private void EnsureCashFlowAccountClassificationsAreImmutable()
    {
        ChangeTracker.DetectChanges();
        if (ChangeTracker.Entries<AccountCashFlowClassification>()
            .Any(entry => entry.State == EntityState.Modified))
        {
            throw new InvalidOperationException(
                "Cash-flow account classifications are immutable; append a new effective-dated row instead.");
        }

        var deletedWithoutAccount = ChangeTracker.Entries<AccountCashFlowClassification>()
            .Where(entry => entry.State == EntityState.Deleted)
            .Any(entry => !ChangeTracker.Entries<Account>()
                .Any(account => account.State == EntityState.Deleted &&
                                account.Entity.Id == entry.Entity.AccountId));
        if (deletedWithoutAccount)
        {
            throw new InvalidOperationException(
                "Cash-flow account classifications cannot be deleted independently of their account.");
        }
    }

    private void EnsureNonCashDisclosuresAreImmutable()
    {
        ChangeTracker.DetectChanges();

        var hasModifiedOrDeletedDisclosure = ChangeTracker.Entries<CashFlowNonCashDisclosure>()
            .Any(entry => entry.State is EntityState.Modified or EntityState.Deleted);

        if (hasModifiedOrDeletedDisclosure)
        {
            throw new InvalidOperationException(
                "Non-cash disclosures are immutable and cannot be modified or deleted.");
        }
    }

    private void EnsureEquityMovementCorrectionsAreImmutable()
    {
        ChangeTracker.DetectChanges();

        var hasModifiedOrDeletedCorrection =
            ChangeTracker.Entries<EquityMovementCorrection>()
                .Any(entry =>
                    entry.State is EntityState.Modified or EntityState.Deleted);

        if (hasModifiedOrDeletedCorrection)
        {
            throw new InvalidOperationException(
                "Equity movement corrections are immutable and cannot be modified or deleted.");
        }
    }

    private void EnsurePostedJournalEntriesAreImmutable()
    {
        ChangeTracker.DetectChanges();

        var hasModifiedOrDeletedEntry = ChangeTracker.Entries<JournalEntry>()
            .Any(entry => entry.State is EntityState.Modified or EntityState.Deleted);

        var hasModifiedOrDeletedLine = ChangeTracker.Entries<JournalLine>()
            .Any(line => line.State is EntityState.Modified or EntityState.Deleted);

        if (hasModifiedOrDeletedEntry || hasModifiedOrDeletedLine)
        {
            throw new InvalidOperationException(
                "Posted journal entries and their lines cannot be modified or deleted.");
        }
    }

    private static bool IsAccountHierarchyParentForeignKeyViolation(DbUpdateException exception)
    {
        var isDeletingAccount = exception.Entries
            .Any(entry => entry.Entity is Account && entry.State == EntityState.Deleted);

        if (!isDeletingAccount)
            return false;

        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current is not SqlException sqlException)
                continue;

            foreach (SqlError error in sqlException.Errors)
            {
                if (error.Number == 547 &&
                    error.Message.Contains(
                        "FK_Accounts_Accounts_FinancialBookId_ParentAccountId",
                        StringComparison.OrdinalIgnoreCase))
                    return true;
            }
        }

        return false;
    }

    private bool IsAccountDeleteForeignKeyViolation(DbUpdateException exception)
    {
        var isDeletingAccount = exception.Entries
            .Any(entry => entry.Entity is Account && entry.State == EntityState.Deleted);

        return isDeletingAccount && IsJournalLineAccountForeignKeyViolation(exception);
    }

    private static bool IsJournalLineAccountForeignKeyViolation(DbUpdateException exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current is not SqlException sqlException)
                continue;

            foreach (SqlError error in sqlException.Errors)
            {
                if (error.Number == 547 &&
                    error.Message.Contains(JournalLineAccountForeignKeyName, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
        }

        return false;
    }

    private static bool IsJournalEntryReversalUniqueViolation(DbUpdateException exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current is not SqlException sqlException)
                continue;

            foreach (SqlError error in sqlException.Errors)
            {
                var isDuplicateKey = error.Number is 2601 or 2627;
                var isReversalIndex = error.Message.Contains(
                    JournalEntryReversalUniqueIndexName, StringComparison.OrdinalIgnoreCase);

                if (isDuplicateKey && isReversalIndex)
                    return true;
            }
        }

        return false;
    }

    private static bool IsCashFlowClassificationUniqueViolation(DbUpdateException exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current is not SqlException sqlException)
                continue;

            foreach (SqlError error in sqlException.Errors)
            {
                if (error.Number is 2601 or 2627 &&
                    error.Message.Contains(CashFlowClassificationPrimaryKeyName, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
        }

        return false;
    }

    private static bool IsAccountCodeUniqueViolation(DbUpdateException exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current is not SqlException sqlException)
                continue;

            foreach (SqlError error in sqlException.Errors)
            {
                var isDuplicateKey = error.Number is 2601 or 2627;
                var isAccountCodeIndex = error.Message.Contains(
                    AccountCodeUniqueIndexName, StringComparison.OrdinalIgnoreCase);

                if (isDuplicateKey && isAccountCodeIndex)
                    return true;
            }
        }

        return false;
    }
}
