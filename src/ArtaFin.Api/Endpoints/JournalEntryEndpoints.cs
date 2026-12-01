using ArtaFin.Application.Features.JournalEntries.CreateJournalEntry;
using ArtaFin.Application.Features.JournalEntries.GetJournalEntry;
using ArtaFin.Application.Features.JournalEntries.ReverseJournalEntry;
using ArtaFin.Domain.Finance;
using MediatR;

namespace ArtaFin.Api.Endpoints;

internal static class JournalEntryEndpoints
{
    private const int MaxLines = 100;

    public static IEndpointRouteBuilder MapJournalEntryEndpoints(
        this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(
                "/api/financial-books/{financialBookId:guid}/journal-entries/{journalEntryId:guid}",
                GetByIdAsync)
            .WithName("GetJournalEntry")
            .WithTags("JournalEntries")
            .RequireAuthorization("Permission:Transactions.Read")
            .Produces<JournalEntryResponse>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound);

        endpoints.MapPost(
                "/api/financial-books/{financialBookId:guid}/journal-entries",
                CreateAsync)
            .WithName("CreateJournalEntry")
            .WithTags("JournalEntries")
            .RequireAuthorization("Permission:Transactions.Create")
            .Produces<CreateJournalEntryResponse>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .Produces(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        endpoints.MapPost(
                "/api/financial-books/{financialBookId:guid}/journal-entries/{journalEntryId:guid}/reversal",
                ReverseAsync)
            .WithName("ReverseJournalEntry")
            .WithTags("JournalEntries")
            .RequireAuthorization("Permission:Transactions.Reverse")
            .Produces<ReverseJournalEntryResponse>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .Produces(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        return endpoints;
    }

    private static async Task<IResult> GetByIdAsync(
        Guid financialBookId,
        Guid journalEntryId,
        ISender sender,
        CancellationToken cancellationToken)
    {
        var entry = await sender.Send(
            new GetJournalEntryQuery(financialBookId, journalEntryId),
            cancellationToken);

        if (entry is null)
            return Results.NotFound();

        var response = new JournalEntryResponse(
            entry.Id,
            entry.FinancialBookId,
            entry.PostedAt,
            entry.AccountingDate,
            entry.Description,
            entry.ReversesJournalEntryId,
            entry.Lines.Select(line => new JournalEntryLineResponse(
                line.LineNumber,
                line.AccountId,
                line.Side.ToString(),
                line.Amount.Amount,
                line.Amount.Currency,
                line.EquityMovementType.ToString())).ToArray());

        return Results.Ok(response);
    }

    private static async Task<IResult> CreateAsync(
        Guid financialBookId,
        CreateJournalEntryRequest request,
        ISender sender,
        CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();

        if (string.IsNullOrWhiteSpace(request.Description))
            errors["description"] = ["Description is required."];
        else if (request.Description.Trim().Length > JournalEntry.MaxDescriptionLength)
            errors["description"] = [$"Description cannot exceed {JournalEntry.MaxDescriptionLength} characters."];

        if (request.Lines is null || request.Lines.Count < 2)
        {
            errors["lines"] = ["At least two journal lines are required."];
        }
        else if (request.Lines.Count > MaxLines)
        {
            errors["lines"] = [$"A journal entry cannot contain more than {MaxLines} lines."];
        }

        if (errors.Count > 0)
            return Results.ValidationProblem(errors);

        var lines = new List<JournalEntryLineCommand>(request.Lines!.Count);

        for (var index = 0; index < request.Lines.Count; index++)
        {
            var line = request.Lines.ElementAt(index);
            var prefix = $"lines[{index}]";

            if (line is null)
            {
                errors[prefix] = ["Journal line is required."];
                continue;
            }

            if (line.AccountId == Guid.Empty)
                errors[$"{prefix}.accountId"] = ["Account id is required."];

            if (!Enum.TryParse<PostingSide>(line.Side, true, out var side) ||
                !Enum.IsDefined(side))
            {
                errors[$"{prefix}.side"] = ["Side must be Debit or Credit."];
            }

            if (line.Amount <= 0)
                errors[$"{prefix}.amount"] = ["Amount must be greater than zero."];

            var equityMovementType = EquityMovementType.Unclassified;
            if (!string.IsNullOrWhiteSpace(line.EquityMovementType))
            {
                if (!Enum.TryParse<EquityMovementType>(line.EquityMovementType, true, out equityMovementType) ||
                    !Enum.IsDefined(equityMovementType))
                {
                    errors[$"{prefix}.equityMovementType"] =
                        ["Equity movement type must be Unclassified, OwnerContribution, OwnerDistribution, TransferBetweenEquityAccounts, or Other."];
                }
            }

            Money amount;
            try
            {
                amount = new Money(line.Amount, line.Currency ?? string.Empty);
            }
            catch (ArgumentException exception)
            {
                errors[$"{prefix}.currency"] = [exception.Message];
                continue;
            }
            catch (NotSupportedException exception)
            {
                errors[$"{prefix}.currency"] = [exception.Message];
                continue;
            }

            if (line.AccountId != Guid.Empty &&
                Enum.TryParse<PostingSide>(line.Side, true, out side) &&
                Enum.IsDefined(side) &&
                line.Amount > 0)
            {
                lines.Add(new JournalEntryLineCommand(line.AccountId, side, amount, equityMovementType));
            }
        }

        if (errors.Count > 0)
            return Results.ValidationProblem(errors);

        var entryId = await sender.Send(
            new CreateJournalEntryCommand(financialBookId, request.Description!, lines, request.AccountingDate),
            cancellationToken);

        var location = $"/api/financial-books/{financialBookId}/journal-entries/{entryId}";
        return Results.Created(location, new CreateJournalEntryResponse(entryId));
    }

    private static async Task<IResult> ReverseAsync(
        Guid financialBookId,
        Guid journalEntryId,
        ReverseJournalEntryRequest request,
        ISender sender,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Description))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["description"] = ["Description is required."]
            });
        }

        if (request.Description.Trim().Length > JournalEntry.MaxDescriptionLength)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["description"] = [$"Description cannot exceed {JournalEntry.MaxDescriptionLength} characters."]
            });
        }

        var reversalId = await sender.Send(
            new ReverseJournalEntryCommand(
                financialBookId,
                journalEntryId,
                request.Description,
                request.AccountingDate),
            cancellationToken);

        var location = $"/api/financial-books/{financialBookId}/journal-entries/{reversalId}";
        return Results.Created(location, new ReverseJournalEntryResponse(reversalId));
    }
}

internal sealed record CreateJournalEntryRequest(
    string? Description,
    IReadOnlyList<CreateJournalEntryLineRequest?>? Lines,
    DateOnly? AccountingDate = null);

internal sealed record CreateJournalEntryLineRequest(
    Guid AccountId,
    string? Side,
    decimal Amount,
    string? Currency,
    string? EquityMovementType = null);

internal sealed record CreateJournalEntryResponse(Guid Id);

internal sealed record ReverseJournalEntryRequest(string? Description, DateOnly? AccountingDate = null);

internal sealed record ReverseJournalEntryResponse(Guid Id);

internal sealed record JournalEntryResponse(
    Guid Id,
    Guid FinancialBookId,
    DateTimeOffset PostedAt,
    DateOnly AccountingDate,
    string Description,
    Guid? ReversesJournalEntryId,
    IReadOnlyList<JournalEntryLineResponse> Lines);

internal sealed record JournalEntryLineResponse(
    int LineNumber,
    Guid AccountId,
    string Side,
    decimal Amount,
    string Currency,
    string EquityMovementType);
