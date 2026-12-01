using ArtaFin.Application.Features.FixedAssets.CreateFixedAsset;
using ArtaFin.Domain.Finance;

namespace ArtaFin.Api.Endpoints;

internal static class FixedAssetEndpoints
{
    public static IEndpointRouteBuilder MapFixedAssetEndpoints(this IEndpointRouteBuilder endpoints)
    {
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
            request.Custodian, request.DisposalGainLossAccountId), cancellationToken);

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
    Guid? DisposalGainLossAccountId = null);

internal sealed record CreateFixedAssetResponse(Guid FixedAssetId);
