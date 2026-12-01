using System.Text;
using System.Threading.RateLimiting;
using ArtaFin.Api.CurrentUser;
using ArtaFin.Api.Endpoints;
using ArtaFin.Api.Errors;
using ArtaFin.Api.Security;
using ArtaFin.Application;
using ArtaFin.Application.Abstractions.Security;
using ArtaFin.Application.Features.FinancialBooks.CreateFinancialBook;
using ArtaFin.Infrastructure;
using ArtaFin.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.IdentityModel.Tokens;
using Microsoft.Extensions.Options;
using Microsoft.OpenApi;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOptions<JwtOptions>()
    .BindConfiguration(JwtOptions.SectionName)
    .Validate(options =>
        !string.IsNullOrWhiteSpace(options.Issuer) &&
        !string.IsNullOrWhiteSpace(options.Audience) &&
        Encoding.UTF8.GetByteCount(options.SigningKey) >= 32 &&
        options.AccessTokenMinutes is >= 5 and <= 60,
        "Authentication:Jwt must define Issuer, Audience, a SigningKey of at least 32 UTF-8 bytes, and AccessTokenMinutes between 5 and 60.")
    .ValidateOnStart();

builder.Services.AddSingleton<JwtOptions>(provider =>
    provider.GetRequiredService<IOptions<JwtOptions>>().Value);

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("auth", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 10,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }));
});

builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();
builder.Services.AddOpenApi(options =>
{
    options.AddDocumentTransformer((document, _, _) =>
    {
        document.Components ??= new OpenApiComponents();
        document.Components.SecuritySchemes = new Dictionary<string, IOpenApiSecurityScheme>
        {
            ["Bearer"] = new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                BearerFormat = "JWT",
                Description = "Enter the JWT access token. Swagger UI will send it as a Bearer token."
            }
        };

        return Task.CompletedTask;
    });

    options.AddOperationTransformer((operation, context, _) =>
    {
        var requiresAuthorization = context.Description.ActionDescriptor.EndpointMetadata
            .OfType<IAuthorizeData>()
            .Any();

        if (requiresAuthorization)
        {
            operation.Security ??= [];
            operation.Security.Add(new OpenApiSecurityRequirement
            {
                [new OpenApiSecuritySchemeReference("Bearer", context.Document)] = []
            });
        }

        var endpointName = context.Description.ActionDescriptor.EndpointMetadata
            .OfType<IEndpointNameMetadata>()
            .Select(metadata => metadata.EndpointName)
            .FirstOrDefault();

        var supportsIdempotencyKey =
            context.Description.HttpMethod == "POST" &&
            endpointName is "CreateExpense" or "CreateIncome" or "CreateTransfer" or "CreateFinancialObligationPayment" or "ReverseFinancialObligationPayment";

        if (supportsIdempotencyKey)
        {
            operation.Parameters ??= [];
            operation.Parameters.Add(new OpenApiParameter
            {
                Name = "Idempotency-Key",
                In = ParameterLocation.Header,
                Required = endpointName is "CreateFinancialObligationPayment" or "ReverseFinancialObligationPayment",
                Description = endpointName is "CreateFinancialObligationPayment" or "ReverseFinancialObligationPayment"
                    ? "Required key used to safely retry this payment operation. Reusing the same key with the same request returns the original result; using it with different request data returns 409 Conflict."
                    : "Optional key used to safely retry this financial operation. Reusing the same key with the same request returns the original result; using it with different request data returns 409 Conflict.",
                Schema = new OpenApiSchema
                {
                    Type = JsonSchemaType.String,
                    MaxLength = 128
                }
            });
        }

        return Task.CompletedTask;
    });
});
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();
builder.Services.AddSingleton<JwtTokenService>();
builder.Services.AddSingleton<IAccessTokenGenerator>(provider =>
    provider.GetRequiredService<JwtTokenService>());

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer();

builder.Services
    .AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Configure<IOptions<JwtOptions>>((options, jwtOptionsAccessor) =>
    {
        var jwtOptions = jwtOptionsAccessor.Value;
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwtOptions.Issuer,
            ValidateAudience = true,
            ValidAudience = jwtOptions.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(
                Encoding.UTF8.GetBytes(jwtOptions.SigningKey)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30),
            NameClaimType = "sub",
            RoleClaimType = "role"
        };
    });

builder.Services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();
builder.Services.AddScoped<IAuthorizationHandler, PermissionAuthorizationHandler>();
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("AdministratorOnly", policy =>
        policy.RequireAuthenticatedUser().RequireRole("Administrator"));
});
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);

var app = builder.Build();

if (args.Any(argument =>
        string.Equals(argument, "--seed-standard-accounts", StringComparison.OrdinalIgnoreCase)))
{
    await using var scope = app.Services.CreateAsyncScope();
    var seeder = scope.ServiceProvider
        .GetRequiredService<SeedStandardAccountsForExistingBooksService>();
    var result = await seeder.SeedAsync();

    Console.WriteLine(
        $"Standard chart of accounts processed {result.FinancialBooksProcessed} financial book(s); created {result.AccountsCreated} account(s).");
    return;
}

if (args.Any(argument =>
        string.Equals(argument, "--seed-initial-data", StringComparison.OrdinalIgnoreCase)))
{
    var administratorEmail = builder.Configuration["BootstrapAdmin:Email"];
    var administratorPassword = builder.Configuration["BootstrapAdmin:Password"];

    await using var scope = app.Services.CreateAsyncScope();
    var seeder = scope.ServiceProvider.GetRequiredService<InitialDataSeeder>();
    await seeder.SeedAsync(
        administratorEmail ?? string.Empty,
        administratorPassword ?? string.Empty);

    Console.WriteLine("ArtaFin initial roles and bootstrap administrator are ready.");
    return;
}

app.UseExceptionHandler();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/openapi/v1.json", "ArtaFin API v1");
        options.RoutePrefix = "swagger";
    });
}

app.UseHttpsRedirection();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/health", () => Results.Ok(new
{
    status = "Healthy",
    service = "ArtaFin API"
}))
.WithName("Health")
.AllowAnonymous();

app.MapAuthenticationEndpoints();
app.MapRoleManagementEndpoints();
app.MapUserManagementEndpoints();
app.MapFinancialBookEndpoints();
app.MapFinancialPeriodEndpoints();
app.MapAccountEndpoints();
app.MapFixedAssetEndpoints();
app.MapAccountListEndpoints();
app.MapAccountLedgerEndpoints();
app.MapAccountBalancesEndpoints();
app.MapTrialBalanceEndpoints();
app.MapIncomeStatementEndpoints();
app.MapBalanceSheetEndpoints();
app.MapChangesInEquityEndpoints();
app.MapCashFlowStatementEndpoints();
app.MapCashFlowReconciliationEndpoints();
app.MapFinancingLiabilitiesReconciliationEndpoints();
app.MapGeneralLedgerReconciliationEndpoints();
app.MapCashFlowAllocationEndpoints();
app.MapCashFlowNonCashDisclosureEndpoints();
app.MapEquityMovementCorrectionEndpoints();
app.MapLeaseContractEndpoints();
app.MapLeasePaymentScheduleEndpoints();
app.MapFinancialBookMemberEndpoints();
app.MapContactEndpoints();
app.MapFinancialObligationEndpoints();
app.MapFinancialObligationPaymentEndpoints();
app.MapJournalEntryEndpoints();
app.MapJournalEntryListEndpoints();
app.MapExpenseEndpoints();
app.MapIncomeEndpoints();
app.MapTransferEndpoints();

app.Run();

public partial class Program
{
}
