using ArtaFin.Application.Features.Accounts.CreateAccount;
using ArtaFin.Application.Features.Accounts.ChangeAccountStatus;
using ArtaFin.Application.Features.Accounts.ChangeAccountParent;
using ArtaFin.Application.Features.Accounts.DeleteAccount;
using ArtaFin.Application.Features.Accounts.GetAccount;
using ArtaFin.Application.Features.Accounts.UpdateAccount;
using ArtaFin.Domain.Finance;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace ArtaFin.Api.Endpoints;

internal static class AccountEndpoints
{
    public static IEndpointRouteBuilder MapAccountEndpoints(
        this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(
                "/api/financial-books/{financialBookId:guid}/accounts/{accountId:guid}",
                GetByIdAsync)
            .WithName("GetAccount")
            .WithTags("Accounts")
            .RequireAuthorization("Permission:Accounts.Read")
            .Produces<AccountResponse>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound);

        endpoints.MapPost(
                "/api/financial-books/{financialBookId:guid}/accounts",
                CreateAsync)
            .WithName("CreateAccount")
            .WithTags("Accounts")
            .RequireAuthorization("Permission:Accounts.Create")
            .Produces(StatusCodes.Status201Created)
            .Produces(StatusCodes.Status401Unauthorized)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        endpoints.MapPut(
                "/api/financial-books/{financialBookId:guid}/accounts/{accountId:guid}",
                UpdateAsync)
            .WithName("UpdateAccount")
            .WithTags("Accounts")
            .RequireAuthorization("Permission:Accounts.Update")
            .Produces<AccountResponse>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired);

        endpoints.MapGet(
                "/api/financial-books/{financialBookId:guid}/accounts/{accountId:guid}/hierarchy-history",
                GetHierarchyHistoryAsync)
            .WithName("GetAccountHierarchyHistory")
            .WithTags("Accounts")
            .RequireAuthorization("Permission:Accounts.Read")
            .Produces<IReadOnlyList<AccountHierarchyChangeResponse>>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound);

        endpoints.MapPut(
                "/api/financial-books/{financialBookId:guid}/accounts/{accountId:guid}/parent",
                ChangeParentAsync)
            .WithName("ChangeAccountParent")
            .WithTags("Accounts")
            .RequireAuthorization("Permission:Accounts.Update")
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict);

        endpoints.MapPost(
                "/api/financial-books/{financialBookId:guid}/accounts/{accountId:guid}/deactivate",
                DeactivateAsync)
            .WithName("DeactivateAccount")
            .WithTags("Accounts")
            .RequireAuthorization("Permission:Accounts.Update")
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired);

        endpoints.MapPost(
                "/api/financial-books/{financialBookId:guid}/accounts/{accountId:guid}/reactivate",
                ReactivateAsync)
            .WithName("ReactivateAccount")
            .WithTags("Accounts")
            .RequireAuthorization("Permission:Accounts.Update")
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired);

        endpoints.MapDelete(
                "/api/financial-books/{financialBookId:guid}/accounts/{accountId:guid}",
                DeleteAsync)
            .WithName("DeleteAccount")
            .WithTags("Accounts")
            .RequireAuthorization("Permission:Accounts.Delete")
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired);

        return endpoints;
    }

    private static async Task<IResult> GetByIdAsync(
        Guid financialBookId,
        Guid accountId,
        ISender sender,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var snapshot = await sender.Send(
            new GetAccountQuery(financialBookId, accountId),
            cancellationToken);

        if (snapshot is null)
            return Results.NotFound();

        SetEtag(httpContext, snapshot.RowVersion);

        var account = snapshot.Account;
        return Results.Ok(ToResponse(account));
    }

    private static async Task<IResult> CreateAsync(
        Guid financialBookId,
        CreateAccountRequest request,
        CreateAccountCommandHandler handler,
        CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();

        if (string.IsNullOrWhiteSpace(request.Code))
            errors["code"] = ["Account code is required."];
        else if (request.Code.Trim().Length > Account.MaxCodeLength)
            errors["code"] = [$"Account code cannot exceed {Account.MaxCodeLength} characters."];

        if (string.IsNullOrWhiteSpace(request.Name))
            errors["name"] = ["Account name is required."];
        else if (request.Name.Trim().Length > Account.MaxNameLength)
            errors["name"] = [$"Account name cannot exceed {Account.MaxNameLength} characters."];

        if (!Enum.TryParse<AccountType>(request.Type, true, out var accountType) ||
            !Enum.IsDefined(accountType))
        {
            errors["type"] = ["Account type must be Asset, Liability, Equity, Income, or Expense."];
        }

        AccountBalancePolicy? balancePolicy = null;
        if (!string.IsNullOrWhiteSpace(request.BalancePolicy))
        {
            if (!Enum.TryParse<AccountBalancePolicy>(request.BalancePolicy, true, out var parsedPolicy) ||
                !Enum.IsDefined(parsedPolicy))
            {
                errors["balancePolicy"] = ["Balance policy must be PreventNegative or AllowNegative."];
            }
            else
            {
                balancePolicy = parsedPolicy;
            }
        }

        BalanceSheetClassification balanceSheetClassification = BalanceSheetClassification.Unclassified;
        if (!string.IsNullOrWhiteSpace(request.BalanceSheetClassification))
        {
            if (!Enum.TryParse<BalanceSheetClassification>(request.BalanceSheetClassification, true, out balanceSheetClassification) ||
                !Enum.IsDefined(balanceSheetClassification))
                errors["balanceSheetClassification"] = ["Balance sheet classification must be Unclassified, Current, or NonCurrent."];
        }

        AccountNormalBalance? normalBalance = null;
        if (!string.IsNullOrWhiteSpace(request.NormalBalance))
        {
            if (!Enum.TryParse<AccountNormalBalance>(request.NormalBalance, true, out var parsedNormalBalance) ||
                !Enum.IsDefined(parsedNormalBalance))
            {
                errors["normalBalance"] = ["Normal balance must be Debit or Credit."];
            }
            else
            {
                normalBalance = parsedNormalBalance;
            }
        }

        if (errors.Count > 0)
            return Results.ValidationProblem(errors);

        var command = new CreateAccountCommand(
            financialBookId,
            request.Code!,
            request.Name!,
            accountType,
            balancePolicy,
            balanceSheetClassification,
            normalBalance);

        var accountId = await handler.HandleAsync(command, cancellationToken);
        var location = $"/api/financial-books/{financialBookId}/accounts/{accountId}";

        return Results.Created(location, new CreateAccountResponse(accountId));
    }

    private static async Task<IResult> UpdateAsync(
        Guid financialBookId,
        Guid accountId,
        UpdateAccountRequest request,
        [FromHeader(Name = "If-Match")] string? ifMatch,
        ISender sender,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Name) ||
            request.Name.Trim().Length > Account.MaxNameLength)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["name"] = [string.IsNullOrWhiteSpace(request.Name)
                    ? "Account name is required."
                    : $"Account name cannot exceed {Account.MaxNameLength} characters."]
            });
        }

        AccountBalancePolicy? balancePolicy = null;
        if (!string.IsNullOrWhiteSpace(request.BalancePolicy))
        {
            if (!Enum.TryParse<AccountBalancePolicy>(request.BalancePolicy, true, out var parsedPolicy) ||
                !Enum.IsDefined(parsedPolicy))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["balancePolicy"] = ["Balance policy must be PreventNegative or AllowNegative."]
                });
            }

            balancePolicy = parsedPolicy;
        }

        CashFlowAccountType? cashFlowAccountType = null;
        if (request.CashFlowAccountType is not null)
        {
            if (!Enum.TryParse<CashFlowAccountType>(request.CashFlowAccountType, true, out var parsedCashFlowType) ||
                !Enum.IsDefined(parsedCashFlowType))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["cashFlowAccountType"] = ["Cash flow account type must be None, Cash, or CashEquivalent."]
                });
            }
            cashFlowAccountType = parsedCashFlowType;
        }

        if (cashFlowAccountType.HasValue && !request.CashFlowClassificationEffectiveFrom.HasValue)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["cashFlowClassificationEffectiveFrom"] = ["An explicit accounting date is required when changing cash-flow classification."]
            });
        }

        if (!cashFlowAccountType.HasValue && request.CashFlowClassificationEffectiveFrom.HasValue)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["cashFlowClassificationEffectiveFrom"] = ["The effective date is only valid when a cash-flow classification is supplied."]
            });
        }

        if (cashFlowAccountType == CashFlowAccountType.CashEquivalent &&
            (request.CashEquivalentMaturityDays is null or < 0 or > 90 ||
             request.CashEquivalentRiskInsignificant != true))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["cashEquivalentMaturityDays"] = ["Cash equivalents require an acquisition maturity between 0 and 90 days."],
                ["cashEquivalentRiskInsignificant"] = ["Confirm that the risk of changes in value is insignificant."]
            });
        }

        if (cashFlowAccountType != CashFlowAccountType.CashEquivalent &&
            (request.CashEquivalentMaturityDays.HasValue || request.CashEquivalentRiskInsignificant.HasValue))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["cashEquivalentMaturityDays"] = ["Cash-equivalent assessment fields are only valid for CashEquivalent accounts."]
            });
        }

        BalanceSheetClassification? balanceSheetClassification = null;
        if (request.BalanceSheetClassification is not null)
        {
            if (!Enum.TryParse<BalanceSheetClassification>(request.BalanceSheetClassification, true, out var parsedClassification) ||
                !Enum.IsDefined(parsedClassification))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["balanceSheetClassification"] = ["Balance sheet classification must be Unclassified, Current, or NonCurrent."]
                });
            }
            balanceSheetClassification = parsedClassification;
        }

        FinancingLiabilityType? financingLiabilityType = null;
        if (request.FinancingLiabilityType is not null)
        {
            if (!Enum.TryParse<FinancingLiabilityType>(request.FinancingLiabilityType, true, out var parsedFinancingType) ||
                !Enum.IsDefined(parsedFinancingType))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["financingLiabilityType"] = ["Financing liability type must be None, Borrowings, LeaseLiabilities, or OtherFinancingLiabilities."]
                });
            }
            financingLiabilityType = parsedFinancingType;
        }

        if (string.IsNullOrWhiteSpace(ifMatch))
            return Results.Problem(
                statusCode: StatusCodes.Status428PreconditionRequired,
                title: "If-Match header required",
                detail: "Supply the account ETag returned by GET, or use If-Match: *.");

        if (!EntityTagHeaderValue.TryParseList(
                [ifMatch],
                out var entityTags) ||
            entityTags is null ||
            entityTags.Count == 0)
        {
            return Results.BadRequest(new
            {
                title = "Malformed If-Match header",
                detail = "The If-Match header must contain valid entity tags."
            });
        }

        var matchAny = entityTags.Any(tag => tag.Tag.Value == "*");
        if (matchAny && entityTags.Count != 1)
        {
            return Results.BadRequest(new
            {
                title = "Malformed If-Match header",
                detail = "The wildcard entity tag cannot be combined with other tags."
            });
        }

        var expectedVersions = entityTags
            .Where(tag => !tag.IsWeak && tag.Tag.Value != "*")
            .Select(tag =>
            {
                var tagValue = tag.Tag.Value ?? string.Empty;
                var encoded = tagValue.Length >= 2 &&
                              tagValue[0] == '"' &&
                              tagValue[^1] == '"'
                    ? tagValue[1..^1]
                    : tagValue;

                return Convert.TryFromBase64String(
                    encoded,
                    new byte[encoded.Length],
                    out var bytesWritten)
                    ? Convert.FromBase64String(encoded)
                    : null;
            })
            .Where(version => version is not null)
            .Select(version => version!)
            .ToArray();

        var snapshot = await sender.Send(
            new UpdateAccountCommand(
                financialBookId,
                accountId,
                request.Name,
                expectedVersions,
                matchAny,
                balancePolicy,
                cashFlowAccountType,
                request.CashEquivalentMaturityDays,
                request.CashEquivalentRiskInsignificant,
                financingLiabilityType,
                balanceSheetClassification,
                request.CashFlowClassificationEffectiveFrom),
            cancellationToken);

        if (snapshot is null)
            return Results.NotFound();

        SetEtag(httpContext, snapshot.RowVersion);
        return Results.Ok(ToResponse(snapshot.Account));
    }

    private static async Task<IResult> DeleteAsync(
        Guid financialBookId,
        Guid accountId,
        [FromHeader(Name = "If-Match")] string? ifMatch,
        ISender sender,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(ifMatch))
            return Results.Problem(
                statusCode: StatusCodes.Status428PreconditionRequired,
                title: "If-Match header required",
                detail: "Supply the account ETag returned by GET, or use If-Match: *.");

        if (!EntityTagHeaderValue.TryParseList([ifMatch], out var entityTags) ||
            entityTags is null || entityTags.Count == 0)
        {
            return Results.BadRequest(new
            {
                title = "Malformed If-Match header",
                detail = "The If-Match header must contain valid entity tags."
            });
        }

        var matchAny = entityTags.Any(tag => tag.Tag.Value == "*");
        if (matchAny && entityTags.Count != 1)
        {
            return Results.BadRequest(new
            {
                title = "Malformed If-Match header",
                detail = "The wildcard entity tag cannot be combined with other tags."
            });
        }

        var expectedVersions = entityTags
            .Where(tag => !tag.IsWeak && tag.Tag.Value != "*")
            .Select(tag =>
            {
                var tagValue = tag.Tag.Value ?? string.Empty;
                var encoded = tagValue.Length >= 2 &&
                              tagValue[0] == '"' &&
                              tagValue[^1] == '"'
                    ? tagValue[1..^1]
                    : tagValue;

                return Convert.TryFromBase64String(
                    encoded,
                    new byte[encoded.Length],
                    out _)
                    ? Convert.FromBase64String(encoded)
                    : null;
            })
            .Where(version => version is not null)
            .Select(version => version!)
            .ToArray();

        var deleted = await sender.Send(
            new DeleteAccountCommand(
                financialBookId,
                accountId,
                expectedVersions,
                matchAny),
            cancellationToken);

        return deleted ? Results.NoContent() : Results.NotFound();
    }

    private static Task<IResult> DeactivateAsync(
        Guid financialBookId,
        Guid accountId,
        [FromHeader(Name = "If-Match")] string? ifMatch,
        ISender sender,
        HttpContext httpContext,
        CancellationToken cancellationToken) =>
        ChangeStatusAsync(financialBookId, accountId, ifMatch, reactivate: false,
            sender, httpContext, cancellationToken);

    private static Task<IResult> ReactivateAsync(
        Guid financialBookId,
        Guid accountId,
        [FromHeader(Name = "If-Match")] string? ifMatch,
        ISender sender,
        HttpContext httpContext,
        CancellationToken cancellationToken) =>
        ChangeStatusAsync(financialBookId, accountId, ifMatch, reactivate: true,
            sender, httpContext, cancellationToken);

    private static async Task<IResult> ChangeStatusAsync(
        Guid financialBookId,
        Guid accountId,
        string? ifMatch,
        bool reactivate,
        ISender sender,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(ifMatch))
            return Results.Problem(
                statusCode: StatusCodes.Status428PreconditionRequired,
                title: "If-Match header required",
                detail: "Supply the account ETag returned by GET, or use If-Match: *.");

        if (!EntityTagHeaderValue.TryParseList([ifMatch], out var entityTags) ||
            entityTags is null || entityTags.Count == 0)
        {
            return Results.BadRequest(new
            {
                title = "Malformed If-Match header",
                detail = "The If-Match header must contain valid entity tags."
            });
        }

        var matchAny = entityTags.Any(tag => tag.Tag.Value == "*");
        if (matchAny && entityTags.Count != 1)
        {
            return Results.BadRequest(new
            {
                title = "Malformed If-Match header",
                detail = "The wildcard entity tag cannot be combined with other tags."
            });
        }

        var expectedVersions = new List<byte[]>();
        foreach (var tag in entityTags.Where(tag => !tag.IsWeak && tag.Tag.Value != "*"))
        {
            var tagValue = tag.Tag.Value ?? string.Empty;
            var encoded = tagValue.Length >= 2 &&
                          tagValue[0] == '"' &&
                          tagValue[^1] == '"'
                ? tagValue[1..^1]
                : tagValue;

            if (!Convert.TryFromBase64String(encoded, new byte[encoded.Length], out _))
            {
                return Results.BadRequest(new
                {
                    title = "Malformed If-Match header",
                    detail = "Strong account ETags must contain a valid Base64 row version."
                });
            }

            expectedVersions.Add(Convert.FromBase64String(encoded));
        }

        var snapshot = await sender.Send(
            new ChangeAccountStatusCommand(
                financialBookId,
                accountId,
                expectedVersions,
                matchAny,
                reactivate),
            cancellationToken);

        if (snapshot is null)
            return Results.NotFound();

        SetEtag(httpContext, snapshot.RowVersion);
        return Results.NoContent();
    }

    private static async Task<IResult> GetHierarchyHistoryAsync(
        Guid financialBookId,
        Guid accountId,
        ISender sender,
        CancellationToken cancellationToken)
    {
        var history = await sender.Send(
            new GetAccountHierarchyChangesQuery(financialBookId, accountId),
            cancellationToken);
        return history is null ? Results.NotFound() : Results.Ok(history);
    }

    private static async Task<IResult> ChangeParentAsync(
        Guid financialBookId,
        Guid accountId,
        ChangeAccountParentRequest request,
        ISender sender,
        CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();
        if (request.ParentAccountId == Guid.Empty)
            errors["parentAccountId"] = ["Parent account id cannot be empty."];
        if (string.IsNullOrWhiteSpace(request.Reason) ||
            request.Reason.Trim().Length > AccountHierarchyChange.MaxReasonLength)
            errors["reason"] = [$"A reason between 1 and {AccountHierarchyChange.MaxReasonLength} characters is required."];
        if (errors.Count > 0)
            return Results.ValidationProblem(errors);

        var updated = await sender.Send(
            new ChangeAccountParentCommand(financialBookId, accountId, request.ParentAccountId, request.Reason!),
            cancellationToken);

        return updated ? Results.NoContent() : Results.NotFound();
    }

    private static void SetEtag(HttpContext httpContext, byte[] rowVersion)
    {
        httpContext.Response.Headers["ETag"] = string.Concat(
            (char)34,
            Convert.ToBase64String(rowVersion),
            (char)34);
    }

    private static AccountResponse ToResponse(Account account) =>
        new(
            account.Id,
            account.FinancialBookId,
            account.ParentAccountId,
            account.Code,
            account.Name,
            account.Type.ToString(),
            account.NormalBalance.ToString(),
            account.BalancePolicy.ToString(),
            account.CashFlowAccountType.ToString(),
            account.CashEquivalentMaturityDays,
            account.CashEquivalentRiskInsignificant,
            account.FinancingLiabilityType.ToString(),
            account.BalanceSheetClassification.ToString(),
            account.Status.ToString(),
            account.CreatedAt,
            account.DeactivatedAt);
}

internal sealed record CreateAccountRequest(
    string? Code,
    string? Name,
    string? Type,
    string? BalancePolicy = null,
    string? BalanceSheetClassification = null,
    string? NormalBalance = null);
internal sealed record UpdateAccountRequest(
    string Name,
    string? BalancePolicy = null,
    string? CashFlowAccountType = null,
    int? CashEquivalentMaturityDays = null,
    bool? CashEquivalentRiskInsignificant = null,
    DateOnly? CashFlowClassificationEffectiveFrom = null,
    string? FinancingLiabilityType = null,
    string? BalanceSheetClassification = null);
internal sealed record CreateAccountResponse(Guid Id);
internal sealed record ChangeAccountParentRequest(Guid? ParentAccountId, string? Reason);

internal sealed record AccountHierarchyChangeResponse(
    Guid Id,
    Guid AccountId,
    Guid? PreviousParentAccountId,
    Guid? NewParentAccountId,
    Guid PerformedByUserId,
    DateTimeOffset OccurredAt,
    string Reason);

internal sealed record AccountResponse(
    Guid Id,
    Guid FinancialBookId,
    Guid? ParentAccountId,
    string Code,
    string Name,
    string Type,
    string NormalBalance,
    string BalancePolicy,
    string CashFlowAccountType,
    int? CashEquivalentMaturityDays,
    bool? CashEquivalentRiskInsignificant,
    string FinancingLiabilityType,
    string BalanceSheetClassification,
    string Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset? DeactivatedAt);
