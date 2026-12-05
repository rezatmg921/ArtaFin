using ArtaFin.Application.Abstractions.Persistence;
using ArtaFin.Application.Features.Accounts.CreateAccount;
using ArtaFin.Application.Features.FixedAssets.CreateFixedAsset;
using ArtaFin.Application.Features.CashFlowAllocations;
using ArtaFin.Application.Features.CashFlowNonCashDisclosures;
using ArtaFin.Application.Features.LeaseAccounting;
using ArtaFin.Application.Features.BankLoans;
using ArtaFin.Application.Features.Accounts.DeleteAccount;
using ArtaFin.Application.Features.Accounts.ChangeAccountParent;
using ArtaFin.Application.Features.Accounts.GetAccountLedger;
using ArtaFin.Application.Features.Accounts.UpdateAccount;
using ArtaFin.Application.Features.FinancialBooks.InviteMember;
using ArtaFin.Application.Features.Expenses.CreateExpense;
using ArtaFin.Application.Features.EquityMovementCorrections;
using ArtaFin.Application.Features.Income.CreateIncome;
using ArtaFin.Application.Features.Idempotency;
using ArtaFin.Application.Features.ObligationPayments;
using ArtaFin.Application.Features.Transfers.CreateTransfer;
using ArtaFin.Application.Features.RoleManagement;
using ArtaFin.Application.Features.UserManagement;
using ArtaFin.Application.Features.FinancialBooks.ManageMember;
using ArtaFin.Application.Features.JournalEntries.CreateJournalEntry;
using ArtaFin.Application.Features.JournalEntries.ReverseJournalEntry;
using ArtaFin.Application.Features.FinancialPeriods;
using ArtaFin.Domain.Common;
using ArtaFin.Domain.Finance;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace ArtaFin.Api.Errors;

internal sealed class ApiExceptionHandler(
    IProblemDetailsService problemDetailsService) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        var (status, title, detail) = exception switch
        {
            KeyNotFoundException =>
                (StatusCodes.Status404NotFound, "Resource not found", exception.Message),
            UnauthorizedAccessException =>
                (StatusCodes.Status403Forbidden, "Access denied", exception.Message),
            ManagedUserNotFoundException =>
                (StatusCodes.Status404NotFound, "User not found", "The requested user does not exist."),
            LastAdministratorException =>
                (StatusCodes.Status409Conflict, "Last administrator protected", exception.Message),
            UnknownRoleIdsException or InvalidRoleAssignmentException =>
                (StatusCodes.Status400BadRequest, "Invalid user role assignment", exception.Message),
            InvalidRoleDetailsException or InvalidPermissionSelectionException =>
                (StatusCodes.Status400BadRequest, "Invalid role request", exception.Message),
            RoleNotFoundException =>
                (StatusCodes.Status404NotFound, "Role not found", "The requested role does not exist."),
            RoleNameAlreadyExistsException =>
                (StatusCodes.Status409Conflict, "Role name already exists", "Choose a different role name."),
            RoleInUseException or BuiltInRoleIsProtectedException =>
                (StatusCodes.Status409Conflict, "Role cannot be changed", exception.Message),
            UnknownPermissionCodesException =>
                (StatusCodes.Status400BadRequest, "Unknown permission code", exception.Message),
            PersistenceConcurrencyException concurrency =>
                (StatusCodes.Status409Conflict, "Concurrency conflict",
                    concurrency.DiagnosticDetails is null
                        ? "The resource was modified by another operation. Please reload and try again."
                        : $"The resource was modified by another operation. Diagnostics: {concurrency.DiagnosticDetails}"),
            AccountHierarchyChangeNotAllowedException =>
                (StatusCodes.Status409Conflict, "Account hierarchy change prohibited", exception.Message),
            AccountHasJournalEntriesException =>
                (StatusCodes.Status409Conflict, "Account has accounting history",
                    "The account is referenced by journal entries. Deactivate it instead of deleting it."),
            AccountHasChildAccountsException =>
                (StatusCodes.Status409Conflict, "Account has child accounts",
                    "Reassign or detach the child accounts before deleting this account."),
            AccountPreconditionFailedException =>
                (StatusCodes.Status412PreconditionFailed, "Account version mismatch",
                    "The account has changed since it was last retrieved. Fetch the latest version and retry."),
            FixedAssetNumberAlreadyExistsException =>
                (StatusCodes.Status409Conflict, "Fixed asset number already exists",
                    "A fixed asset with this number already exists in the financial book."),
            FixedAssetAccountInvalidException =>
                (StatusCodes.Status400BadRequest, "Invalid fixed asset accounts", exception.Message),
            AccountCodeAlreadyExistsException =>
                (StatusCodes.Status409Conflict, "Account code already exists",
                    "An account with this code already exists in the financial book."),
            FinancialBookAccessDeniedException or FinancialBookManagementDeniedException or JournalEntryAccessDeniedException =>
                (StatusCodes.Status404NotFound, "Financial book not found",
                    "The financial book was not found or is not accessible."),
            CashFlowSourceLineNotFoundException or CashFlowAllocationSetNotFoundException =>
                (StatusCodes.Status404NotFound, "Cash-flow allocation source not found",
                    "The source journal line or allocation set was not found in this financial book."),
            CashFlowAllocationDraftAlreadyExistsException or CashFlowAllocationRevisionConflictException or CashFlowAllocationStateConflictException =>
                (StatusCodes.Status409Conflict, "Cash-flow allocation conflict",
                    "An active draft already exists or the allocation set cannot transition from its current state."),
            AccountLedgerNotFoundException =>
                (StatusCodes.Status404NotFound, "Account not found",
                    "The account was not found in this financial book."),
            FinancialBookMemberNotFoundException =>
                (StatusCodes.Status404NotFound, "Financial book member not found",
                    "The membership was not found in this financial book."),
            FinancialBookMemberNotActiveException =>
                (StatusCodes.Status409Conflict, "Membership is not active",
                    "The membership has already been revoked and cannot be changed again."),
            IdempotencyKeyConflictException =>
                (StatusCodes.Status409Conflict, "Idempotency key conflict",
                    "This Idempotency-Key has already been used for a different financial request."),
            FinancialObligationPaymentAlreadyReversedException => 
                (StatusCodes.Status409Conflict, "Payment already reversed",
                    "This obligation payment has already been reversed with a different request."),
            FinancialPeriodNotFoundException =>
                (StatusCodes.Status404NotFound, "Financial period not found", "The financial period was not found in this financial book."),
            FinancialPeriodOverlapException =>
                (StatusCodes.Status409Conflict, "Financial period overlaps", "Financial periods in the same financial book cannot overlap."),
            FinancialPeriodClosedException =>
                (StatusCodes.Status409Conflict, "Financial period is closed", exception.Message),
            JournalEntryAlreadyReversedException =>
                (StatusCodes.Status409Conflict, "Journal entry already reversed",
                    "This journal entry already has a reversal entry."),
            JournalEntryLinkedToPaymentException =>
                (StatusCodes.Status409Conflict, "Payment journal entry protected",
                    "Reverse the obligation payment through its dedicated reversal workflow."),
            JournalEntryLinkedToFixedAssetException =>
                (StatusCodes.Status409Conflict, "Fixed-asset journal entry protected",
                    "Fixed-asset lifecycle entries require a dedicated correction workflow and cannot be reversed directly."),
            AccountNegativeBalanceException =>
                (StatusCodes.Status409Conflict, "Insufficient account balance",
                    "The posting would make an account with PreventNegative policy have a negative balance. Review the account balance or change its policy if overdraft is permitted."),
            CashFlowNonCashDisclosureSourceNotFoundException =>
                (StatusCodes.Status404NotFound, "Non-cash disclosure source not found",
                    "The source journal line was not found in this financial book."),
            CashFlowNonCashDisclosureAlreadyExistsException =>
                (StatusCodes.Status409Conflict, "Non-cash disclosure already exists",
                    "This journal line already has a non-cash disclosure."),
            BankLoanInstallmentPaymentNotFoundException =>
                (StatusCodes.Status404NotFound, "Bank-loan installment payment not found",
                    "The bank-loan installment payment was not found in this financial book."),
            BankLoanInstallmentPaymentAlreadyReversedException =>
                (StatusCodes.Status409Conflict, "Payment already reversed",
                    "This bank-loan installment payment has already been reversed with a different request."),
            BankLoanContractNotFoundException =>
                (StatusCodes.Status404NotFound, "Bank loan contract not found",
                    "The bank loan contract was not found in this financial book."),
            BankLoanPaymentScheduleNotFoundException =>
                (StatusCodes.Status404NotFound, "Bank loan payment schedule not found",
                    "The payment schedule was not found for this bank loan contract."),
            BankLoanPaymentScheduleDraftAlreadyExistsException or BankLoanPaymentScheduleStateConflictException =>
                (StatusCodes.Status409Conflict, "Bank loan payment schedule conflict", exception.Message),
            LeaseContractNotFoundException =>
                (StatusCodes.Status404NotFound, "Lease contract not found",
                    "The lease contract was not found in this financial book."),
            LeasePaymentScheduleNotFoundException =>
                (StatusCodes.Status404NotFound, "Lease payment schedule not found",
                    "The payment schedule was not found for this lease contract."),
            LeasePaymentScheduleDraftAlreadyExistsException or LeasePaymentScheduleStateConflictException =>
                (StatusCodes.Status409Conflict, "Lease payment schedule conflict", exception.Message),
            LeaseContractNumberAlreadyExistsException =>
                (StatusCodes.Status409Conflict, "Lease contract number already exists",
                    "A lease contract with this number already exists in the financial book."),
            LeaseContractAccountInvalidException =>
                (StatusCodes.Status400BadRequest, "Invalid lease contract accounts", exception.Message),
            CashFlowNonCashDisclosureSourceInvalidException =>
                (StatusCodes.Status400BadRequest, "Invalid non-cash disclosure source", exception.Message),
            EquityMovementCorrectionConflictException =>
                (StatusCodes.Status409Conflict, "Equity movement correction conflict", exception.Message),
            CashFlowSourceLineInvalidException =>
                (StatusCodes.Status400BadRequest, "Invalid cash-flow source line", exception.Message),
            Microsoft.AspNetCore.Http.BadHttpRequestException =>
                (StatusCodes.Status400BadRequest, "Invalid request body",
                    "The request body is invalid or contains values that cannot be parsed."),
            DomainException =>
                (StatusCodes.Status400BadRequest, "Invalid accounting operation", exception.Message),
            ArgumentException =>
                (StatusCodes.Status400BadRequest, "Invalid request", exception.Message),
            JournalEntryAccountUnavailableException =>
                (StatusCodes.Status400BadRequest, "Journal entry account unavailable",
                    "One or more accounts are unavailable in this financial book."),
            JournalEntryBaseCurrencyMismatchException =>
                (StatusCodes.Status400BadRequest, "Journal entry currency mismatch",
                    "Every journal line must use the financial book's base currency."),
            ExpenseAccountsMustBeDifferentException or ExpenseAccountTypeInvalidException or ExpensePaymentAccountTypeInvalidException =>
                (StatusCodes.Status400BadRequest, "Invalid expense accounts", exception.Message),
            IncomeAccountsMustBeDifferentException or IncomeAccountTypeInvalidException or IncomeDepositAccountTypeInvalidException =>
                (StatusCodes.Status400BadRequest, "Invalid income accounts", exception.Message),
            TransferAccountsMustBeDifferentException or TransferAccountTypeInvalidException =>
                (StatusCodes.Status400BadRequest, "Invalid transfer accounts", exception.Message),
            InviteTargetUserNotFoundException =>
                (StatusCodes.Status404NotFound, "User not found",
                    "The specified user was not found or is not active."),
            FinancialBookMemberAlreadyExistsException =>
                (StatusCodes.Status409Conflict, "Membership already exists",
                    "The user is already the owner or a member of this financial book."),
            _ => (0, string.Empty, string.Empty)
        };

        if (status == 0)
            return false;

        httpContext.Response.StatusCode = status;
        return await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = new ProblemDetails
            {
                Status = status,
                Title = title,
                Detail = detail,
                Type = "about:blank",
                Extensions = { ["traceId"] = httpContext.TraceIdentifier }
            }
        });
    }
}
