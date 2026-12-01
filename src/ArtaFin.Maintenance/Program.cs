using System.Text;
using ArtaFin.Application;
using ArtaFin.Application.Features.FinancialBooks.CreateFinancialBook;
using ArtaFin.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

// Keep Persian account names readable in terminals that support UTF-8.
Console.OutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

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

var catalogIssues = StandardChartCatalogMetadata.Validate();
if (catalogIssues.Count > 0)
{
    Console.Error.WriteLine($"کاتالوگ حساب‌های استاندارد نسخه {StandardChartCatalogMetadata.Version} معتبر نیست:");
    foreach (var issue in catalogIssues)
        Console.Error.WriteLine($"  کد: {issue.Code} | {issue.Message}");

    Console.Error.WriteLine("هیچ عملیاتی انجام نشد.");
    return 4;
}

var builder = Host.CreateApplicationBuilder([]);
builder.Configuration.AddUserSecrets<Program>(optional: true);
builder.Logging.AddFilter(
    "Microsoft.EntityFrameworkCore.Database.Command",
    LogLevel.Warning);
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);

using var host = builder.Build();
await using var scope = host.Services.CreateAsyncScope();
var seeder = scope.ServiceProvider
    .GetRequiredService<SeedStandardAccountsForExistingBooksService>();

if (operation == "plan")
{
    var plan = await seeder.PlanAsync(financialBookId);

    Console.WriteLine();
    Console.WriteLine("برنامه بررسی سرفصل‌های استاندارد حسابداری");
    Console.WriteLine($"الگوی حساب‌ها: {StandardChartCatalogMetadata.Name} ({plan.CatalogVersion})");
    Console.WriteLine("========================================");
    Console.WriteLine($"تعداد دفاتر مالی بررسی‌شده: {plan.FinancialBooksProcessed}");
    Console.WriteLine($"تعداد حساب‌های استاندارد مفقود: {plan.AccountsToCreate.Count}");
    Console.WriteLine($"تعداد مغایرت‌ها: {plan.Conflicts.Count}");

    if (plan.Conflicts.Count > 0)
    {
        Console.WriteLine();
        Console.WriteLine("مغایرت‌ها (نیازمند بررسی؛ هیچ تغییری اعمال نشده است):");
        foreach (var conflict in plan.Conflicts)
        {
            Console.WriteLine(
                $"  دفتر: {conflict.FinancialBookId} | کد: {conflict.Code} | حساب موجود: {conflict.ExistingName}");
            foreach (var difference in conflict.Differences)
                Console.WriteLine($"    - {difference}");
        }
    }

    if (plan.AccountsToCreate.Count > 0)
    {
        Console.WriteLine();
        Console.WriteLine("حساب‌هایی که در صورت اجرای apply ایجاد خواهند شد:");
        foreach (var item in plan.AccountsToCreate)
        {
            Console.WriteLine($"  کد: {item.Code} | نام: {item.Name}");
            Console.WriteLine($"  دفتر مالی: {item.FinancialBookId}");
        }
    }
    else
    {
        Console.WriteLine();
        Console.WriteLine("حساب استاندارد مفقودی وجود ندارد.");
    }

    Console.WriteLine();
    Console.WriteLine(plan.Conflicts.Count == 0
        ? "نتیجه: بررسی بدون مغایرت پایان یافت. دستور plan هیچ تغییری در پایگاه داده ایجاد نکرد."
        : "نتیجه: به علت وجود مغایرت، اجرای apply مجاز نیست. ابتدا مغایرت‌ها را بررسی کنید.");

    return plan.Conflicts.Count == 0 ? 0 : 3;
}

Console.WriteLine("در حال اعمال سرفصل‌های استاندارد حسابداری...");
var result = await seeder.SeedAsync(financialBookId);
Console.WriteLine();
Console.WriteLine("نتیجه عملیات");
Console.WriteLine("============");
Console.WriteLine($"تعداد دفاتر مالی پردازش‌شده: {result.FinancialBooksProcessed}");
Console.WriteLine($"تعداد حساب‌های ایجادشده: {result.AccountsCreated}");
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
