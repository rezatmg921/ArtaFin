using ArtaFin.Application.Abstractions.Persistence;
using ArtaFin.Application.Features.FixedAssets.CreateFixedAsset;
using ArtaFin.Application.Features.FixedAssets.CapitalizeFixedAsset;
using ArtaFin.Application.Features.FixedAssets.ReadFixedAssets;
using ArtaFin.Application.Features.FixedAssets.UpdateFixedAsset;
using ArtaFin.Application.Features.FixedAssets.CreateDepreciationPolicy;
using ArtaFin.Application.Features.FixedAssets.PostDepreciation;
using ArtaFin.Application.Features.FixedAssets.PostImpairment;
using ArtaFin.Application.Features.FixedAssets.ReverseImpairment;
using ArtaFin.Application.Features.FixedAssets.DisposeFixedAsset;
using ArtaFin.Application.Features.FixedAssets.ReconcileFixedAssets;
using ArtaFin.Application.Features.FixedAssets.ConfigureImpairmentAccounts;
using MediatR;
using ArtaFin.Domain.Finance;

namespace ArtaFin.Api.Endpoints;

internal static class FixedAssetEndpoints
{
    public static IEndpointRouteBuilder MapFixedAssetEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/financial-books/{financialBookId:guid}/fixed-assets/reconciliation", ReconcileAsync)
            .WithName("GetFixedAssetReconciliation")
            .WithTags("Fixed Assets")
            .RequireAuthorization("Permission:Accounts.Read")
            .Produces<FixedAssetReconciliationReport>()
            .ProducesValidationProblem()
            .Produces(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

        endpoints.MapGet("/api/financial-books/{financialBookId:guid}/fixed-assets", ListAsync)
            .WithName("ListFixedAssets")
            .WithTags("Fixed Assets")
            .RequireAuthorization("Permission:Accounts.Read")
            .Produces<FixedAssetListResponse>()
            .ProducesValidationProblem()
            .Produces(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

        endpoints.MapGet("/api/financial-books/{financialBookId:guid}/fixed-assets/{fixedAssetId:guid}", GetByIdAsync)
            .WithName("GetFixedAsset")
            .WithTags("Fixed Assets")
            .RequireAuthorization("Permission:Accounts.Read")
            .Produces<FixedAssetDetailResponse>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound);

        endpoints.MapPut("/api/financial-books/{financialBookId:guid}/fixed-assets/{fixedAssetId:guid}", UpdateDraftAsync)
            .WithName("UpdateFixedAssetDraft")
            .WithTags("Fixed Assets")
            .RequireAuthorization("Permission:Accounts.Update")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesValidationProblem()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status400BadRequest);

        endpoints.MapPost("/api/financial-books/{financialBookId:guid}/fixed-assets/{fixedAssetId:guid}/capitalization", CapitalizeAsync)
            .WithName("CapitalizeFixedAsset")
            .WithTags("Fixed Assets")
            .RequireAuthorization("Permission:Transactions.Create")
            .Produces<CapitalizeFixedAssetResponse>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict);

        endpoints.MapGet("/api/financial-books/{financialBookId:guid}/fixed-assets/{fixedAssetId:guid}/impairment", GetImpairmentStatusAsync)
            .WithName("GetFixedAssetImpairmentStatus")
            .WithTags("Fixed Assets")
            .RequireAuthorization("Permission:Accounts.Read")
            .Produces<FixedAssetImpairmentStatusResponse>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound);

        endpoints.MapGet("/api/financial-books/{financialBookId:guid}/fixed-assets/{fixedAssetId:guid}/impairment-events", ListImpairmentEventsAsync)
            .WithName("ListFixedAssetImpairmentEvents")
            .WithTags("Fixed Assets")
            .RequireAuthorization("Permission:Accounts.Read")
            .Produces<IReadOnlyList<FixedAssetEventResponse>>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound);

        endpoints.MapGet("/api/financial-books/{financialBookId:guid}/fixed-assets/{fixedAssetId:guid}/events", ListEventsAsync)
            .WithName("ListFixedAssetEvents")
            .WithTags("Fixed Assets")
            .RequireAuthorization("Permission:Accounts.Read")
            .Produces<IReadOnlyList<FixedAssetEventResponse>>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound);

        endpoints.MapGet("/api/financial-books/{financialBookId:guid}/fixed-assets/{fixedAssetId:guid}/depreciation-runs", ListDepreciationRunsAsync)
            .WithName("ListFixedAssetDepreciationRuns")
            .WithTags("Fixed Assets")
            .RequireAuthorization("Permission:Accounts.Read")
            .Produces<IReadOnlyList<FixedAssetDepreciationRunResponse>>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound);

        endpoints.MapGet("/api/financial-books/{financialBookId:guid}/fixed-assets/depreciation-policies", ListDepreciationPoliciesAsync)
            .WithName("ListFixedAssetDepreciationPolicies")
            .WithTags("Fixed Assets")
            .RequireAuthorization("Permission:Accounts.Read")
            .Produces<IReadOnlyList<FixedAssetDepreciationPolicyResponse>>()
            .Produces(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

        endpoints.MapPost("/api/financial-books/{financialBookId:guid}/fixed-assets/depreciation-policies", CreateDepreciationPolicyAsync)
            .WithName("CreateFixedAssetDepreciationPolicy")
            .WithTags("Fixed Assets")
            .RequireAuthorization("Permission:Accounts.Update")
            .Produces<FixedAssetDepreciationPolicyResponse>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .Produces(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        endpoints.MapPost("/api/financial-books/{financialBookId:guid}/fixed-assets/{fixedAssetId:guid}/depreciation-runs", PostDepreciationAsync)
            .WithName("PostFixedAssetDepreciation")
            .WithTags("Fixed Assets")
            .RequireAuthorization("Permission:Transactions.Create")
            .Produces<FixedAssetDepreciationPostedResponse>()
            .Produces(StatusCodes.Status204NoContent)
            .ProducesValidationProblem()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict);

        endpoints.MapPut("/api/financial-books/{financialBookId:guid}/fixed-assets/{fixedAssetId:guid}/impairment-accounts", ConfigureImpairmentAccountsAsync)
            .WithName("ConfigureFixedAssetImpairmentAccounts")
            .WithTags("Fixed Assets")
            .RequireAuthorization("Permission:Accounts.Update")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesValidationProblem()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status400BadRequest);

        endpoints.MapPost("/api/financial-books/{financialBookId:guid}/fixed-assets/{fixedAssetId:guid}/impairment", PostImpairmentAsync)
            .WithName("PostFixedAssetImpairment")
            .WithTags("Fixed Assets")
            .RequireAuthorization("Permission:Transactions.Create")
            .Produces<FixedAssetImpairmentPostedResponse>()
            .ProducesValidationProblem()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict);

        endpoints.MapPost("/api/financial-books/{financialBookId:guid}/fixed-assets/{fixedAssetId:guid}/impairment-reversal", ReverseImpairmentAsync)
            .WithName("ReverseFixedAssetImpairment")
            .WithTags("Fixed Assets")
            .RequireAuthorization("Permission:Transactions.Create")
            .Produces<FixedAssetImpairmentReversedResponse>()
            .ProducesValidationProblem()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict);

        endpoints.MapPost("/api/financial-books/{financialBookId:guid}/fixed-assets/{fixedAssetId:guid}/disposal", DisposeAsync)
            .WithName("DisposeFixedAsset")
            .WithTags("Fixed Assets")
            .RequireAuthorization("Permission:Transactions.Create")
            .Produces<FixedAssetDisposedResponse>()
            .ProducesValidationProblem()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict);

        endpoints.MapPost("/api/financial-books/{financialBookId:guid}/fixed-assets", CreateAsync)
            .WithName("CreateFixedAsset")
            .WithTags("Fixed Assets")
            .RequireAuthorization("Permission:Accounts.Create")
            .Produces<CreateFixedAssetResponse>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .Produces(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        return endpoints;
    }

    private static async Task<IResult> GetImpairmentStatusAsync(
        Guid financialBookId,
        Guid fixedAssetId,
        ISender sender,
        CancellationToken cancellationToken)
    {
        var asset = await sender.Send(
            new GetFixedAssetQuery(financialBookId, fixedAssetId), cancellationToken);
        if (asset is null)
            return Results.NotFound();

        var events = await sender.Send(
            new ListFixedAssetEventsQuery(financialBookId, fixedAssetId), cancellationToken);
        var impairmentAmount = events
            .Where(item => item.EventType == FixedAssetEventType.ImpairmentPosted)
            .Sum(item => item.Amount);
        var reversalAmount = events
            .Where(item => item.EventType == FixedAssetEventType.ImpairmentReversed)
            .Sum(item => item.Amount);

        return Results.Ok(new FixedAssetImpairmentStatusResponse(
            fixedAssetId, asset.Currency, impairmentAmount, reversalAmount,
            impairmentAmount - reversalAmount));
    }

    private static async Task<IResult> ListImpairmentEventsAsync(
        Guid financialBookId,
        Guid fixedAssetId,
        ISender sender,
        CancellationToken cancellationToken)
    {
        var asset = await sender.Send(
            new GetFixedAssetQuery(financialBookId, fixedAssetId), cancellationToken);
        if (asset is null)
            return Results.NotFound();

        var events = await sender.Send(
            new ListFixedAssetEventsQuery(financialBookId, fixedAssetId), cancellationToken);
        return Results.Ok(events
            .Where(item => item.EventType is FixedAssetEventType.ImpairmentPosted
                or FixedAssetEventType.ImpairmentReversed)
            .Select(item => new FixedAssetEventResponse(
                item.Id, item.EventType.ToString(), item.AccountingDate, item.Amount, item.Currency,
                item.JournalEntryId, item.PerformedByUserId, item.OccurredAt, item.CorrectsEventId))
            .ToArray());
    }

    private static async Task<IResult> ListEventsAsync(
        Guid financialBookId,
        Guid fixedAssetId,
        ISender sender,
        CancellationToken cancellationToken)
    {
        var asset = await sender.Send(new GetFixedAssetQuery(financialBookId, fixedAssetId), cancellationToken);
        if (asset is null)
            return Results.NotFound();

        var events = await sender.Send(
            new ListFixedAssetEventsQuery(financialBookId, fixedAssetId), cancellationToken);
        return Results.Ok(events.Select(item => new FixedAssetEventResponse(
            item.Id, item.EventType.ToString(), item.AccountingDate, item.Amount, item.Currency,
            item.JournalEntryId, item.PerformedByUserId, item.OccurredAt, item.CorrectsEventId)).ToArray());
    }

    private static async Task<IResult> ListDepreciationRunsAsync(
        Guid financialBookId,
        Guid fixedAssetId,
        ISender sender,
        CancellationToken cancellationToken)
    {
        var asset = await sender.Send(new GetFixedAssetQuery(financialBookId, fixedAssetId), cancellationToken);
        if (asset is null)
            return Results.NotFound();

        var runs = await sender.Send(
            new ListFixedAssetDepreciationRunsQuery(financialBookId, fixedAssetId), cancellationToken);
        return Results.Ok(runs.Select(run => new FixedAssetDepreciationRunResponse(
            run.Id, run.FixedAssetId, run.PeriodStart, run.Amount, run.Currency,
            run.PolicyVersion, run.AccountingDate, run.JournalEntryId, run.PostedAt)).ToArray());
    }

    private static async Task<IResult> ListDepreciationPoliciesAsync(
        Guid financialBookId,
        ISender sender,
        CancellationToken cancellationToken)
    {
        var policies = await sender.Send(
            new ListFixedAssetDepreciationPoliciesQuery(financialBookId), cancellationToken);
        return Results.Ok(policies.Select(policy => new FixedAssetDepreciationPolicyResponse(
            policy.Id, policy.FinancialBookId, policy.Version, policy.EffectiveFrom,
            policy.StartConvention.ToString(), policy.Rounding.ToString())).ToArray());
    }

    private static async Task<IResult> CreateDepreciationPolicyAsync(
        Guid financialBookId,
        CreateFixedAssetDepreciationPolicyRequest request,
        ISender sender,
        CancellationToken cancellationToken)
    {
        if (request.EffectiveFrom == default || request.EffectiveFrom.Day != 1)
            return Results.ValidationProblem(new Dictionary<string, string[]> {
                ["effectiveFrom"] = ["Effective date must be the first day of a month."]
            });
        if (!Enum.TryParse<DepreciationStartConvention>(
                request.StartConvention, ignoreCase: true, out var startConvention) ||
            !Enum.IsDefined(startConvention))
            return Results.ValidationProblem(new Dictionary<string, string[]> {
                ["startConvention"] = ["Start convention must be InServiceMonth or FollowingMonth."]
            });
        if (!Enum.TryParse<MidpointRounding>(
                request.Rounding, ignoreCase: true, out var rounding) ||
            !Enum.IsDefined(rounding))
            return Results.ValidationProblem(new Dictionary<string, string[]> {
                ["rounding"] = ["Rounding must be a supported midpoint rounding mode."]
            });

        var policy = await sender.Send(new CreateFixedAssetDepreciationPolicyCommand(
            financialBookId, request.EffectiveFrom, startConvention, rounding),
            cancellationToken);

        return Results.Created(
            $"/api/financial-books/{financialBookId}/fixed-assets/depreciation-policies/{policy.Version}",
            new FixedAssetDepreciationPolicyResponse(
                policy.Id, policy.FinancialBookId, policy.Version, policy.EffectiveFrom,
                policy.StartConvention.ToString(), policy.Rounding.ToString()));
    }

    private static async Task<IResult> PostDepreciationAsync(
        Guid financialBookId,
        Guid fixedAssetId,
        PostFixedAssetDepreciationRequest request,
        ISender sender,
        IFixedAssetRepository fixedAssetRepository,
        CancellationToken cancellationToken)
    {
        if (request.PeriodStart == default || request.PeriodStart.Day != 1)
            return Results.ValidationProblem(new Dictionary<string, string[]> {
                ["periodStart"] = ["Period start must be the first day of a month."]
            });

        var journalEntryId = await sender.Send(new PostFixedAssetDepreciationCommand(
            financialBookId, fixedAssetId, request.PeriodStart, request.AccountingDate),
            cancellationToken);
        if (!journalEntryId.HasValue)
        {
            // Null also represents a valid period with no depreciable amount after
            // impairment. Distinguish that no-op from a missing asset for HTTP clients.
            var asset = await fixedAssetRepository.GetByIdAsync(
                financialBookId, fixedAssetId, cancellationToken);
            return asset is null ? Results.NotFound() : Results.NoContent();
        }

        return Results.Ok(new FixedAssetDepreciationPostedResponse(
            fixedAssetId, request.PeriodStart, journalEntryId.Value));
    }

    private static async Task<IResult> ConfigureImpairmentAccountsAsync(
        Guid financialBookId,
        Guid fixedAssetId,
        ConfigureFixedAssetImpairmentAccountsRequest request,
        ConfigureFixedAssetImpairmentAccountsCommandHandler handler,
        CancellationToken cancellationToken)
    {
        if (request.AccumulatedImpairmentAccountId == Guid.Empty ||
            request.ImpairmentExpenseAccountId == Guid.Empty)
            return Results.ValidationProblem(new Dictionary<string, string[]> {
                ["impairmentAccounts"] = ["Both accumulated-impairment and impairment-expense accounts are required."]
            });

        var updated = await handler.HandleAsync(new ConfigureFixedAssetImpairmentAccountsCommand(
            financialBookId, fixedAssetId,
            request.AccumulatedImpairmentAccountId, request.ImpairmentExpenseAccountId),
            cancellationToken);
        return updated ? Results.NoContent() : Results.NotFound();
    }

    private static async Task<IResult> PostImpairmentAsync(
        Guid financialBookId,
        Guid fixedAssetId,
        PostFixedAssetImpairmentRequest request,
        ISender sender,
        CancellationToken cancellationToken)
    {
        if (request.RecoverableAmount < 0m)
            return Results.ValidationProblem(new Dictionary<string, string[]> {
                ["recoverableAmount"] = ["Recoverable amount cannot be negative."]
            });

        var journalEntryId = await sender.Send(new PostFixedAssetImpairmentCommand(
            financialBookId, fixedAssetId, request.RecoverableAmount, request.AccountingDate),
            cancellationToken);
        if (!journalEntryId.HasValue)
            return Results.NotFound();

        return Results.Ok(new FixedAssetImpairmentPostedResponse(
            fixedAssetId, request.RecoverableAmount, journalEntryId.Value));
    }

    private static async Task<IResult> ReverseImpairmentAsync(
        Guid financialBookId,
        Guid fixedAssetId,
        ReverseFixedAssetImpairmentRequest request,
        ISender sender,
        CancellationToken cancellationToken)
    {
        if (request.RecoverableAmount < 0m)
            return Results.ValidationProblem(new Dictionary<string, string[]> {
                ["recoverableAmount"] = ["Recoverable amount cannot be negative."]
            });

        var journalEntryId = await sender.Send(new ReverseFixedAssetImpairmentCommand(
            financialBookId, fixedAssetId, request.RecoverableAmount, request.AccountingDate),
            cancellationToken);
        if (!journalEntryId.HasValue)
            return Results.NotFound();

        return Results.Ok(new FixedAssetImpairmentReversedResponse(
            fixedAssetId, request.RecoverableAmount, journalEntryId.Value));
    }

    private static async Task<IResult> DisposeAsync(
        Guid financialBookId,
        Guid fixedAssetId,
        DisposeFixedAssetRequest request,
        ISender sender,
        CancellationToken cancellationToken)
    {
        if (request.ProceedsAmount < 0m)
            return Results.ValidationProblem(new Dictionary<string, string[]> {
                ["proceedsAmount"] = ["Proceeds amount cannot be negative."]
            });
        if (request.ProceedsAmount > 0m &&
            (!request.ProceedsAccountId.HasValue || request.ProceedsAccountId.Value == Guid.Empty))
            return Results.ValidationProblem(new Dictionary<string, string[]> {
                ["proceedsAccountId"] = ["A proceeds account is required when proceeds are greater than zero."]
            });

        var journalEntryId = await sender.Send(new DisposeFixedAssetCommand(
            financialBookId, fixedAssetId, request.ProceedsAmount,
            request.ProceedsAccountId, request.AccountingDate), cancellationToken);
        if (!journalEntryId.HasValue)
            return Results.NotFound();

        return Results.Ok(new FixedAssetDisposedResponse(fixedAssetId, journalEntryId.Value));
    }

    private static async Task<IResult> UpdateDraftAsync(
        Guid financialBookId,
        Guid fixedAssetId,
        UpdateFixedAssetDraftRequest request,
        ISender sender,
        CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Trim().Length > FixedAsset.MaxNameLength)
            errors["name"] = [$"Name is required and cannot exceed {FixedAsset.MaxNameLength} characters."];
        if (string.IsNullOrWhiteSpace(request.AssetClass) || request.AssetClass.Trim().Length > FixedAsset.MaxNameLength)
            errors["assetClass"] = [$"Asset class is required and cannot exceed {FixedAsset.MaxNameLength} characters."];
        if (request.Description?.Length > FixedAsset.MaxDescriptionLength)
            errors["description"] = [$"Description cannot exceed {FixedAsset.MaxDescriptionLength} characters."];
        if (request.Location?.Length > FixedAsset.MaxMetadataLength)
            errors["location"] = [$"Location cannot exceed {FixedAsset.MaxMetadataLength} characters."];
        if (request.Custodian?.Length > FixedAsset.MaxMetadataLength)
            errors["custodian"] = [$"Custodian cannot exceed {FixedAsset.MaxMetadataLength} characters."];
        if (errors.Count > 0)
            return Results.ValidationProblem(errors);

        var updated = await sender.Send(new UpdateFixedAssetDraftCommand(
            financialBookId, fixedAssetId, request.Name!, request.AssetClass!,
            request.Description, request.Location, request.Custodian), cancellationToken);

        return updated ? Results.NoContent() : Results.NotFound();
    }

    private static async Task<IResult> ReconcileAsync(
        Guid financialBookId,
        DateOnly? asOfDate,
        ISender sender,
        CancellationToken cancellationToken)
    {
        if (!asOfDate.HasValue || asOfDate.Value == default)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["asOfDate"] = ["A valid as-of date is required."] });
        var report = await sender.Send(new FixedAssetReconciliationQuery(financialBookId, asOfDate.Value), cancellationToken);
        return Results.Ok(report);
    }

    private static async Task<IResult> ListAsync(
        Guid financialBookId,
        ISender sender,
        CancellationToken cancellationToken,
        int page = 1,
        int pageSize = 50,
        string? status = null)
    {
        if (page < 1)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["page"] = ["Page must be greater than zero."] });
        if (pageSize is < 1 or > 100)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["pageSize"] = ["Page size must be between 1 and 100."] });

        FixedAssetStatus? parsedStatus = null;
        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!Enum.TryParse<FixedAssetStatus>(status, true, out var value) || !Enum.IsDefined(value))
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["status"] = ["Status must be Draft, Active, FullyDepreciated, or Disposed."] });
            parsedStatus = value;
        }

        var result = await sender.Send(new ListFixedAssetsQuery(financialBookId, parsedStatus, page, pageSize), cancellationToken);
        return Results.Ok(new FixedAssetListResponse(page, pageSize, result.HasMore,
            result.Items.Select(ToListItem).ToArray()));
    }

    private static async Task<IResult> GetByIdAsync(
        Guid financialBookId,
        Guid fixedAssetId,
        ISender sender,
        CancellationToken cancellationToken)
    {
        var asset = await sender.Send(new GetFixedAssetQuery(financialBookId, fixedAssetId), cancellationToken);
        return asset is null ? Results.NotFound() : Results.Ok(ToDetail(asset));
    }

    private static FixedAssetListItemResponse ToListItem(FixedAsset asset) => new(
        asset.Id, asset.AssetNumber, asset.Name, asset.AssetClass, asset.AcquisitionDate,
        asset.InServiceDate, asset.AcquisitionCost, asset.ResidualValue, asset.Currency,
        asset.Status.ToString());

    private static FixedAssetDetailResponse ToDetail(FixedAsset asset) => new(
        asset.Id, asset.FinancialBookId, asset.AssetNumber, asset.Name, asset.Description,
        asset.Location, asset.Custodian, asset.AssetClass, asset.AcquisitionDate,
        asset.InServiceDate, asset.AcquisitionCost, asset.ResidualValue, asset.UsefulLifeMonths,
        asset.Currency, asset.CostAccountId, asset.AccumulatedDepreciationAccountId,
        asset.DepreciationExpenseAccountId, asset.DisposalGainLossAccountId,
        asset.AccumulatedImpairmentAccountId, asset.ImpairmentExpenseAccountId, asset.Status.ToString(),
        asset.CapitalizationJournalEntryId, asset.CreatedAt, asset.CapitalizedAt);

    private static async Task<IResult> CapitalizeAsync(
        Guid financialBookId,
        Guid fixedAssetId,
        CapitalizeFixedAssetRequest request,
        ISender sender,
        CancellationToken cancellationToken)
    {
        if (request.CreditAccountId == Guid.Empty)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["creditAccountId"] = ["A credit account is required."]
            });
        }

        var journalEntryId = await sender.Send(
            new CapitalizeFixedAssetCommand(
                financialBookId, fixedAssetId, request.CreditAccountId, request.AccountingDate),
            cancellationToken);

        if (!journalEntryId.HasValue)
            return Results.NotFound();

        var location = $"/api/financial-books/{financialBookId}/journal-entries/{journalEntryId.Value}";
        return Results.Created(location,
            new CapitalizeFixedAssetResponse(fixedAssetId, journalEntryId.Value));
    }

    private static async Task<IResult> CreateAsync(
        Guid financialBookId,
        CreateFixedAssetRequest request,
        CreateFixedAssetCommandHandler handler,
        CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(request.AssetNumber) ||
            request.AssetNumber.Trim().Length > FixedAsset.MaxAssetNumberLength)
            errors["assetNumber"] = [$"Asset number is required and cannot exceed {FixedAsset.MaxAssetNumberLength} characters."];
        if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Trim().Length > FixedAsset.MaxNameLength)
            errors["name"] = [$"Name is required and cannot exceed {FixedAsset.MaxNameLength} characters."];
        if (string.IsNullOrWhiteSpace(request.AssetClass) || request.AssetClass.Trim().Length > FixedAsset.MaxNameLength)
            errors["assetClass"] = [$"Asset class is required and cannot exceed {FixedAsset.MaxNameLength} characters."];
        if (request.AcquisitionDate == default) errors["acquisitionDate"] = ["Acquisition date is required."];
        if (request.InServiceDate == default) errors["inServiceDate"] = ["In-service date is required."];
        if (request.AcquisitionCost <= 0) errors["acquisitionCost"] = ["Acquisition cost must be greater than zero."];
        if (request.ResidualValue < 0 || request.ResidualValue > request.AcquisitionCost)
            errors["residualValue"] = ["Residual value must be between zero and acquisition cost."];
        if (request.UsefulLifeMonths is < 1 or > 12000)
            errors["usefulLifeMonths"] = ["Useful life must be between 1 and 12000 months."];
        if (string.IsNullOrWhiteSpace(request.Currency))
            errors["currency"] = ["Currency is required."];
        else
        {
            try { _ = Currency.FromCode(request.Currency); }
            catch (ArgumentException exception) { errors["currency"] = [exception.Message]; }
            catch (NotSupportedException exception) { errors["currency"] = [exception.Message]; }
        }
        if (request.CostAccountId == Guid.Empty) errors["costAccountId"] = ["Cost account is required."];
        if (request.AccumulatedDepreciationAccountId == Guid.Empty)
            errors["accumulatedDepreciationAccountId"] = ["Accumulated depreciation account is required."];
        if (request.DepreciationExpenseAccountId == Guid.Empty)
            errors["depreciationExpenseAccountId"] = ["Depreciation expense account is required."];
        if (request.Description?.Length > FixedAsset.MaxDescriptionLength)
            errors["description"] = [$"Description cannot exceed {FixedAsset.MaxDescriptionLength} characters."];
        if (request.Location?.Length > FixedAsset.MaxMetadataLength)
            errors["location"] = [$"Location cannot exceed {FixedAsset.MaxMetadataLength} characters."];
        if (request.Custodian?.Length > FixedAsset.MaxMetadataLength)
            errors["custodian"] = [$"Custodian cannot exceed {FixedAsset.MaxMetadataLength} characters."];

        if (errors.Count > 0) return Results.ValidationProblem(errors);

        var id = await handler.HandleAsync(new CreateFixedAssetCommand(
            financialBookId, request.AssetNumber!, request.Name!, request.AssetClass!,
            request.AcquisitionDate, request.InServiceDate, request.AcquisitionCost,
            request.ResidualValue, request.UsefulLifeMonths, request.Currency!,
            request.CostAccountId, request.AccumulatedDepreciationAccountId,
            request.DepreciationExpenseAccountId, request.Description, request.Location,
            request.Custodian, request.DisposalGainLossAccountId,
            request.AccumulatedImpairmentAccountId, request.ImpairmentExpenseAccountId), cancellationToken);

        return Results.Created($"/api/financial-books/{financialBookId}/fixed-assets/{id}",
            new CreateFixedAssetResponse(id));
    }
}

internal sealed record CreateFixedAssetRequest(
    string? AssetNumber,
    string? Name,
    string? AssetClass,
    DateOnly AcquisitionDate,
    DateOnly InServiceDate,
    decimal AcquisitionCost,
    decimal ResidualValue,
    int UsefulLifeMonths,
    string? Currency,
    Guid CostAccountId,
    Guid AccumulatedDepreciationAccountId,
    Guid DepreciationExpenseAccountId,
    string? Description = null,
    string? Location = null,
    string? Custodian = null,
    Guid? DisposalGainLossAccountId = null,
    Guid? AccumulatedImpairmentAccountId = null,
    Guid? ImpairmentExpenseAccountId = null);

internal sealed record CreateFixedAssetResponse(Guid FixedAssetId);


internal sealed record FixedAssetListResponse(
    int Page, int PageSize, bool HasMore, IReadOnlyList<FixedAssetListItemResponse> Items);
internal sealed record FixedAssetListItemResponse(
    Guid Id, string AssetNumber, string Name, string AssetClass, DateOnly AcquisitionDate,
    DateOnly InServiceDate, decimal AcquisitionCost, decimal ResidualValue, string Currency, string Status);
internal sealed record FixedAssetDetailResponse(
    Guid Id, Guid FinancialBookId, string AssetNumber, string Name, string? Description,
    string? Location, string? Custodian, string AssetClass, DateOnly AcquisitionDate,
    DateOnly InServiceDate, decimal AcquisitionCost, decimal ResidualValue, int UsefulLifeMonths,
    string Currency, Guid CostAccountId, Guid AccumulatedDepreciationAccountId,
    Guid DepreciationExpenseAccountId, Guid? DisposalGainLossAccountId,
    Guid? AccumulatedImpairmentAccountId, Guid? ImpairmentExpenseAccountId, string Status,
    Guid? CapitalizationJournalEntryId, DateTimeOffset CreatedAt, DateTimeOffset? CapitalizedAt);


internal sealed record UpdateFixedAssetDraftRequest(
    string? Name,
    string? AssetClass,
    string? Description = null,
    string? Location = null,
    string? Custodian = null);

internal sealed record CapitalizeFixedAssetRequest(Guid CreditAccountId, DateOnly? AccountingDate = null);
internal sealed record CapitalizeFixedAssetResponse(Guid FixedAssetId, Guid JournalEntryId);

internal sealed record CreateFixedAssetDepreciationPolicyRequest(
    DateOnly EffectiveFrom,
    string StartConvention,
    string Rounding);

internal sealed record FixedAssetDepreciationPolicyResponse(
    Guid Id, Guid FinancialBookId, int Version, DateOnly EffectiveFrom,
    string StartConvention, string Rounding);

internal sealed record PostFixedAssetDepreciationRequest(
    DateOnly PeriodStart, DateOnly? AccountingDate = null);

internal sealed record FixedAssetEventResponse(
    Guid Id, string EventType, DateOnly AccountingDate, decimal Amount, string Currency,
    Guid JournalEntryId, Guid PerformedByUserId, DateTimeOffset OccurredAt, Guid? CorrectsEventId);

internal sealed record FixedAssetDepreciationRunResponse(
    Guid Id, Guid FixedAssetId, DateOnly PeriodStart, decimal Amount, string Currency,
    int PolicyVersion, DateOnly AccountingDate, Guid JournalEntryId, DateTimeOffset PostedAt);

internal sealed record FixedAssetDepreciationPostedResponse(
    Guid FixedAssetId, DateOnly PeriodStart, Guid JournalEntryId);

internal sealed record DisposeFixedAssetRequest(
    decimal ProceedsAmount, Guid? ProceedsAccountId = null, DateOnly? AccountingDate = null);

internal sealed record FixedAssetDisposedResponse(Guid FixedAssetId, Guid JournalEntryId);

public sealed record FixedAssetImpairmentStatusResponse(\n    Guid FixedAssetId, string Currency, decimal TotalImpairmentAmount,\n    decimal TotalReversalAmount, decimal NetImpairmentAmount);\npublic sealed record ConfigureFixedAssetImpairmentAccountsRequest(Guid AccumulatedImpairmentAccountId, Guid ImpairmentExpenseAccountId);
public sealed record PostFixedAssetImpairmentRequest(decimal RecoverableAmount, DateOnly? AccountingDate = null);
public sealed record FixedAssetImpairmentPostedResponse(Guid FixedAssetId, decimal RecoverableAmount, Guid JournalEntryId);
public sealed record ReverseFixedAssetImpairmentRequest(decimal RecoverableAmount, DateOnly? AccountingDate = null);
public sealed record FixedAssetImpairmentReversedResponse(Guid FixedAssetId, decimal RecoverableAmount, Guid JournalEntryId);
(Guid AccumulatedImpairmentAccountId, Guid ImpairmentExpenseAccountId);
public sealed record PostFixedAssetImpairmentRequest(decimal RecoverableAmount, DateOnly? AccountingDate = null);
public sealed record FixedAssetImpairmentPostedResponse(Guid FixedAssetId, decimal RecoverableAmount, Guid JournalEntryId);
public sealed record ReverseFixedAssetImpairmentRequest(decimal RecoverableAmount, DateOnly? AccountingDate = null);
public sealed record FixedAssetImpairmentReversedResponse(Guid FixedAssetId, decimal RecoverableAmount, Guid JournalEntryId);
