using System.Globalization;
using ArtaFin.Application.Abstractions.Persistence;
using ArtaFin.Application.Abstractions.Security;
using ArtaFin.Application.Features.Idempotency;
using ArtaFin.Application.Features.JournalEntries.CreateJournalEntry;
using ArtaFin.Domain.Common;
using ArtaFin.Domain.Finance;
using ArtaFin.Domain.Obligations;

namespace ArtaFin.Application.Features.BankLoans;

public sealed record CreateBankLoanInstallmentPaymentResult(
    Guid PaymentId, Guid JournalEntryId, bool WasAlreadyCreated);

public sealed record ReverseBankLoanInstallmentPaymentResult(
    Guid PaymentId, Guid ReversalJournalEntryId, bool WasAlreadyReversed);

public sealed record BankLoanInstallmentPaymentSnapshot(
    Guid Id, Guid FinancialBookId, Guid BankLoanContractId,
    Guid PaymentScheduleId, Guid ScheduleLineId, Guid CashAccountId,
    Guid? InterestExpenseAccountId, Guid JournalEntryId,
    decimal PrincipalAmount, decimal InterestAmount, decimal Amount,
    string Currency, DateOnly PaymentDate, string Description,
    string? Reference, Guid CreatedBy, DateTimeOffset CreatedAt,
    bool IsReversed, DateTimeOffset? ReversedAt, Guid? ReversedBy,
    Guid? ReversalJournalEntryId, string? ReversalReason);

/// <summary>
/// Posts principal and interest portions of a bank-loan installment in one
/// serializable unit of work. Contractual fees and late charges are deliberately
/// excluded until their contract-specific rules are modeled.
/// </summary>
public sealed class BankLoanInstallmentPaymentService(
    ICurrentUser currentUser,
    IFinancialBookRepository financialBookRepository,
    IBankLoanContractRepository contractRepository,
    IBankLoanPaymentScheduleRepository scheduleRepository,
    IFinancialObligationRepository obligationRepository,
    IAccountRepository accountRepository,
    IBankLoanInstallmentPaymentRepository paymentRepository,
    IJournalEntryRepository journalEntryRepository,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
{
    public async Task<CreateBankLoanInstallmentPaymentResult> CreateAsync(
        Guid financialBookId, Guid contractId, Guid scheduleId, Guid scheduleLineId,
        Guid cashAccountId, Guid? interestExpenseAccountId,
        decimal principalAmount, decimal interestAmount, string currency,
        DateOnly paymentDate, string description, string? reference,
        string idempotencyKey, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(idempotencyKey))
            throw new ArgumentException("Idempotency-Key is required.", nameof(idempotencyKey));
        var key = idempotencyKey.Trim().ToUpperInvariant();
        IdempotencyRequestHash.ValidateKey(key);
        if (string.IsNullOrWhiteSpace(description))
            throw new ArgumentException("Payment description is required.", nameof(description));
        var normalizedDescription = description.Trim();
        var principal = new Money(principalAmount, currency);
        var interest = new Money(interestAmount, currency);
        if (principal.Amount < 0m || interest.Amount < 0m ||
            principal.Amount == 0m && interest.Amount == 0m)
            throw new ArgumentOutOfRangeException(nameof(principalAmount),
                "A payment must contain a positive principal or interest amount.");
        if (!StringComparer.Ordinal.Equals(principal.Currency, interest.Currency))
            throw new DomainException("Principal and interest must use the same currency.");

        var book = await EnsureCanManageAsync(financialBookId, cancellationToken);
        var userId = currentUser.UserId;
        var hash = IdempotencyRequestHash.Compute(
            contractId.ToString("N"), scheduleId.ToString("N"), scheduleLineId.ToString("N"),
            cashAccountId.ToString("N"), interestExpenseAccountId?.ToString("N") ?? string.Empty,
            principal.Amount.ToString("G29", CultureInfo.InvariantCulture),
            interest.Amount.ToString("G29", CultureInfo.InvariantCulture), principal.Currency,
            paymentDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            normalizedDescription, reference?.Trim() ?? string.Empty);

        CreateBankLoanInstallmentPaymentResult? result = null;
        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            await unitOfWork.AcquireFinancialBookPeriodLockAsync(book.Id, ct);
            await unitOfWork.EnsureCanPostJournalEntriesAsync(
                book.Id, book.OwnerId, userId, timeProvider.GetUtcNow(), ct);
            await unitOfWork.AcquireIdempotencyLockAsync(book.Id, userId, key, ct);

            var existing = await paymentRepository.GetByIdempotencyKeyAsync(
                book.Id, userId, key, ct);
            if (existing is not null)
            {
                if (!StringComparer.Ordinal.Equals(existing.RequestHash, hash))
                    throw new IdempotencyKeyConflictException();
                result = new CreateBankLoanInstallmentPaymentResult(
                    existing.Id, existing.JournalEntryId, true);
                return;
            }

            await unitOfWork.EnsureAccountingDateIsOpenAsync(book.Id, paymentDate, ct);
            if (!StringComparer.Ordinal.Equals(principal.Currency, book.BaseCurrency.Code))
                throw new DomainException("Bank-loan installment payments must use the financial book base currency.");

            var contract = await contractRepository.GetByIdAsync(book.Id, contractId, ct);
            if (contract is null)
                throw new BankLoanContractNotFoundException();
            if (contract.Status != BankLoanContractStatus.Active)
                throw new BankLoanPaymentScheduleStateConflictException(
                    "Payments can only be posted for an active bank loan contract.");
            if (paymentDate < contract.DisbursementDate)
                throw new DomainException("Payment date cannot be earlier than the loan disbursement date.");

            var schedule = await scheduleRepository.GetByIdAsync(
                book.Id, contractId, scheduleId, ct);
            if (schedule is null)
                throw new BankLoanPaymentScheduleNotFoundException();
            var latest = await scheduleRepository.GetLatestAsync(book.Id, contractId, ct);
            if (schedule.Status != BankLoanPaymentScheduleStatus.Finalized ||
                latest is null || latest.Id != schedule.Id)
                throw new BankLoanPaymentScheduleStateConflictException(
                    "Payments can only be posted against the latest finalized schedule.");

            var line = schedule.Installments.SingleOrDefault(x => x.Id == scheduleLineId);
            if (line is null)
                throw new DomainException("The installment does not belong to the selected payment schedule.");

            var obligation = await obligationRepository.GetByIdAsync(
                book.Id, contract.FinancialObligationId, ct);
            if (obligation is null)
                throw new InvalidOperationException("The bank-loan financial obligation was not found.");
            if (obligation.Kind != FinancialObligationKind.Loan ||
                obligation.Direction != FinancialObligationDirection.Payable ||
                obligation.Status == FinancialObligationStatus.Cancelled ||
                obligation.ControlAccountId == Guid.Empty)
                throw new DomainException("The linked financial obligation is not an active loan payable.");
            if (!StringComparer.Ordinal.Equals(obligation.Currency, principal.Currency))
                throw new DomainException("Payment currency must match the loan obligation currency.");

            var cashAccount = await accountRepository.GetByIdAsync(book.Id, cashAccountId, ct);
            if (cashAccount is null || cashAccount.Status != AccountStatus.Active ||
                cashAccount.Type != AccountType.Asset)
                throw new DomainException("An active cash or bank asset account in this financial book is required.");

            var liabilityAccount = await accountRepository.GetByIdAsync(
                book.Id, obligation.ControlAccountId, ct);
            if (liabilityAccount is null || liabilityAccount.Status != AccountStatus.Active ||
                liabilityAccount.Type != AccountType.Liability)
                throw new DomainException("The loan control account must be an active liability account.");

            Account? interestAccount = null;
            if (interest.Amount > 0m)
            {
                if (!interestExpenseAccountId.HasValue || interestExpenseAccountId == Guid.Empty)
                    throw new DomainException("An interest expense account is required when interest is paid.");
                interestAccount = await accountRepository.GetByIdAsync(
                    book.Id, interestExpenseAccountId.Value, ct);
                if (interestAccount is null || interestAccount.Status != AccountStatus.Active ||
                    interestAccount.Type != AccountType.Expense)
                    throw new DomainException("The interest account must be an active expense account.");
            }

            var alreadyPaid = await paymentRepository.GetPaidAmountsForScheduleLineAsync(
                book.Id, line.Id, ct);
            if (principal.Amount > line.PrincipalComponentAmount - alreadyPaid.Principal ||
                interest.Amount > line.InterestComponentAmount - alreadyPaid.Interest)
                throw new DomainException("Payment exceeds the outstanding principal or interest of this installment.");

            var total = new Money(principal.Amount + interest.Amount, principal.Currency);
            var lines = new List<JournalLine>();
            if (principal.Amount > 0m)
                lines.Add(new JournalLine(liabilityAccount.Id, PostingSide.Debit, principal));
            if (interest.Amount > 0m)
                lines.Add(new JournalLine(interestAccount!.Id, PostingSide.Debit, interest));
            lines.Add(new JournalLine(cashAccount.Id, PostingSide.Credit, total));

            var now = timeProvider.GetUtcNow();
            var journalEntry = JournalEntry.Post(
                Guid.NewGuid(), book.Id, now, normalizedDescription, lines,
                userId, key, hash, accountingDate: paymentDate);
            var payment = BankLoanInstallmentPayment.Create(
                Guid.NewGuid(), book.Id, contract.Id, schedule.Id, line.Id,
                cashAccount.Id, interestAccount?.Id, journalEntry.Id,
                principal.Amount, interest.Amount, principal.Currency,
                paymentDate, normalizedDescription, reference, userId, now, key, hash);

            await unitOfWork.EnsureCanPostAsync(book.Id, journalEntry.Lines, ct);
            await journalEntryRepository.AddAsync(journalEntry, ct);
            await paymentRepository.AddAsync(payment, ct);
            await unitOfWork.SaveChangesAsync(ct);
            result = new CreateBankLoanInstallmentPaymentResult(payment.Id, journalEntry.Id, false);
        }, cancellationToken);

        return result ?? throw new InvalidOperationException(
            "Bank-loan installment payment transaction completed without a result.");
    }

    public async Task<IReadOnlyList<BankLoanInstallmentPaymentSnapshot>> ListByScheduleLineAsync(
        Guid financialBookId, Guid scheduleLineId, CancellationToken cancellationToken)
    {
        await EnsureCanReadAsync(financialBookId, cancellationToken);
        var items = await paymentRepository.ListByScheduleLineAsync(
            financialBookId, scheduleLineId, cancellationToken);
        return items.Select(x => new BankLoanInstallmentPaymentSnapshot(
            x.Id, x.FinancialBookId, x.BankLoanContractId, x.PaymentScheduleId,
            x.ScheduleLineId, x.CashAccountId, x.InterestExpenseAccountId,
            x.JournalEntryId, x.PrincipalAmount, x.InterestAmount, x.Amount,
            x.Currency, x.PaymentDate, x.Description, x.Reference,
            x.CreatedBy, x.CreatedAt, x.ReversedAt.HasValue, x.ReversedAt,
            x.ReversedBy, x.ReversalJournalEntryId, x.ReversalReason)).ToArray();
    }

    public async Task<ReverseBankLoanInstallmentPaymentResult> ReverseAsync(
        Guid financialBookId, Guid paymentId, string reason,
        string idempotencyKey, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(reason))
            throw new ArgumentException("A reversal reason is required.", nameof(reason));
        var normalizedReason = reason.Trim();
        if (normalizedReason.Length > BankLoanInstallmentPayment.MaxReversalReasonLength)
            throw new ArgumentException(
                $"Reversal reason cannot exceed {BankLoanInstallmentPayment.MaxReversalReasonLength} characters.",
                nameof(reason));
        if (string.IsNullOrWhiteSpace(idempotencyKey))
            throw new ArgumentException("Idempotency-Key is required.", nameof(idempotencyKey));

        var normalizedKey = idempotencyKey.Trim().ToUpperInvariant();
        IdempotencyRequestHash.ValidateKey(normalizedKey);
        var book = await EnsureCanManageAsync(financialBookId, cancellationToken);
        var userId = currentUser.UserId;
        var hash = IdempotencyRequestHash.Compute(
            "bank-loan-installment-payment-reversal",
            paymentId.ToString("N"), normalizedReason);

        ReverseBankLoanInstallmentPaymentResult? result = null;
        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            await unitOfWork.AcquireFinancialBookPeriodLockAsync(book.Id, ct);
            await unitOfWork.EnsureCanPostJournalEntriesAsync(
                book.Id, book.OwnerId, userId, timeProvider.GetUtcNow(), ct);
            await unitOfWork.AcquireIdempotencyLockAsync(book.Id, userId, normalizedKey, ct);

            var payment = await paymentRepository.GetByIdAsync(book.Id, paymentId, ct);
            if (payment is null)
                throw new BankLoanInstallmentPaymentNotFoundException();

            var existingReversalRequest = await journalEntryRepository.GetByIdempotencyKeyAsync(
                book.Id, userId, normalizedKey, ct);
            if (existingReversalRequest is not null)
            {
                if (!StringComparer.Ordinal.Equals(existingReversalRequest.RequestHash, hash))
                    throw new IdempotencyKeyConflictException();
                if (payment.ReversalJournalEntryId == existingReversalRequest.Id)
                {
                    result = new ReverseBankLoanInstallmentPaymentResult(
                        payment.Id, existingReversalRequest.Id, true);
                    return;
                }
                throw new IdempotencyKeyConflictException();
            }

            if (payment.ReversedAt.HasValue)
            {
                if (payment.ReversedBy == userId &&
                    StringComparer.Ordinal.Equals(payment.ReversalIdempotencyKey, normalizedKey))
                {
                    if (!StringComparer.Ordinal.Equals(payment.ReversalRequestHash, hash))
                        throw new IdempotencyKeyConflictException();
                    result = new ReverseBankLoanInstallmentPaymentResult(
                        payment.Id, payment.ReversalJournalEntryId!.Value, true);
                    return;
                }

                throw new BankLoanInstallmentPaymentAlreadyReversedException();
            }

            var originalJournalEntry = await journalEntryRepository.GetByIdAsync(
                book.Id, payment.JournalEntryId, ct);
            if (originalJournalEntry is null)
                throw new InvalidOperationException(
                    "The bank-loan payment's original journal entry was not found.");

            if (await journalEntryRepository.HasReversalAsync(
                    book.Id, originalJournalEntry.Id, ct))
                throw new BankLoanInstallmentPaymentAlreadyReversedException();

            if (originalJournalEntry.Lines.Any(line =>
                    !StringComparer.Ordinal.Equals(line.Amount.Currency, book.BaseCurrency.Code)))
                throw new DomainException(
                    "The payment journal entry currency does not match the financial book base currency.");

            var now = timeProvider.GetUtcNow();
            var accountingDate = book.GetAccountingDate(now);
            await unitOfWork.EnsureAccountingDateIsOpenAsync(book.Id, accountingDate, ct);

            var reversal = JournalEntry.Reverse(
                Guid.NewGuid(), originalJournalEntry, now,
                $"Bank-loan installment payment reversal: {normalizedReason}",
                userId, normalizedKey, hash, accountingDate);

            payment.MarkReversed(
                reversal.Id, userId, now, normalizedReason, normalizedKey, hash);

            await unitOfWork.EnsureCanPostAsync(book.Id, reversal.Lines, ct);
            await journalEntryRepository.AddAsync(reversal, ct);
            await unitOfWork.SaveChangesAsync(ct);

            result = new ReverseBankLoanInstallmentPaymentResult(
                payment.Id, reversal.Id, false);
        }, cancellationToken);

        return result ?? throw new InvalidOperationException(
            "Bank-loan installment payment reversal transaction completed without a result.");
    }

    private async Task<FinancialBook> EnsureCanReadAsync(
        Guid financialBookId, CancellationToken cancellationToken)
    {
        var book = await financialBookRepository.GetByIdAsync(financialBookId, cancellationToken);
        if (book is null)
            throw new JournalEntryAccessDeniedException();
        if (book.IsOwnedBy(currentUser.UserId))
            return book;
        var member = await financialBookRepository.GetMemberAsync(
            financialBookId, currentUser.UserId, cancellationToken);
        if (member is null || !member.IsActiveAt(timeProvider.GetUtcNow()))
            throw new JournalEntryAccessDeniedException();
        return book;
    }

    private async Task<FinancialBook> EnsureCanManageAsync(
        Guid financialBookId, CancellationToken cancellationToken)
    {
        var book = await EnsureCanReadAsync(financialBookId, cancellationToken);
        if (book.IsOwnedBy(currentUser.UserId))
            return book;
        var member = await financialBookRepository.GetMemberAsync(
            financialBookId, currentUser.UserId, cancellationToken);
        if (member is null || !member.CanPostJournalEntriesAt(timeProvider.GetUtcNow()))
            throw new JournalEntryAccessDeniedException();
        return book;
    }
}
public sealed class BankLoanInstallmentPaymentNotFoundException : Exception { }
public sealed class BankLoanInstallmentPaymentAlreadyReversedException : Exception { }
