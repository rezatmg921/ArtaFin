using ArtaFin.Application;
using ArtaFin.Application.Features.FinancialBooks.CreateFinancialBook;
using ArtaFin.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

var command = args.Length > 0 ? args[0] : "help";
var operation = args.Length > 1 ? args[1] : string.Empty;
var allBooks = args.Any(argument =>
    string.Equals(argument, "--all", StringComparison.OrdinalIgnoreCase));
var bookIdArgument = GetOptionValue(args, "--book-id");

if (command is "help" or "--help" or "-h")
{
    PrintUsage();
    return 0;
}

if (!string.Equals(command, "chart-of-accounts", StringComparison.OrdinalIgnoreCase) ||
    operation is not ("plan" or "apply"))
{
    PrintUsage();
    return 2;
}

if (allBooks == (bookIdArgument is not null))
{
    Console.Error.WriteLine("Specify exactly one target: --all or --book-id <GUID>.");
    return 2;
}

Guid? financialBookId = null;
if (bookIdArgument is not null)
{
    if (!Guid.TryParse(bookIdArgument, out var parsedBookId) || parsedBookId == Guid.Empty)
    {
        Console.Error.WriteLine("The value supplied to --book-id must be a non-empty GUID.");
        return 2;
    }

    financialBookId = parsedBookId;
}

var builder = Host.CreateApplicationBuilder([]);
builder.Configuration.AddUserSecrets<Program>(optional: true);
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);

using var host = builder.Build();
await using var scope = host.Services.CreateAsyncScope();
var seeder = scope.ServiceProvider
    .GetRequiredService<SeedStandardAccountsForExistingBooksService>();

if (operation == "plan")
{
    var plan = await seeder.PlanAsync(financialBookId);
    Console.WriteLine($"Financial books checked: {plan.FinancialBooksProcessed}");
    Console.WriteLine($"Accounts that would be created: {plan.AccountsToCreate.Count}");
    Console.WriteLine($"Existing accounts with conflicting settings: {plan.Conflicts.Count}");

    foreach (var conflict in plan.Conflicts)
    {
        Console.WriteLine(
            $"CONFLICT | Book: {conflict.FinancialBookId} | Code: {conflict.Code} | Name: {conflict.ExistingName}");
        foreach (var difference in conflict.Differences)
            Console.WriteLine($"  - {difference}");
    }

    foreach (var item in plan.AccountsToCreate)
    {
        Console.WriteLine(
            $"Book: {item.FinancialBookId} | Code: {item.Code} | Name: {item.Name}");
    }

    return plan.Conflicts.Count == 0 ? 0 : 3;
}

Console.WriteLine("Applying standard chart-of-accounts updates...");
var result = await seeder.SeedAsync(financialBookId);
Console.WriteLine($"Financial books processed: {result.FinancialBooksProcessed}");
Console.WriteLine($"Accounts created: {result.AccountsCreated}");
return 0;

static string? GetOptionValue(string[] arguments, string option)
{
    for (var index = 0; index < arguments.Length - 1; index++)
    {
        if (string.Equals(arguments[index], option, StringComparison.OrdinalIgnoreCase))
            return arguments[index + 1];
    }

    return null;
}

static void PrintUsage()
{
    Console.WriteLine("ArtaFin maintenance commands:");
    Console.WriteLine("  chart-of-accounts plan --all");
    Console.WriteLine("  chart-of-accounts plan --book-id <GUID>");
    Console.WriteLine("  chart-of-accounts apply --all");
    Console.WriteLine("  chart-of-accounts apply --book-id <GUID>");
}
