using InsuHub.Application.Orders;
using InsuHub.Application.Policies;
using InsuHub.Application.Tenancy;
using InsuHub.Domain.Orders;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace InsuHub.Infrastructure.Orders;

/// <summary>
/// Reconciles redirected payments with the gateway when the browser callback never arrived (FR-PAY-003).
/// A successful reconciliation marks the payment verified, marks the order paid and triggers issuance.
/// </summary>
public sealed partial class PaymentReconciliationService(
    IPaymentStore payments,
    IOrderStore orders,
    IPaymentGateway gateway,
    IIssuanceService issuance,
    PaymentReconciliationOptions options,
    TimeProvider timeProvider,
    ILogger<PaymentReconciliationService> logger) : IPaymentReconciliationService
{
    public async Task<PaymentReconciliationReport> ReconcileAsync(
        string tenantCode,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantCode);

        var pending = await payments.ListPendingAsync(tenantCode, cancellationToken).ConfigureAwait(false);
        var now = timeProvider.GetUtcNow();
        var verified = 0;
        var stillPending = 0;
        var failed = 0;

        foreach (var payment in pending)
        {
            if (string.IsNullOrWhiteSpace(payment.Authority))
            {
                continue;
            }

            if (now - payment.CreatedAt < options.MinAge)
            {
                stillPending++;
                continue;
            }

            GatewayStatusResult status;
            try
            {
                status = await gateway.GetStatusAsync(payment.Authority, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogStatusFailure(logger, payment.Id, ex);
                failed++;
                continue;
            }

            if (!status.Succeeded || !status.Paid)
            {
                stillPending++;
                continue;
            }

            payment.MarkVerified(status.ReferenceId ?? payment.Authority, payment.Amount, now);
            await payments.SaveAsync(payment, cancellationToken).ConfigureAwait(false);

            var order = await orders.FindAsync(tenantCode, payment.OrderId, cancellationToken).ConfigureAwait(false);
            if (order is not null && order.Status == OrderStatus.PendingPayment)
            {
                order.MarkPaid(payment.Id, now);
                await orders.SaveAsync(order, cancellationToken).ConfigureAwait(false);
            }

            var result = await issuance.TryIssueAsync(tenantCode, payment.OrderId, cancellationToken).ConfigureAwait(false);
            LogReconciled(logger, payment.Id, payment.OrderId, result.Outcome.ToString());
            verified++;
        }

        return new PaymentReconciliationReport(pending.Count, verified, stillPending, failed);
    }

    [LoggerMessage(EventId = 5070, Level = LogLevel.Information,
        Message = "Reconciled payment {PaymentId} for order {OrderId}: {Outcome}.")]
    private static partial void LogReconciled(ILogger logger, Guid paymentId, string orderId, string outcome);

    [LoggerMessage(EventId = 5071, Level = LogLevel.Warning,
        Message = "Gateway status check failed for payment {PaymentId}.")]
    private static partial void LogStatusFailure(ILogger logger, Guid paymentId, Exception exception);
}

/// <summary>Periodic reconciliation sweep for every active tenant.</summary>
public sealed partial class PaymentReconciliationWorker(
    IServiceScopeFactory scopeFactory,
    PaymentReconciliationOptions options,
    ILogger<PaymentReconciliationWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Enabled)
        {
            LogDisabled(logger);
            return;
        }

        using var timer = new PeriodicTimer(options.Interval);
        do
        {
            try
            {
                await ScanAsync(stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                LogScanFailure(logger, ex);
            }
        }
        while (await WaitAsync(timer, stoppingToken).ConfigureAwait(false));
    }

    public async Task<int> ScanAsync(CancellationToken cancellationToken = default)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var tenants = scope.ServiceProvider.GetRequiredService<ITenantDirectory>();
        var reconciliation = scope.ServiceProvider.GetRequiredService<IPaymentReconciliationService>();

        var reconciled = 0;
        foreach (var tenant in await tenants.ListAsync(cancellationToken).ConfigureAwait(false))
        {
            var report = await reconciliation.ReconcileAsync(tenant.Code, cancellationToken).ConfigureAwait(false);
            reconciled += report.Verified;
        }

        if (reconciled > 0)
        {
            LogSummary(logger, reconciled);
        }

        return reconciled;
    }

    private static async Task<bool> WaitAsync(PeriodicTimer timer, CancellationToken stoppingToken)
    {
        try
        {
            return await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            return false;
        }
    }

    [LoggerMessage(EventId = 5072, Level = LogLevel.Debug,
        Message = "Payment reconciliation worker is disabled.")]
    private static partial void LogDisabled(ILogger logger);

    [LoggerMessage(EventId = 5073, Level = LogLevel.Warning, Message = "Payment reconciliation scan failed.")]
    private static partial void LogScanFailure(ILogger logger, Exception exception);

    [LoggerMessage(EventId = 5074, Level = LogLevel.Information,
        Message = "Payment reconciliation verified {Count} payment(s).")]
    private static partial void LogSummary(ILogger logger, int count);
}

public sealed class PaymentReconciliationOptions
{
    public bool Enabled { get; set; } = true;

    public int IntervalSeconds { get; set; } = 300;

    public int MinAgeSeconds { get; set; } = 120;

    public TimeSpan Interval => TimeSpan.FromSeconds(Math.Clamp(IntervalSeconds, 30, 3600));

    public TimeSpan MinAge => TimeSpan.FromSeconds(Math.Clamp(MinAgeSeconds, 30, 3600));
}
