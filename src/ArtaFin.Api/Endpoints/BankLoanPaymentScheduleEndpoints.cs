using ArtaFin.Application.Features.BankLoans;
using ArtaFin.Domain.Finance;

namespace ArtaFin.Api.Endpoints;

internal static class BankLoanPaymentScheduleEndpoints
{
    public static IEndpointRouteBuilder MapBankLoanPaymentScheduleEndpoints(
        this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(
                "/api/financial-books/{financialBookId:guid}/bank-loan-contracts/{contractId:guid}/payment-schedules",
                GetByContractAsync)
            .WithName("GetBankLoanPaymentSchedules")
            .WithTags("BankLoans")
            .RequireAuthorization("Permission:BankLoans.Read")
            .Produces<IReadOnlyList<BankLoanPaymentScheduleResult>>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        endpoints.MapPost(
                "/api/financial-books/{financialBookId:guid}/bank-loan-contracts/{contractId:guid}/payment-schedules",
                CreateAsync)
            .WithName("CreateBankLoanPaymentSchedule")
            .WithTags("BankLoans")
            .RequireAuthorization("Permission:BankLoans.Manage")
            .Produces<BankLoanPaymentScheduleResult>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        endpoints.MapPost(
                "/api/financial-books/{financialBookId:guid}/bank-loan-contracts/{contractId:guid}/payment-schedules/{scheduleId:guid}/finalize",
                FinalizeAsync)
            .WithName("FinalizeBankLoanPaymentSchedule")
            .WithTags("BankLoans")
            .RequireAuthorization("Permission:BankLoans.Manage")
            .Produces<BankLoanPaymentScheduleResult>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        return endpoints;
    }

    private static async Task<IResult> GetByContractAsync(
        Guid financialBookId,
        Guid contractId,
        BankLoanPaymentScheduleService service,
        CancellationToken cancellationToken)
    {
        var result = await service.GetByContractAsync(
            financialBookId, contractId, cancellationToken);
        return Results.Ok(result);
    }

    private static async Task<IResult> CreateAsync(
        Guid financialBookId,
        Guid contractId,
        CreateBankLoanPaymentScheduleRequest request,
        BankLoanPaymentScheduleService service,
        CancellationToken cancellationToken)
    {
        if (request.DueDates is null ||
            request.DueDates.Count is < 1 or > BankLoanInstallmentCalculator.MaxInstallments)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["dueDates"] =
                [
                    $"Between 1 and {BankLoanInstallmentCalculator.MaxInstallments} installment due dates are required."
                ]
            });
        }

        var errors = new Dictionary<string, string[]>();
        for (var index = 0; index < request.DueDates.Count; index++)
        {
            if (request.DueDates[index] == default)
                errors[$"dueDates[{index}]"] = ["Installment due date is required."];
        }

        if (errors.Count > 0)
            return Results.ValidationProblem(errors);

        var result = await service.CreateAsync(
            financialBookId, contractId, request.DueDates, cancellationToken);

        return Results.Created(
            $"/api/financial-books/{financialBookId}/bank-loan-contracts/{contractId}/payment-schedules",
            result);
    }

    private static async Task<IResult> FinalizeAsync(
        Guid financialBookId,
        Guid contractId,
        Guid scheduleId,
        BankLoanPaymentScheduleService service,
        CancellationToken cancellationToken)
    {
        var result = await service.FinalizeAsync(
            financialBookId, contractId, scheduleId, cancellationToken);
        return Results.Ok(result);
    }
}

internal sealed record CreateBankLoanPaymentScheduleRequest(
    IReadOnlyList<DateOnly>? DueDates);
