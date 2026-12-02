using System.Runtime.InteropServices;
using System.Text;
using ArtaFin.Application;
using ArtaFin.Application.Features.FinancialBooks.CreateFinancialBook;
using ArtaFin.Application.Features.Accounts.AuditAccountHierarchy;
using ArtaFin.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

// Configure both the .NET streams and the native Windows console code page.
// The latter matters when this CLI is launched from a Windows console host.
if (OperatingSystem.IsWindows())
    WindowsConsoleEncoding.EnableUtf8();

Console.InputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
Console.OutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

// Package Manager Console captures child-process output through redirected streams.
// Write the full UTF-8 report to disk in that case, and leave only an ASCII path on the host stream.
using var reportOutput = MaintenanceReportOutput.Begin();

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

var isChartCommand = string.Equals(command, "chart-of-accounts", StringComparison.OrdinalIgnoreCase) &&
    (operation is "plan" or "apply");
var isHierarchyAuditCommand = string.Equals(command, "account-hierarchy", StringComparison.OrdinalIgnoreCase) &&
    operation == "audit";
var isParentCorrectionPlanCommand = string.Equals(command, "account-hierarchy", StringComparison.OrdinalIgnoreCase) &&
    operation == "plan-parent-corrections";
var isParentCorrectionApplyCommand = string.Equals(command, "account-hierarchy", StringComparison.OrdinalIgnoreCase) &&
    operation == "apply-parent-corrections";

if (!isChartCommand && !isHierarchyAuditCommand && !isParentCorrectionPlanCommand && !isParentCorrectionApplyCommand)
{
    PrintUsage();
    return 2;
}

if (isParentCorrectionApplyCommand && (allBooks || bookIdArgument is null))
{
    Console.Error.WriteLine("Parent corrections require exactly one --book-id <GUID>; --all is not supported.");
    return 2;
}

if (!isParentCorrectionApplyCommand && allBooks == (bookIdArgument is not null))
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
if (!isHierarchyAuditCommand && catalogIssues.Count > 0)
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
if (isHierarchyAuditCommand)
{
    var auditor = scope.ServiceProvider.GetRequiredService<AccountHierarchyAuditService>();
    var report = await auditor.AuditAsync(financialBookId);

    Console.WriteLine();
    Console.WriteLine("گزارش ممیزی سلسله‌مراتب سرفصل‌های حسابداری");
    Console.WriteLine("========================================");
    Console.WriteLine($"دفاتر مالی بررسی‌شده: {report.FinancialBooksAudited}");
    Console.WriteLine($"حساب‌های بررسی‌شده: {report.AccountsAudited}");
    Console.WriteLine($"تعداد مغایرت‌ها: {report.Issues.Count}");

    foreach (var issue in report.Issues)
    {
        Console.WriteLine(
            $"  [{issue.Kind}] دفتر: {issue.FinancialBookId} | حساب: {issue.AccountCode} ({issue.AccountId}) | والد: {issue.ParentAccountId}");
        Console.WriteLine($"    {issue.Description}");
    }

    Console.WriteLine();
    Console.WriteLine(report.IsClean
        ? "نتیجه: هیچ مغایرتی در روابط والد-فرزند پیدا نشد. هیچ داده‌ای تغییر نکرد."
        : "نتیجه: مغایرت پیدا شد. این فرمان فقط گزارش می‌دهد و هیچ داده‌ای را اصلاح نمی‌کند.");

    return report.IsClean ? 0 : 3;
}

if (isParentCorrectionPlanCommand)
{
    var planner = scope.ServiceProvider.GetRequiredService<StandardChartParentCorrectionService>();
    var plan = await planner.PlanAsync(financialBookId);

    Console.WriteLine();
    Console.WriteLine("گزارش پیشنهادی اصلاح والد حساب‌ها (فقط‌خواندنی)");
    Console.WriteLine($"نسخه کاتالوگ: {plan.CatalogVersion}");
    Console.WriteLine("============================================");
    Console.WriteLine($"دفاتر مالی بررسی‌شده: {plan.FinancialBooksProcessed}");
    Console.WriteLine($"حساب‌های بررسی‌شده: {plan.AccountsAudited}");
    Console.WriteLine($"تعداد پیشنهادهای قابل اعمال: {plan.Suggestions.Count}");
    Console.WriteLine($"تعداد حساب‌های دارای سابقه سند (غیرقابل اصلاح): {plan.BlockedAccounts.Count}");
    Console.WriteLine($"تعداد ایرادهای اعتبارسنجی: {plan.ValidationIssues.Count}");

    foreach (var blocked in plan.BlockedAccounts)
    {
        Console.WriteLine($"  [ردشده] دفتر: {blocked.FinancialBookId} | حساب: {blocked.AccountCode}");
        Console.WriteLine($"    {blocked.Reason}");
    }

    foreach (var issue in plan.ValidationIssues)
    {
        Console.WriteLine($"  [خطا: {issue.Code}] دفتر: {issue.FinancialBookId} | حساب: {issue.AccountCode}");
        Console.WriteLine($"    {issue.Description}");
    }

    foreach (var item in plan.Suggestions)
    {
        var currentParent = item.CurrentParentCode ??
            (item.CurrentParentAccountId is null ? "بدون والد" : $"والد ناموجود ({item.CurrentParentAccountId})");
        Console.WriteLine(
            $"  دفتر: {item.FinancialBookId} | حساب: {item.AccountCode} - {item.AccountName}");
        Console.WriteLine(
            $"    والد فعلی: {currentParent} | والد پیشنهادی: {item.ProposedParentCode} - {item.ProposedParentName}");
    }

    Console.WriteLine();
    Console.WriteLine();
    Console.WriteLine(plan.ValidationIssues.Count == 0
        ? "اعتبارسنجی: هیچ ایراد ساختاری یا چرخه‌ای در روابط فعلی و والدهای پیشنهادی پیدا نشد."
        : "اعتبارسنجی: ایرادهایی پیدا شد؛ پیشنهادها تا رفع آن‌ها نباید اعمال شوند.");
    Console.WriteLine(plan.IsClean
        ? "نتیجه: اختلافی با والدهای صریح کاتالوگ پیدا نشد. هیچ داده‌ای تغییر نکرد."
        : "نتیجه: پیشنهادها صرفاً جهت بررسی هستند؛ هیچ حساب یا سابقه‌ای تغییر نکرده است.");

    return plan.IsValid ? (plan.IsClean ? 0 : 3) : 4;
}

if (isParentCorrectionApplyCommand)
{
    var applier = scope.ServiceProvider.GetRequiredService<ApplyStandardChartParentCorrectionsService>();
    Console.WriteLine("در حال اعمال اصلاح والد حساب‌ها...");
    var applied = await applier.ApplyAsync(financialBookId!.Value);
    Console.WriteLine();
    Console.WriteLine("نتیجه عملیات اصلاح والد حساب‌ها");
    Console.WriteLine("==============================");
    Console.WriteLine($"دفتر مالی: {applied.FinancialBookId}");
    Console.WriteLine($"تعداد اصلاحات اعمال‌شده: {applied.CorrectionsApplied}");
    Console.WriteLine($"تعداد حساب‌های ردشده به دلیل داشتن سند ثبت‌شده: {applied.SkippedAccountCodes.Count}");
    if (applied.SkippedAccountCodes.Count > 0)
    {
        Console.WriteLine("حساب‌های ردشده (برای حفظ سوابق تاریخی تغییر والد داده نشدند):");
        foreach (var accountCode in applied.SkippedAccountCodes)
            Console.WriteLine($"  {accountCode}");
    }
    Console.WriteLine("برای اطمینان، فرمان account-hierarchy audit را اجرا کنید.");
    return 0;
}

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
    Console.WriteLine("  account-hierarchy plan-parent-corrections --all");
    Console.WriteLine("  account-hierarchy plan-parent-corrections --book-id <GUID>");
    Console.WriteLine("  account-hierarchy apply-parent-corrections --book-id <GUID>");
    Console.WriteLine("  account-hierarchy audit --all");
    Console.WriteLine("  account-hierarchy audit --book-id <GUID>");
}


internal static class WindowsConsoleEncoding
{
    private const uint Utf8CodePage = 65001;

    public static void EnableUtf8()
    {
        _ = SetConsoleCP(Utf8CodePage);
        _ = SetConsoleOutputCP(Utf8CodePage);
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetConsoleCP(uint codePage);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetConsoleOutputCP(uint codePage);
}


internal sealed class MaintenanceReportOutput : IDisposable
{
    private readonly TextWriter? _originalOut;
    private readonly TextWriter? _originalError;
    private readonly StreamWriter? _reportWriter;
    private readonly string? _reportPath;

    private MaintenanceReportOutput()
    {
        if (!Console.IsOutputRedirected && !Console.IsErrorRedirected)
            return;

        _originalOut = Console.Out;
        _originalError = Console.Error;

        var directory = Path.Combine(
            Environment.CurrentDirectory,
            "artifacts",
            "maintenance-reports");
        Directory.CreateDirectory(directory);

        _reportPath = Path.GetFullPath(Path.Combine(
            directory,
            $"maintenance-{DateTimeOffset.Now:yyyyMMdd-HHmmss-fff}.txt"));

        _reportWriter = new StreamWriter(
            new FileStream(_reportPath, FileMode.CreateNew, FileAccess.Write, FileShare.Read),
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false))
        {
            AutoFlush = true
        };

        Console.SetOut(_reportWriter);
        Console.SetError(_reportWriter);
    }

    public static MaintenanceReportOutput Begin() => new();

    public void Dispose()
    {
        if (_reportWriter is null)
            return;

        _reportWriter.Flush();
        Console.SetOut(_originalOut!);
        Console.SetError(_originalError!);
        _reportWriter.Dispose();

        // Keep this notification ASCII-only because redirected hosts such as PMC
        // may decode the child process output using a legacy code page.
        _originalOut!.WriteLine($"Persian report saved as UTF-8: {_reportPath}");
        _originalOut.Flush();
    }
}
