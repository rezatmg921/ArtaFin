using ArtaFin.Application.Features.BankLoans;
using ArtaFin.Domain.Finance;

namespace ArtaFin.Api.Endpoints;

internal static class BankLoanInstallmentPaymentEndpoints
{
    public static IEndpointRouteBuilder MapBankLoanInstallmentPaymentEndpoints(
        this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost(
                "/api/financial-books/{financialBookId:guid}/bank-loan-installment-lines/{scheduleLineId:guid}/payments",
                CreateAsync)
            .WithName("CreateBankLoanInstallmentPayment")
            .WithTags("BankLoans")
            .RequireAuthorization("Permission:Installments.Pay")
            .Produces<CreateBankLoanInstallmentPaymentResponse>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        endpoints.MapPost(
                "/api/financial-books/{financialBookId:guid}/bank-loan-installment-payments/{paymentId:guid}/reverse",
                ReverseAsync)
            .WithName("ReverseBankLoanInstallmentPayment")
            .WithTags("BankLoans")
            .RequireAuthorization("Permission:BankLoans.Reverse")
            .Produces<ReverseBankLoanInstallmentPaymentResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        endpoints.MapGet(
                "/api/financial-books/{financialBookId:guid}/bank-loan-installment-lines/{scheduleLineId:guid}/payments",
                ListAsync)
            .WithName("ListBankLoanInstallmentPayments")
            .WithTags("BankLoans")
            .RequireAuthorization("Permission:BankLoans.Read")
            .Produces<IReadOnlyList<BankLoanInstallmentPaymentResponse>>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        return endpoints;
    }

    private static async Task<IResult> CreateAsync(
        Guid financialBookId,
        Guid scheduleLineId,
        CreateBankLoanInstallmentPaymentRequest request,
        BankLoanInstallmentPaymentService service,
        HttpRequest httpRequest,
        CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();
        var idempotencyKey = IdempotencyKeyHeader.Read(httpRequest, errors);
        if (idempotencyKey is null && !errors.ContainsKey("Idempotency-Key"))
            errors["Idempotency-Key"] = ["Idempotency-Key header is required."];

        if (request.ContractId == Guid.Empty)
            errors["contractId"] = ["Bank loan contract is required."];
        if (request.ScheduleId == Guid.Empty)
            errors["scheduleId"] = ["Finalized payment schedule is required."];
        if (scheduleLineId == Guid.Empty)
            errors["scheduleLineId"] = ["Installment line is required."];
        if (request.CashAccountId == Guid.Empty)
            errors["cashAccountId"] = ["Cash or bank account is required."];
        if (request.PrincipalAmount < 0m)
            errors["principalAmount"] = ["Principal amount cannot be negative."];
        if (request.InterestAmount < 0m)
            errors["interestAmount"] = ["Interest amount cannot be negative."];
        if (request.PrincipalAmount == 0m && request.InterestAmount == 0m)
            errors["amount"] = ["Principal or interest amount must be greater than zero."];
        if (string.IsNullOrWhiteSpace(request.Currency))
            errors["currency"] = ["Currency is required."];
        else
        {
            try
            {
                _ = new Money(request.PrincipalAmount, request.Currency);
                _ = new Money(request.InterestAmount, request.Currency);
            }
            catch (ArgumentException exception)
            {
                errors["currency"] = [exception.Message];
            }
            catch (NotSupportedException exception)
            {
                errors["currency"] = [exception.Message];
            }
        }
        if (request.PaymentDate == default)
            errors["paymentDate"] = ["Payment date is required."];
        if (string.IsNullOrWhiteSpace(request.Description))
            errors["description"] = ["Payment description is required."];
        else if (request.Description.Trim().Length > BankLoanInstallmentPayment.MaxDescriptionLength)
            errors["description"] = [$"Description cannot exceed {BankLoanInstallmentPayment.MaxReversalReasonLength} characters."];
        if (request.Reference?.Trim().Length > BankLoanInstallmentPayment.MaxReferenceLength)
            errors["reference"] = [$"Reference cannot exceed {BankLoanInstallmentPayment.MaxReferenceLength} characters."];
        if (request.InterestAmount > 0m &&
            (!request.InterestExpenseAccountId.HasValue ||
             request.InterestExpenseAccountId == Guid.Empty))
            errors["interestExpenseAccountId"] = ["Interest expense account is required when interest is paid."];

        if (errors.Count > 0)
            return Results.ValidationProblem(errors);

        var result = await service.CreateAsync(
            financialBookId, request.ContractId, request.ScheduleId, scheduleLineId,
            request.CashAccountId, request.InterestExpenseAccountId,
            request.PrincipalAmount, request.InterestAmount, request.Currency!,
            request.PaymentDate, request.Description!, request.Reference,
            idempotencyKey!, cancellationToken);

        var response = new CreateBankLoanInstallmentPaymentResponse(
            result.PaymentId, result.JournalEntryId, result.WasAlreadyCreated);
        return result.WasAlreadyCreated
            ? Results.Ok(response)
            : Results.Created(
                $"/api/financial-books/{financialBookId}/bank-loan-installment-lines/{scheduleLineId}/payments/{result.PaymentId}",
                response);
    }

    private static async Task<IResult> ReverseAsync(
        Guid financialBookId,
        Guid paymentId,
        ReverseBankLoanInstallmentPaymentRequest request,
        BankLoanInstallmentPaymentService service,
        HttpRequest httpRequest,
        CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();
        var idempotencyKey = IdempotencyKeyHeader.Read(httpRequest, errors);
        if (idempotencyKey is null && !errors.ContainsKey("Idempotency-Key"))
            errors["Idempotency-Key"] = ["Idempotency-Key header is required."];
        if (paymentId == Guid.Empty)
            errors["paymentId"] = ["Bank-loan installment payment is required."];
        if (string.IsNullOrWhiteSpace(request.Reason))
            errors["reason"] = ["A reversal reason is required."];
        else if (request.Reason.Trim().Length > BankLoanInstallmentPayment.MaxReversalReasonLength)
            errors["reason"] = [$"Reversal reason cannot exceed {BankLoanInstallmentPayment.MaxDescriptionLength} characters."];

        if (errors.Count > 0)
            return Results.ValidationProblem(errors);

        var result = await service.ReverseAsync(
            financialBookId, paymentId, request.Reason!, idempotencyKey!, cancellationToken);
        return Results.Ok(new ReverseBankLoanInstallmentPaymentResponse(
            result.PaymentId, result.ReversalJournalEntryId, result.WasAlreadyReversed));
    }

    private static async Task<IResult> ListAsync(
        Guid financialBookId,
        Guid scheduleLineId,
        BankLoanInstallmentPaymentService service,
        CancellationToken cancellationToken)
    {
        if (scheduleLineId == Guid.Empty)
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["scheduleLineId"] = ["Installment line is required."]
            });

        var items = await service.ListByScheduleLineAsync(
            financialBookId, scheduleLineId, cancellationToken);
        return Results.Ok(items.Select(x => new BankLoanInstallmentPaymentResponse(
            x.Id, x.FinancialBookId, x.BankLoanContractId, x.PaymentScheduleId,
            x.ScheduleLineId, x.CashAccountId, x.InterestExpenseAccountId,
            x.JournalEntryId, x.PrincipalAmount, x.InterestAmount, x.Amount,
            x.Currency, x.PaymentDate, x.Description, x.Reference,
            x.CreatedBy, x.CreatedAt, x.IsReversed, x.ReversedAt, x.ReversedBy,
            x.ReversalJournalEntryId, x.ReversalReason)).ToArray());
    }

    private sealed record CreateBankLoanInstallmentPaymentRequest(
        Guid ContractId,
        Guid ScheduleId,
        Guid CashAccountId,
        Guid? InterestExpenseAccountId,
        decimal PrincipalAmount,
        decimal InterestAmount,
        string? Currency,
        DateOnly PaymentDate,
        string? Description,
        string? Reference);

    private sealed record CreateBankLoanInstallmentPaymentResponse(
        Guid PaymentId, Guid JournalEntryId, bool WasAlreadyCreated);

    private sealed record ReverseBankLoanInstallmentPaymentRequest(string? Reason);

    private sealed record ReverseBankLoanInstallmentPaymentResponse(
        Guid PaymentId, Guid ReversalJournalEntryId, bool WasAlreadyReversed);

    private sealed record BankLoanInstallmentPaymentResponse(
        Guid Id, Guid FinancialBookId, Guid BankLoanContractId,
        Guid PaymentScheduleId, Guid ScheduleLineId, Guid CashAccountId,
        Guid? InterestExpenseAccountId, Guid JournalEntryId,
        decimal PrincipalAmount, decimal InterestAmount, decimal Amount,
        string Currency, DateOnly PaymentDate, string Description,
        string? Reference, Guid CreatedBy, DateTimeOffset CreatedAt,
        bool IsReversed, DateTimeOffset? ReversedAt, Guid? ReversedBy,
        Guid? ReversalJournalEntryId, string? ReversalReason);
}
