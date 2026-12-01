using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using ArtaFin.Application.Abstractions.Persistence;
using ArtaFin.Application.Abstractions.Security;
using ArtaFin.Application.Features.CashFlowAllocations;
using ArtaFin.Domain.Finance;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace ArtaFin.UnitTests.Api;

public sealed class CashFlowAllocationApiTests
{
    private const string Issuer = "ArtaFin.IntegrationTests";
    private const string Audience = "ArtaFin.IntegrationTests.Client";
    private const string SigningKey = "integration-test-signing-key-at-least-32-bytes";

    [Fact]
    public async Task GetAllocationSet_WhenTokenBelongsToOwner_ReturnsAllocationSet()
    {
        var ownerId = Guid.NewGuid();
        var book = CreateBook(ownerId);
        var allocationSet = CreateAllocationSet(book.Id, ownerId);
        using var factory = new CashFlowAllocationApiFactory(book, allocationSet);
        using var client = CreateAuthenticatedClient(factory, ownerId);

        using var response = await client.GetAsync(
            $"/api/financial-books/{book.Id}/cash-flow-allocations/{allocationSet.Id}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var payload = await response.Content.ReadFromJsonAsync<CashFlowAllocationSetResponse>();
        Assert.NotNull(payload);
        Assert.Equal(allocationSet.Id, payload.Id);
        Assert.Equal(book.Id, payload.FinancialBookId);
        Assert.Equal(allocationSet.SourceJournalEntryId, payload.SourceJournalEntryId);
    }

    [Fact]
    public async Task GetAllocationSet_WhenRequestedThroughAnotherBook_ReturnsNotFound()
    {
        var ownerId = Guid.NewGuid();
        var book = CreateBook(ownerId);
        var allocationSet = CreateAllocationSet(book.Id, ownerId);
        using var factory = new CashFlowAllocationApiFactory(book, allocationSet);
        using var client = CreateAuthenticatedClient(factory, ownerId);

        using var response = await client.GetAsync(
            $"/api/financial-books/{Guid.NewGuid()}/cash-flow-allocations/{allocationSet.Id}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetailsResponse>();
        Assert.NotNull(problem);
        Assert.Equal(404, problem.Status);
        Assert.Equal("Financial book not found", problem.Title);
    }

    [Fact]
    public async Task GetAllocationSet_WhenCallerIsOnlyViewer_ReturnsNotFound()
    {
        var ownerId = Guid.NewGuid();
        var viewerId = Guid.NewGuid();
        var book = CreateBook(ownerId);
        var member = FinancialBookMember.Grant(
            Guid.NewGuid(), book.Id, viewerId, FinancialBookRole.Viewer,
            DateTimeOffset.UtcNow.AddMinutes(-5));
        var allocationSet = CreateAllocationSet(book.Id, ownerId);
        using var factory = new CashFlowAllocationApiFactory(book, allocationSet, member);
        using var client = CreateAuthenticatedClient(factory, viewerId);

        using var response = await client.GetAsync(
            $"/api/financial-books/{book.Id}/cash-flow-allocations/{allocationSet.Id}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetailsResponse>();
        Assert.NotNull(problem);
        Assert.Equal(404, problem.Status);
        Assert.Equal("Financial book not found", problem.Title);
    }

    [Fact]
    public async Task GetAllocationHistory_WhenCallerIsOnlyViewer_ReturnsNotFound()
    {
        var ownerId = Guid.NewGuid();
        var viewerId = Guid.NewGuid();
        var book = CreateBook(ownerId);
        var member = FinancialBookMember.Grant(
            Guid.NewGuid(), book.Id, viewerId, FinancialBookRole.Viewer,
            DateTimeOffset.UtcNow.AddMinutes(-5));
        var allocationSet = CreateAllocationSet(book.Id, ownerId);
        using var factory = new CashFlowAllocationApiFactory(book, allocationSet, member);
        using var client = CreateAuthenticatedClient(factory, viewerId);

        using var response = await client.GetAsync(
            $"/api/financial-books/{book.Id}/journal-entries/{allocationSet.SourceJournalEntryId}/lines/1/cash-flow-allocations");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetailsResponse>();
        Assert.NotNull(problem);
        Assert.Equal("Financial book not found", problem.Title);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task GetAllocationHistory_WithNonPositiveLineNumber_ReturnsValidationProblem(int lineNumber)
    {
        var ownerId = Guid.NewGuid();
        var book = CreateBook(ownerId);
        var allocationSet = CreateAllocationSet(book.Id, ownerId);
        using var factory = new CashFlowAllocationApiFactory(book, allocationSet);
        using var client = CreateAuthenticatedClient(factory, ownerId);

        using var response = await client.GetAsync(
            $"/api/financial-books/{book.Id}/journal-entries/{allocationSet.SourceJournalEntryId}/lines/{lineNumber}/cash-flow-allocations");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemResponse>();
        Assert.NotNull(problem);
        Assert.Contains("lineNumber", problem.Errors.Keys);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task CreateDraft_WithNonPositiveLineNumber_ReturnsValidationProblem(int lineNumber)
    {
        var ownerId = Guid.NewGuid();
        var book = CreateBook(ownerId);
        var allocationSet = CreateAllocationSet(book.Id, ownerId);
        using var factory = new CashFlowAllocationApiFactory(book, allocationSet);
        using var client = CreateAuthenticatedClient(factory, ownerId);

        using var response = await client.PostAsync(
            $"/api/financial-books/{book.Id}/journal-entries/{Guid.NewGuid()}/lines/{lineNumber}/cash-flow-allocations",
            content: null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemResponse>();
        Assert.NotNull(problem);
        Assert.Contains("lineNumber", problem.Errors.Keys);
    }

    [Theory]
    [MemberData(nameof(GetInvalidAllocationRequests))]
    public async Task AddAllocation_WithInvalidRequest_ReturnsValidationProblem(object request)
    {
        var ownerId = Guid.NewGuid();
        var book = CreateBook(ownerId);
        var allocationSet = CreateAllocationSet(book.Id, ownerId);
        using var factory = new CashFlowAllocationApiFactory(book, allocationSet);
        using var client = CreateAuthenticatedClient(factory, ownerId);

        using var response = await client.PostAsJsonAsync(
            $"/api/financial-books/{book.Id}/cash-flow-allocations/{allocationSet.Id}/items",
            request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemResponse>();
        Assert.NotNull(problem);
        Assert.NotEmpty(problem.Errors);
    }

    public static IEnumerable<object[]> GetInvalidAllocationRequests()
    {
        yield return
        [
            new
            {
                amount = 0m,
                activity = "Operating",
                category = "ValidCategory",
                counterpartLineNumber = 2,
                memo = (string?)null
            }
        ];
        yield return
        [
            new
            {
                amount = 10m,
                activity = "Other",
                category = "ValidCategory",
                counterpartLineNumber = 2,
                memo = (string?)null
            }
        ];
        yield return
        [
            new
            {
                amount = 10m,
                activity = "Operating",
                category = "invalid-category",
                counterpartLineNumber = 2,
                memo = (string?)null
            }
        ];
        yield return
        [
            new
            {
                amount = 10m,
                activity = "Operating",
                category = "ValidCategory",
                counterpartLineNumber = 0,
                memo = (string?)null
            }
        ];
        yield return
        [
            new
            {
                amount = 10m,
                activity = "Operating",
                category = "ValidCategory",
                counterpartLineNumber = 2,
                memo = new string('x', CashFlowAllocationSet.MaxMemoLength + 1)
            }
        ];
    }

    private static HttpClient CreateAuthenticatedClient(
        CashFlowAllocationApiFactory factory,
        Guid userId)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer",
                factory.Services.GetRequiredService<IAccessTokenGenerator>()
                    .CreateToken(userId, "cash-flow-api-test@artafin.local").Token);
        return client;
    }

    private static FinancialBook CreateBook(Guid ownerId) =>
        FinancialBook.Create(Guid.NewGuid(), ownerId, "Cash-flow API test", "USD", DateTimeOffset.UtcNow);

    private static CashFlowAllocationSet CreateAllocationSet(Guid bookId, Guid ownerId) =>
        CashFlowAllocationSet.Create(
            Guid.NewGuid(), bookId, Guid.NewGuid(), 1, 100m, "USD",
            ownerId, DateTimeOffset.UtcNow);

    private sealed class CashFlowAllocationApiFactory : WebApplicationFactory<Program>
    {
        private readonly FinancialBook _book;
        private readonly FinancialBookMember? _member;

        public FakeCashFlowAllocationRepository Allocations { get; }

        public CashFlowAllocationApiFactory(
            FinancialBook book,
            CashFlowAllocationSet allocationSet,
            FinancialBookMember? member = null)
        {
            _book = book;
            _member = member;
            Allocations = new FakeCashFlowAllocationRepository(allocationSet);
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.ConfigureAppConfiguration((_, configuration) =>
            {
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Authentication:Jwt:Issuer"] = Issuer,
                    ["Authentication:Jwt:Audience"] = Audience,
                    ["Authentication:Jwt:SigningKey"] = SigningKey,
                    ["Authentication:Jwt:AccessTokenMinutes"] = "15",
                    ["ConnectionStrings:ArtaFin"] =
                        "Server=localhost;Database=ArtaFin_CashFlowAllocationApiTests;User ID=sa;Password=NotUsed_OnlyForHostStartup!;TrustServerCertificate=True"
                });
            });

            builder.ConfigureTestServices(services =>
            {
                services.UseTestPermissionAuthorization();
                services.RemoveAll<IFinancialBookRepository>();
                services.RemoveAll<ICashFlowAllocationRepository>();
                services.AddSingleton<IFinancialBookRepository>(
                    new FakeFinancialBookRepository(_book, _member));
                services.AddSingleton<ICashFlowAllocationRepository>(Allocations);
            });
        }
    }

    private sealed class FakeFinancialBookRepository(
        FinancialBook book,
        FinancialBookMember? member) : IFinancialBookRepository
    {
        public Task<FinancialBook?> GetByIdAsync(
            Guid financialBookId,
            CancellationToken cancellationToken) =>
            Task.FromResult<FinancialBook?>(book.Id == financialBookId ? book : null);

        public Task<FinancialBookMember?> GetMemberAsync(
            Guid financialBookId,
            Guid userId,
            CancellationToken cancellationToken) =>
            Task.FromResult<FinancialBookMember?>(
                member?.FinancialBookId == financialBookId && member.UserId == userId
                    ? member
                    : null);

        public Task<FinancialBookMember?> GetMemberByIdAsync(
            Guid financialBookId,
            Guid membershipId,
            CancellationToken cancellationToken) =>
            Task.FromResult<FinancialBookMember?>(null);

        public Task<IReadOnlyList<FinancialBookMemberSummary>> GetActiveMembersAsync(
            Guid financialBookId,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<FinancialBookMemberSummary>>(
                Array.Empty<FinancialBookMemberSummary>());

        public Task AddMemberAsync(
            FinancialBookMember member,
            CancellationToken cancellationToken) =>
            throw new NotImplementedException();
    }

    private sealed class FakeCashFlowAllocationRepository(
        CashFlowAllocationSet allocationSet) : ICashFlowAllocationRepository
    {
        public Task<CashFlowAllocationSet?> GetByIdAsync(
            Guid financialBookId,
            Guid allocationSetId,
            bool tracking,
            CancellationToken cancellationToken) =>
            Task.FromResult<CashFlowAllocationSet?>(
                allocationSet.FinancialBookId == financialBookId && allocationSet.Id == allocationSetId
                    ? allocationSet
                    : null);

        public Task<IReadOnlyList<CashFlowAllocationSet>> GetBySourceAsync(
            Guid financialBookId,
            Guid journalEntryId,
            int lineNumber,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<CashFlowAllocationSet>>(
                allocationSet.FinancialBookId == financialBookId &&
                allocationSet.SourceJournalEntryId == journalEntryId &&
                allocationSet.SourceLineNumber == lineNumber
                    ? [allocationSet]
                    : Array.Empty<CashFlowAllocationSet>());

        public Task<CashFlowSourceLine?> GetSourceLineAsync(
            Guid financialBookId,
            Guid journalEntryId,
            int lineNumber,
            CancellationToken cancellationToken) =>
            Task.FromResult<CashFlowSourceLine?>(
                allocationSet.FinancialBookId == financialBookId &&
                allocationSet.SourceJournalEntryId == journalEntryId &&
                allocationSet.SourceLineNumber == lineNumber
                    ? new CashFlowSourceLine(
                        journalEntryId, financialBookId, lineNumber, Guid.NewGuid(),
                        AccountType.Asset, CashFlowAccountType.Cash,
                        PostingSide.Debit, allocationSet.SourceAmount, allocationSet.Currency)
                    : null);

        public Task LockSourceEntryAsync(Guid financialBookId, Guid journalEntryId, CancellationToken cancellationToken) =>
            throw new NotImplementedException();
        public Task LockAllocationSetAsync(Guid financialBookId, Guid allocationSetId, CancellationToken cancellationToken) =>
            throw new NotImplementedException();
        public Task<CashFlowAllocationSet?> GetDraftForSourceAsync(Guid journalEntryId, int lineNumber, CancellationToken cancellationToken) =>
            throw new NotImplementedException();
        public Task<CashFlowAllocationSet?> GetFinalizedForSourceAsync(Guid journalEntryId, int lineNumber, CancellationToken cancellationToken) =>
            throw new NotImplementedException();
        public Task<int> GetNextVersionAsync(Guid journalEntryId, int lineNumber, CancellationToken cancellationToken) =>
            throw new NotImplementedException();
        public Task<decimal> GetAllocatedAmountForCounterpartAsync(Guid journalEntryId, int sourceLineNumber, int counterpartLineNumber, CancellationToken cancellationToken) =>
            throw new NotImplementedException();
        public Task AddAsync(CashFlowAllocationSet allocationSet, CancellationToken cancellationToken) =>
            throw new NotImplementedException();
        public void AddAllocation(CashFlowAllocation allocation) =>
            throw new NotImplementedException();
        public void DeleteDraft(CashFlowAllocationSet allocationSet) =>
            throw new NotImplementedException();
        public Task SaveChangesAsync(CancellationToken cancellationToken) =>
            throw new NotImplementedException();
    }

    private sealed record CashFlowAllocationSetResponse(
        Guid Id,
        Guid FinancialBookId,
        Guid SourceJournalEntryId,
        int SourceLineNumber,
        decimal SourceAmount,
        string Currency,
        int Version,
        Guid? SupersedesAllocationSetId,
        string Status,
        Guid CreatedBy,
        DateTimeOffset CreatedAt,
        Guid? FinalizedBy,
        DateTimeOffset? FinalizedAt,
        decimal AllocatedAmount,
        decimal RemainingAmount,
        IReadOnlyList<object> Allocations);

    private sealed record ValidationProblemResponse(Dictionary<string, string[]> Errors);

    private sealed record ProblemDetailsResponse(int? Status, string? Title, string? Detail);
}
