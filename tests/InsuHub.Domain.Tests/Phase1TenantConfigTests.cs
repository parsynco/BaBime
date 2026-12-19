using InsuHub.Infrastructure.Tenancy;

namespace InsuHub.Domain.Tests;

/// <summary>
/// Phase 1: tenant config table plus schema validation (doc 5, R23).
/// </summary>
public sealed class Phase1TenantConfigTests
{
    private readonly InMemoryTenantConfigService _svc = new();

    [Fact]
    public async Task SetThenGetRoundTrips()
    {
        await _svc.SetAsync("t1", "payment_link.max_resend", "5", "admin");
        var value = await _svc.GetValueJsonAsync("t1", "payment_link.max_resend");
        Assert.Equal("5", value);
    }

    [Fact]
    public async Task DefaultValueIsReturnedWhenNotSet()
    {
        var value = await _svc.GetValueJsonAsync("t1", "payment_link.expiry_seconds");
        Assert.Equal("3600", value);
    }

    [Fact]
    public async Task UnknownKeyIsRejected()
    {
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _svc.SetAsync("t1", "unknown.key", "\"x\"", "admin"));
    }

    [Fact]
    public async Task BadValueTypeIsRejected()
    {
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _svc.SetAsync("t1", "payment_link.max_resend", "\"five\"", "admin"));
    }

    [Fact]
    public async Task OutOfRangeValueIsRejected()
    {
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _svc.SetAsync("t1", "payment_link.max_resend", "999", "admin"));
    }

    [Fact]
    public async Task DisallowedListValueIsRejected()
    {
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _svc.SetAsync("t1", "accountant.seller_info_mode", "\"full_extra\"", "admin"));
    }

    [Fact]
    public async Task TenantACannotReadTenantBValues()
    {
        await _svc.SetAsync("tA", "payment_link.max_resend", "7", "admin");
        await _svc.SetAsync("tB", "payment_link.max_resend", "2", "admin");

        Assert.Equal("7", await _svc.GetValueJsonAsync("tA", "payment_link.max_resend"));
        Assert.Equal("2", await _svc.GetValueJsonAsync("tB", "payment_link.max_resend"));
        var listA = await _svc.ListAsync("tA");
        Assert.Single(listA);
        Assert.Equal("tA", listA[0].TenantCode);
    }

    [Fact]
    public async Task SchemaHasAllDocFiveKeys()
    {
        var keys = (await _svc.ListSchemaAsync()).Select(s => s.Key).ToHashSet();
        Assert.Contains("payment_link.max_resend", keys);
        Assert.Contains("payment_link.expiry_seconds", keys);
        Assert.Contains("reassign_issuer.allowed_statuses", keys);
        Assert.Contains("accountant.seller_info_mode", keys);
        Assert.Contains("support_pool.default_rule", keys);
        Assert.Contains("support_payment_link.reason_types", keys);
        Assert.Contains("payment.leg1_source_account_required", keys);
    }
}
