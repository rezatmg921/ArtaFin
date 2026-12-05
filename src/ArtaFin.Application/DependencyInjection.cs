using ArtaFin.Application.Features.Accounts.CreateAccount;
using ArtaFin.Application.Features.Accounts.AuditAccountHierarchy;
using ArtaFin.Application.Features.FixedAssets.CreateFixedAsset;
using ArtaFin.Application.Features.FixedAssets.ConfigureImpairmentAccounts;
using ArtaFin.Application.Features.Contacts;
using ArtaFin.Application.Features.Obligations;
using ArtaFin.Application.Features.ObligationPayments;
using ArtaFin.Application.Features.CashFlowAllocations;
using ArtaFin.Application.Features.FinancialPeriods;
using ArtaFin.Application.Features.CashFlowNonCashDisclosures;
using ArtaFin.Application.Features.EquityMovementCorrections;
using ArtaFin.Application.Features.Authentication;
using ArtaFin.Application.Features.FinancialBooks.CreateFinancialBook;
using ArtaFin.Application.Features.FinancialBooks.InviteMember;
using ArtaFin.Application.Features.FinancialBooks.ListMembers;
using ArtaFin.Application.Features.FinancialBooks.ManageMember;
using ArtaFin.Application.Features.JournalEntries.CreateJournalEntry;
using ArtaFin.Application.Features.JournalEntries.GetJournalEntry;
using ArtaFin.Application.Features.LeaseAccounting;
using ArtaFin.Application.Features.BankLoans;
using ArtaFin.Application.Features.RoleManagement;
using ArtaFin.Application.Features.UserManagement;
using MediatR;
using Microsoft.Extensions.DependencyInjection;

namespace ArtaFin.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddMediatR(configuration =>
            configuration.RegisterServicesFromAssembly(typeof(DependencyInjection).Assembly));

        services.AddScoped<CreateAccountCommandHandler>();
        services.AddScoped<AccountHierarchyAuditService>();
        services.AddScoped<CreateFixedAssetCommandHandler>();
        services.AddScoped<ConfigureFixedAssetImpairmentAccountsCommandHandler>();
        services.AddScoped<ContactService>();
        services.AddScoped<FinancialObligationService>();
        services.AddScoped<FinancialObligationPaymentService>();
        services.AddScoped<CashFlowAllocationService>();
        services.AddScoped<FinancialPeriodService>();
        services.AddScoped<CashFlowNonCashDisclosureService>();
        services.AddScoped<EquityMovementCorrectionService>();
        services.AddScoped<LeaseContractService>();
        services.AddScoped<LeasePaymentScheduleService>();
        services.AddScoped<BankLoanPaymentScheduleService>();
        services.AddScoped<BankLoanInstallmentPaymentService>();
        services.AddScoped<CreateFinancialBookCommandHandler>();
        services.AddScoped<SeedStandardAccountsForExistingBooksService>();
        services.AddScoped<StandardChartParentCorrectionService>();
        services.AddScoped<ApplyStandardChartParentCorrectionsService>();
        services.AddScoped<AuthenticationService>();
        services.AddScoped<RoleManagementService>();
        services.AddScoped<UserManagementService>();
        services.AddScoped<InviteFinancialBookMemberCommandHandler>();
        services.AddScoped<ListFinancialBookMembersQueryHandler>();
        services.AddScoped<ChangeFinancialBookMemberRoleCommandHandler>();
        services.AddScoped<RevokeFinancialBookMemberCommandHandler>();
        return services;
    }
}
