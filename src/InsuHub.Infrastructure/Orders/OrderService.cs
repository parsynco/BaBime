using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using InsuHub.Application.Auditing;
using InsuHub.Application.Billing;
using InsuHub.Application.Identity;
using InsuHub.Application.Inquiries;
using InsuHub.Application.Orders;
using InsuHub.Application.Pricing;
using InsuHub.Application.Tenancy;
using InsuHub.Domain.Orders;
using InsuHub.Domain.Pricing;
using Microsoft.Extensions.Logging;

namespace InsuHub.Infrastructure.Orders;

/// <summary>
/// Quote (draft → pending_payment.).
/// Quote (FR-QUOTE-003).
/// </summary>
public sealed partial class OrderService(
    IInquiryStore inquiries,
    IQuoteStore quotes,
    IOrderStore orders,
    ITenantDirectory tenants,
    ITenantSubscriptionStore subscriptions,
    ISubscriptionPlanStore subscriptionPlans,
    IAuditLog audit,
    IPaymentLinkService paymentLinks,
    ICustomerProfileDirectory customers,
    ITenantConfigService tenantConfig,
    OrderOptions options,
    TimeProvider timeProvider,
    ILogger<OrderService> logger) : IOrderService
{
    public async Task<OrderResult> AcceptQuoteAsync(AcceptQuoteCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var quote = await quotes.FindAsync(command.TenantCode, command.QuoteId, cancellationToken);
        if (quote is null)
        {
            return OrderResult.Fail(OrderFailure.QuoteNotFound, "QUOTE_NOT_FOUND", "نرخ انتخاب‌شده یافت نشد.");
        }

        var inquiry = await inquiries.FindAsync(command.TenantCode, quote.InquiryId, cancellationToken);
        if (inquiry is null || (inquiry.CustomerId != Guid.Empty && inquiry.CustomerId != command.CustomerId))
        {
            return OrderResult.Fail(OrderFailure.QuoteNotFound, "QUOTE_NOT_FOUND", "نرخ انتخاب‌شده یافت نشد.");
        }

        if (inquiry.CustomerId == Guid.Empty)
        {
            inquiry.AssignCustomer(command.CustomerId);
            await inquiries.SaveAsync(inquiry, cancellationToken);
        }

        var now = timeProvider.GetUtcNow();
        quote.Expire(now);
        await quotes.SaveAsync(quote, cancellationToken);

        var existing = await orders.FindByQuoteAsync(command.TenantCode, command.QuoteId, cancellationToken);
        if (existing is not null && existing.CustomerId == command.CustomerId)
        {
            return OrderResult.Ok(existing);
        }

        if (!quote.IsPayableAt(now))
        {
            return OrderResult.Fail(
                OrderFailure.QuoteExpired,
                "QUOTE_EXPIRED",
                "اعتبار این نرخ به پایان رسیده است؛ نرخ‌ها را دوباره دریافت کنید.");
        }

        Quote? additional = null;
        if (command.AdditionalQuoteId is { } additionalQuoteId)
        {
            additional = await quotes.FindAsync(command.TenantCode, additionalQuoteId, cancellationToken);
            if (additional is null
                || additional.InquiryId != quote.InquiryId
                || additional.CompanyCode != quote.CompanyCode
                || additional.Product.ProductCode != InsuranceProducts.Body
                || quote.Product.ProductCode == InsuranceProducts.Body)
            {
                return OrderResult.Fail(
                    OrderFailure.AdditionalQuoteInvalid,
                    "ADDITIONAL_QUOTE_INVALID",
                    "نرخ بدنه انتخاب‌شده با نرخ اصلی یا شرکت بیمه هم‌خوان نیست.");
            }

            additional.Expire(now);
            await quotes.SaveAsync(additional, cancellationToken);
            if (!additional.IsPayableAt(now))
            {
                return OrderResult.Fail(
                    OrderFailure.QuoteExpired,
                    "ADDITIONAL_QUOTE_EXPIRED",
                    "اعتبار نرخ بدنه به پایان رسیده است؛ نرخ‌ها را دوباره دریافت کنید.");
            }
        }

        var limitFailure = await CheckMonthlyCaseLimitAsync(
            command.TenantCode,
            command.CustomerId,
            cancellationToken).ConfigureAwait(false);
        if (limitFailure is not null)
        {
            return limitFailure;
        }

        var tenant = await tenants.FindByCodeAsync(command.TenantCode, cancellationToken);
        var tenantVerb = DeriveTenantVerb(tenant?.Branding.DisplayName ?? command.TenantCode);
        var orderId = $"{tenantVerb}{command.CustomerId:N}{now:yyyyMMddHHmmssffff}{RandomSuffix()}";

        var order = new Order(
            orderId,
            await orders.NextOrderNumberAsync(command.TenantCode, cancellationToken),
            command.TenantCode,
            command.CustomerId,
            quote.InquiryId,
            quote.Id,
            quote.CompanyCode,
            quote.CompanyName,
            quote.Breakdown.TotalAmount,
            now);

        // Phase 3: customer self-order uses customer's seller if set, else the tenant default seller.
        var customerProfile = await customers.FindAsync(command.TenantCode, command.CustomerId, cancellationToken).ConfigureAwait(false);
        var sellerId = customerProfile?.SellerId;
        if (sellerId is null)
        {
            sellerId = await ResolveDefaultSellerIdAsync(command.TenantCode, cancellationToken).ConfigureAwait(false);
        }
        order.SetSellerId(sellerId);
        order.SetCreatedByRole("customer");

        if (additional is not null)
        {
            order.AddAdditionalCoverage(additional.Id, additional.Breakdown.TotalAmount, now);
        }

        order.Accept(now, options.PaymentWindow);
        await orders.AddAsync(order, cancellationToken);
        quote.Consume();
        await quotes.SaveAsync(quote, cancellationToken);
        if (additional is not null)
        {
            additional.Consume();
            await quotes.SaveAsync(additional, cancellationToken);
        }

        await audit.RecordAsync(
            new AuditEntry(
                "order.created",
                $"سفارش {order.OrderNo} برای شرکت {order.CompanyName} با مبلغ {order.TotalAmount} ریال ایجاد شد.",
                TenantCode: command.TenantCode,
                ActorId: command.CustomerId,
                EntityType: "order",
                EntityId: order.Id.ToString()),
            cancellationToken);

        LogOrderCreated(logger, order.OrderNo, order.TenantCode);
        return OrderResult.Ok(order);
    }

    public async Task<OrderResult> CreateOnBehalfAsync(CreateOrderOnBehalfCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        var now = timeProvider.GetUtcNow();
        var orderId = $"{command.TenantCode.ToUpperInvariant()}{command.CustomerId:N}{now:yyyyMMddHHmmssffff}{RandomSuffix()}";
        var order = new Order(
            orderId,
            await orders.NextOrderNumberAsync(command.TenantCode, cancellationToken),
            command.TenantCode,
            command.CustomerId,
            Guid.Empty,
            Guid.Empty,
            command.CompanyCode,
            command.CompanyName,
            command.Amount,
            now);
        order.SetSellerId(command.SellerId);
        order.SetCreatedByRole("seller");
        order.SetType(command.Type);
        if (command.PaymentMode is "link" or "gateway")
        {
            order.MarkPendingPaymentManual(now, options.PaymentWindow);
            order.SetStatusCode("pending");
        }
        else if (!string.IsNullOrWhiteSpace(command.PaymentMode))
        {
            order.SetStatusCode("awaiting_accountant_approval");
        }
        else
        {
            order.SetStatusCode("pending");
        }
        await orders.AddAsync(order, cancellationToken);
        await audit.RecordAsync(new AuditEntry("order.created_by_seller", $"سفارش {order.OrderNo} توسط فروشنده ایجاد شد.", TenantCode: command.TenantCode, ActorId: command.SellerId, EntityType: "order", EntityId: order.Id), cancellationToken);

        string? redirectUrl = null;
        if (command.PaymentMode == "gateway")
        {
            // Payment initiation is handled by the caller/gateway flow; keep order payable.
            redirectUrl = null;
        }
        else if (command.PaymentMode == "link" && command.PaymentLinkReasonId is { } reasonId)
        {
            var link = await paymentLinks.CreateAsync(command.TenantCode, order.Id, command.Amount, reasonId, null, command.SellerId, "seller", 3600, cancellationToken);
            redirectUrl = $"/app/pay?token={Uri.EscapeDataString(link.Token ?? link.TokenHash)}";
        }
        return new OrderResult(order, OrderFailure.None, null, null, redirectUrl);
    }

    public async Task<OrderResult> CancelAsync(string tenantCode, Guid customerId, string orderId, CancellationToken cancellationToken = default)
    {
        var order = await orders.FindAsync(tenantCode, orderId, cancellationToken).ConfigureAwait(false);
        if (order is null || order.CustomerId != customerId)
        {
            return OrderResult.Fail(OrderFailure.OrderNotFound, "ORDER_NOT_FOUND", "سفارش یافت نشد.");
        }

        if (order.StatusCode is not ("pending" or "awaiting_customer_price"))
        {
            return OrderResult.Fail(OrderFailure.OrderNotPayable, "ORDER_CANCEL_NOT_ALLOWED", "لغو سفارش در این وضعیت مجاز نیست.");
        }

        order.Cancel(timeProvider.GetUtcNow(), "customer_cancel");
        order.SetStatusCode("cancelled");
        order.SetCompleted(true);
        await orders.SaveAsync(order, cancellationToken).ConfigureAwait(false);
        return OrderResult.Ok(order);
    }

    /// <summary>
    /// (FR-BIZ-002/004/023):
    /// UTC
    /// audit.
    /// </summary>
    private async Task<OrderResult?> CheckMonthlyCaseLimitAsync(
        string tenantCode,
        Guid customerId,
        CancellationToken cancellationToken)
    {
        var subscription = await subscriptions.FindAsync(tenantCode, cancellationToken).ConfigureAwait(false);
        if (subscription is null)
        {
            return null;
        }

        var plan = await subscriptionPlans
            .FindAsync(subscription.PlanCode, cancellationToken)
            .ConfigureAwait(false);
        if (plan?.MaxCasesPerMonth is not { } maxCases)
        {
            return null;
        }

        var tenantOrders = await orders.ListForTenantAsync(tenantCode, cancellationToken).ConfigureAwait(false);
        var now = timeProvider.GetUtcNow();
        var monthStart = new DateTimeOffset(now.Year, now.Month, 1, 0, 0, 0, TimeSpan.Zero);
        if (tenantOrders.Count(order => order.CreatedAt >= monthStart) < maxCases)
        {
            return null;
        }

        await audit.RecordAsync(
            new AuditEntry(
                "billing.case_limit_blocked",
                $"سقف پرونده ماهانه پلن «{plan.Name}» ({maxCases}) تکمیل شده است؛ ایجاد سفارش جدید مسدود شد.",
                TenantCode: subscription.TenantCode,
                ActorId: customerId,
                EntityType: "order"),
            cancellationToken).ConfigureAwait(false);

        LogCaseLimitBlocked(logger, plan.Code, subscription.TenantCode, maxCases);

        return OrderResult.Fail(
            OrderFailure.PlanLimitReached,
            "PLAN_CASE_LIMIT",
            $"سقف پرونده‌های ماهانه پلن «{plan.Name}» ({maxCases}) تکمیل شده است؛ برای ثبت پرونده جدید با کارگزاری تماس بگیرید.");
    }

    public async Task<Order?> GetAsync(
        string tenantCode,
        Guid customerId,
        string orderId,
        CancellationToken cancellationToken = default)
    {
        var order = await orders.FindAsync(tenantCode, orderId, cancellationToken);
        return order is null || order.CustomerId != customerId ? null : order;
    }

    public Task<IReadOnlyList<Order>> ListAsync(
        string tenantCode,
        Guid customerId,
        CancellationToken cancellationToken = default) =>
        orders.ListForCustomerAsync(tenantCode, customerId, cancellationToken);

    /// <summary>
    /// Resolves the tenant default seller from config key `default_seller_id`.
    /// A JSON string that parses as a Guid is used. Any other value (for example the tenant code marker)
    /// means the tenant itself is the default seller, so SellerId stays null.
    /// </summary>
    private async Task<Guid?> ResolveDefaultSellerIdAsync(string tenantCode, CancellationToken cancellationToken)
    {
        try
        {
            var valueJson = await tenantConfig.GetValueJsonAsync(tenantCode, "default_seller_id", cancellationToken).ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(valueJson)) return null;
            using var doc = System.Text.Json.JsonDocument.Parse(valueJson);
            if (doc.RootElement.ValueKind != System.Text.Json.JsonValueKind.String) return null;
            var raw = doc.RootElement.GetString();
            return Guid.TryParse(raw, out var id) ? id : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    [LoggerMessage(EventId = 5004, Level = LogLevel.Warning,
        Message = "Monthly case limit of plan {PlanCode} reached for tenant {TenantCode} (max {MaxCases}).")]
    private static partial void LogCaseLimitBlocked(ILogger logger, string planCode, string tenantCode, int maxCases);

    private static readonly char[] TenantVerbSeparators = new[] { ' ', '-', '_' };

    private static string DeriveTenantVerb(string displayName)
    {
        var parts = (displayName ?? string.Empty)
            .Split(TenantVerbSeparators, StringSplitOptions.RemoveEmptyEntries);
        var sb = new StringBuilder();
        foreach (var part in parts)
        {
            if (part.Length > 0) sb.Append(char.ToUpperInvariant(part[0]));
        }
        var verb = sb.ToString();
        if (string.IsNullOrWhiteSpace(verb))
        {
            verb = (displayName ?? string.Empty).Trim().ToUpperInvariant();
            if (verb.Length > 2) verb = verb[..2];
        }
        if (verb.Length > 4) verb = verb[..4];
        return verb;
    }

    private static string RandomSuffix()
    {
        const string chars = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";
        var bytes = RandomNumberGenerator.GetBytes(8);
        var sb = new StringBuilder(8);
        for (var i = 0; i < 8; i++)
        {
            sb.Append(chars[bytes[i] % chars.Length]);
        }
        return sb.ToString();
    }

    [LoggerMessage(EventId = 5001, Level = LogLevel.Information,
        Message = "Order {OrderNo} created for tenant {TenantCode}.")]
    private static partial void LogOrderCreated(ILogger logger, long orderNo, string tenantCode);
}
