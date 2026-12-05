using ArtaFin.Web.Components.Features.Accounts.Models;
using ArtaFin.Web.Infrastructure;

namespace ArtaFin.Web.Components.Features.Accounts.Services;

public sealed class AccountService(ArtaFinApiClient apiClient) : IAccountService
{
    public async Task<AccountListResponse> ListAsync(
        Guid financialBookId,
        string? search = null,
        int page = 1,
        int pageSize = 50,
        CancellationToken cancellationToken = default)
    {
        if (financialBookId == Guid.Empty)
            throw new ArgumentException("A financial book identifier is required.", nameof(financialBookId));
        if (page < 1)
            throw new ArgumentOutOfRangeException(nameof(page));
        if (pageSize is < 1 or > 200)
            throw new ArgumentOutOfRangeException(nameof(pageSize));

        var query = $"?page={page}&pageSize={pageSize}&search={Uri.EscapeDataString(search?.Trim() ?? string.Empty)}";
        var response = await apiClient.GetAsync<AccountListResponse>(
            $"/api/financial-books/{financialBookId}/accounts{query}",
            cancellationToken);

        return response ?? new AccountListResponse(page, pageSize, 0, []);
    }
}
