using ArtaFin.Application.Features.FinancialBooks.CreateFinancialBook;
using ArtaFin.Domain.Finance;

namespace ArtaFin.Api.Endpoints;

internal static class FinancialBookEndpoints
{
    public static IEndpointRouteBuilder MapFinancialBookEndpoints(
        this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/api/financial-books", CreateAsync)
            .WithName("CreateFinancialBook")
            .WithTags("FinancialBooks")
            .RequireAuthorization("Permission:FinancialBooks.Create")
            .Produces<CreateFinancialBookResponse>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .Produces(StatusCodes.Status401Unauthorized);

        return endpoints;
    }

    private static async Task<IResult> CreateAsync(
        CreateFinancialBookRequest request,
        CreateFinancialBookCommandHandler handler,
        CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();

        if (string.IsNullOrWhiteSpace(request.Name))
            errors["name"] = ["Financial book name is required."];
        else if (request.Name.Trim().Length > FinancialBook.MaxNameLength)
            errors["name"] = [$"Financial book name cannot exceed {FinancialBook.MaxNameLength} characters."];

        if (string.IsNullOrWhiteSpace(request.BaseCurrency))
        {
            errors["baseCurrency"] = ["Base currency is required."];
        }
        else
        {
            try
            {
                _ = Currency.FromCode(request.BaseCurrency);
            }
            catch (ArgumentException exception)
            {
                errors["baseCurrency"] = [exception.Message];
            }
            catch (NotSupportedException exception)
            {
                errors["baseCurrency"] = [exception.Message];
            }
        }

        var timeZoneId = string.IsNullOrWhiteSpace(request.TimeZoneId) ? "UTC" : request.TimeZoneId.Trim();
        if (timeZoneId.Length > FinancialBook.MaxTimeZoneIdLength)
            errors["timeZoneId"] = [$"Time zone id cannot exceed {FinancialBook.MaxTimeZoneIdLength} characters."];
        try { _ = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId); }
        catch (TimeZoneNotFoundException) { errors["timeZoneId"] = ["Time zone id is not recognized."]; }
        catch (InvalidTimeZoneException) { errors["timeZoneId"] = ["Time zone id is invalid."]; }

        if (errors.Count > 0)
            return Results.ValidationProblem(errors);

        var id = await handler.HandleAsync(
            new CreateFinancialBookCommand(request.Name!, request.BaseCurrency!, timeZoneId),
            cancellationToken);

        return Results.Created(
            (string?)null,
            new CreateFinancialBookResponse(id));
    }
}

internal sealed record CreateFinancialBookRequest(string? Name, string? BaseCurrency, string? TimeZoneId = "UTC");
internal sealed record CreateFinancialBookResponse(Guid Id);
