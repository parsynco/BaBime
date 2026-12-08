using System.Security.Claims;
using InsuHub.Application.Common;
using InsuHub.Application.Orders;
using InsuHub.Application.Policies;
using InsuHub.Domain.Orders;
using InsuHub.Domain.Policies;
using InsuHub.Infrastructure.Identity;
using InsuHub.Web.Auth;

namespace InsuHub.Web.Api;

/// <summary>
/// API S5. claim callback
/// verify (FR-PAY-002).
/// </summary>
public static class OrderEndpoints
{
    private const string IdempotencyHeader = "Idempotency-Key";

    public static IEndpointRouteBuilder MapOrderEndpoints(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        var customer = app.MapGroup("/api/v1").RequireAuthorization("Customer");

        customer.MapPost("/quotes/{quoteId:guid}/accept", async (
            Guid quoteId,
            Guid? additionalQuoteId,
            ClaimsPrincipal user,
            IOrderService orders,
            CancellationToken ct) =>
        {
            if (!TryReadCaller(user, out var tenantCode, out var customerId))
            {
                return Unauthorized();
            }

            var result = await orders.AcceptQuoteAsync(
                new AcceptQuoteCommand(tenantCode, customerId, quoteId, additionalQuoteId),
                ct);
            return result.Succeeded
                ? Results.Created($"/api/v1/me/orders/{result.Order!.Id}", new { data = MapOrder(result.Order!) })
                : Failure(result);
        });

        customer.MapGet("/me/orders", async (
            ClaimsPrincipal user,
            IOrderService orders,
            CancellationToken ct) =>
        {
            if (!TryReadCaller(user, out var tenantCode, out var customerId))
            {
                return Unauthorized();
            }

            var list = await orders.ListAsync(tenantCode, customerId, ct);
            return Results.Ok(new { data = list.Select(MapOrder).ToArray() });
        });

        customer.MapGet("/me/orders/{orderId}", async (
            string orderId,
            ClaimsPrincipal user,
            IOrderService orders,
            IPaymentStore payments,
            IPolicyStore policies,
            IIssuanceService issuance,
            CancellationToken ct) =>
        {
            if (!TryReadCaller(user, out var tenantCode, out var customerId))
            {
                return Unauthorized();
            }

            var order = await orders.GetAsync(tenantCode, customerId, orderId, ct);
            if (order is null)
            {
                return NotFound("ORDER_NOT_FOUND", "سفارش یافت نشد.");
            }

            var attempts = await payments.ListForOrderAsync(tenantCode, orderId, ct);
            var policy = await policies.FindByOrderAsync(tenantCode, orderId, ct);
            return Results.Ok(new
            {
                data = MapOrderDetail(
                    order,
                    attempts,
                    policy is null ? null : PolicyEndpoints.MapPolicy(policy, issuance)),
            });
        });

        // FR-CUST-004: authenticated customer resumes an incomplete case by order number for 72 hours.
        customer.MapGet("/me/cases/{orderNo:long}", async (
            long orderNo,
            ClaimsPrincipal user,
            IOrderService orders,
            IPaymentStore payments,
            IPolicyStore policies,
            IIssuanceService issuance,
            TimeProvider timeProvider,
            CancellationToken ct) =>
        {
            if (!TryReadCaller(user, out var tenantCode, out var customerId))
            {
                return Unauthorized();
            }

            var order = (await orders.ListAsync(tenantCode, customerId, ct))
                .FirstOrDefault(candidate => candidate.OrderNo == orderNo);
            if (order is null)
            {
                return NotFound("CASE_NOT_FOUND", "پرونده‌ای با این شماره برای شما ثبت نشده است.");
            }

            if (order.CreatedAt.AddHours(72) < timeProvider.GetUtcNow())
            {
                return Results.Json(
                    new { error = new { code = "CASE_RESUME_EXPIRED", message = "مهلت ۷۲ ساعته ادامه پرونده به پایان رسیده است." } },
                    statusCode: StatusCodes.Status410Gone);
            }

            var attempts = await payments.ListForOrderAsync(tenantCode, order.Id, ct);
            var policy = await policies.FindByOrderAsync(tenantCode, order.Id, ct);
            return Results.Ok(new
            {
                data = MapOrderDetail(
                    order,
                    attempts,
                    policy is null ? null : PolicyEndpoints.MapPolicy(policy, issuance)),
                resumeUrl = $"/api/v1/me/orders/{order.Id}",
            });
        });

        // FR-PAY-005: printable payment receipt for the authenticated customer.
        customer.MapGet("/me/orders/{orderId}/receipt", async (
            string orderId,
            ClaimsPrincipal user,
            IOrderService orders,
            IPaymentStore payments,
            IPolicyStore policies,
            CancellationToken ct) =>
        {
            if (!TryReadCaller(user, out var tenantCode, out var customerId))
            {
                return Unauthorized();
            }

            var order = await orders.GetAsync(tenantCode, customerId, orderId, ct);
            if (order is null)
            {
                return NotFound("ORDER_NOT_FOUND", "سفارش یافت نشد.");
            }

            var attempts = await payments.ListForOrderAsync(tenantCode, orderId, ct);
            var paid = attempts.FirstOrDefault(payment => payment.Status == PaymentStatus.Verified);
            if (paid is null)
            {
                return NotFound("RECEIPT_NOT_FOUND", "برای این سفارش پرداخت تأییدشده‌ای ثبت نشده است.");
            }

            var policy = await policies.FindByOrderAsync(tenantCode, orderId, ct);
            return Results.Content(
                BuildReceiptHtml(order, paid, policy),
                "text/html; charset=utf-8");
        });

        customer.MapPost("/orders/{orderId}/payments", async (
            string orderId,
            Guid? installmentPlanId,
            HttpRequest request,
            ClaimsPrincipal user,
            IPaymentService payments,
            CancellationToken ct) =>
        {
            if (!TryReadCaller(user, out var tenantCode, out var customerId))
            {
                return Unauthorized();
            }

            var idempotencyKey = request.Headers[IdempotencyHeader].ToString();
            var result = await payments.InitiateAsync(tenantCode, customerId, orderId, idempotencyKey, installmentPlanId, ct);
            return result.Succeeded
                ? Results.Ok(new
                {
                    data = new
                    {
                        paymentId = result.Payment!.Id,
                        orderId = result.Order!.Id,
                        status = result.Payment.Status.ToString().ToLowerInvariant(),
                        amount = result.Payment.Amount,
                        gateway = result.Payment.Gateway,
                        authority = result.Payment.Authority,
                        redirectUrl = result.RedirectUrl,
                    },
                })
                : Failure(result);
        });

        customer.MapGet("/payments/{paymentId:guid}", async (
            Guid paymentId,
            ClaimsPrincipal user,
            IPaymentService payments,
            CancellationToken ct) =>
        {
            if (!TryReadCaller(user, out var tenantCode, out var customerId))
            {
                return Unauthorized();
            }

            var payment = await payments.GetAsync(tenantCode, customerId, paymentId, ct);
            return payment is null
                ? NotFound("PAYMENT_NOT_FOUND", "پرداخت یافت نشد.")
                : Results.Ok(new { data = MapPayment(payment) });
        });

        // callback:. query string
        // (Authority/Status) body.
        app.MapPost("/api/v1/payments/callback/{gateway}", async (
            string gateway,
            HttpRequest request,
            PaymentCallbackRequest? body,
            IPaymentService payments,
            CancellationToken ct) =>
        {
            var authority = FirstNonEmpty(
                request.Query["Authority"], request.Query["authority"], body?.Authority);
            var status = FirstNonEmpty(
                request.Query["Status"], request.Query["status"], body?.Status);

            var result = await payments.HandleCallbackAsync(
                new PaymentCallbackCommand(gateway, authority, status),
                ct);

            return result.Succeeded
                ? Results.Ok(new
                {
                    data = new
                    {
                        paymentId = result.Payment!.Id,
                        orderId = result.Order!.Id,
                        status = result.Payment.Status.ToString().ToLowerInvariant(),
                        orderStatus = result.Order.Status.ToString().ToLowerInvariant(),
                        referenceId = result.Payment.ReferenceId,
                    },
                })
                : Failure(result);
        }).AllowAnonymous();

        // FR-PAY-003: on-demand reconciliation for a tenant (scheduled worker runs the same service).
        app.MapPost("/api/v1/admin/payments/reconcile", async (
            string? tenantCode,
            ITenantContext tenant,
            IPaymentReconciliationService reconciliation,
            CancellationToken ct) =>
        {
            var target = tenant.TenantCode ?? tenantCode;
            if (string.IsNullOrWhiteSpace(target))
            {
                return Results.Json(
                    new { error = new { code = "TENANT_REQUIRED", message = "کد کارگزاری الزامی است." } },
                    statusCode: StatusCodes.Status400BadRequest);
            }

            var report = await reconciliation.ReconcileAsync(target, ct);
            return Results.Ok(new
            {
                data = new
                {
                    tenantCode = target,
                    scanned = report.Scanned,
                    verified = report.Verified,
                    stillPending = report.StillPending,
                    failed = report.Failed,
                },
            });
        }).RequireAuthorization(StaffPolicies.TenantAdmin);

        return app;
    }

    public sealed record PaymentCallbackRequest(string? Authority, string? Status);

    private static string FirstNonEmpty(params string?[] values) =>
        values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v)) ?? string.Empty;

    private static IResult Failure(OrderResult result) => result.Failure switch
    {
        OrderFailure.QuoteNotFound => NotFound(result.ErrorCode, result.ErrorMessage),
        OrderFailure.QuoteExpired => Conflict(result.ErrorCode, result.ErrorMessage),
        OrderFailure.PlanLimitReached => Results.Json(
            new { error = new { code = result.ErrorCode, message = result.ErrorMessage } },
            statusCode: StatusCodes.Status429TooManyRequests),
        _ => Conflict(result.ErrorCode, result.ErrorMessage),
    };

    private static IResult Failure(PaymentInitiationResult result) => result.Failure switch
    {
        OrderFailure.OrderNotFound => NotFound(result.ErrorCode, result.ErrorMessage),
        OrderFailure.PaymentNotFound => Results.Json(
            new { error = new { code = result.ErrorCode, message = result.ErrorMessage } },
            statusCode: StatusCodes.Status400BadRequest),
        OrderFailure.PaymentAttemptLimit => Results.Json(
            new { error = new { code = result.ErrorCode, message = result.ErrorMessage } },
            statusCode: StatusCodes.Status429TooManyRequests),
        OrderFailure.GatewayUnavailable => Results.Json(
            new { error = new { code = result.ErrorCode, message = result.ErrorMessage } },
            statusCode: StatusCodes.Status503ServiceUnavailable),
        _ => Conflict(result.ErrorCode, result.ErrorMessage),
    };

    private static IResult Failure(PaymentCallbackResult result) => result.Failure switch
    {
        OrderFailure.PaymentNotFound or OrderFailure.OrderNotFound => NotFound(result.ErrorCode, result.ErrorMessage),
        OrderFailure.PaymentVerificationFailed => Results.Json(
            new { error = new { code = result.ErrorCode, message = result.ErrorMessage } },
            statusCode: StatusCodes.Status409Conflict),
        _ => Conflict(result.ErrorCode, result.ErrorMessage),
    };

    private static IResult Conflict(string? code, string? message) => Results.Json(
        new { error = new { code, message } },
        statusCode: StatusCodes.Status409Conflict);

    private static IResult NotFound(string? code, string? message) => Results.Json(
        new { error = new { code, message } },
        statusCode: StatusCodes.Status404NotFound);

    private static IResult Unauthorized() => Results.Json(
        new { error = new { code = "AUTH_UNAUTHORIZED", message = "احراز هویت نشده است." } },
        statusCode: StatusCodes.Status401Unauthorized);

    private static bool TryReadCaller(ClaimsPrincipal user, out string tenantCode, out Guid customerId)
    {
        tenantCode = user.FindFirstValue(CustomerJwtIssuer.TenantCodeClaim) ?? string.Empty;
        var idValue = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("sub");
        customerId = Guid.Empty;
        return !string.IsNullOrWhiteSpace(tenantCode) && Guid.TryParse(idValue, out customerId);
    }

    private static string BuildReceiptHtml(Order order, Payment payment, Policy? policy)
    {
        static string Encode(string? value) => System.Net.WebUtility.HtmlEncode(value ?? "-");
        static string Money(long amount) => amount.ToString("N0", System.Globalization.CultureInfo.InvariantCulture);

        var policyRow = policy is null
            ? string.Empty
            : $"<tr><td>شماره بیمه‌نامه</td><td>{Encode(policy.PolicyNumber)}</td></tr>";
        var trackingRow = policy?.TrackingCode is { Length: > 0 } tracking
            ? $"<tr><td>کد رهگیری</td><td>{Encode(tracking)}</td></tr>"
            : string.Empty;

        return $$"""
            <!doctype html>
            <html lang="fa" dir="rtl">
            <head>
              <meta charset="utf-8" />
              <title>رسید پرداخت سفارش {{Encode(order.OrderNo.ToString(System.Globalization.CultureInfo.InvariantCulture))}}</title>
              <style>
                @font-face{font-family:'Rubik';src:url('/fonts/rubik/Rubik-Light.woff2') format('woff2'),url('/fonts/rubik/Rubik-Light.woff') format('woff');font-weight:300;font-style:normal;font-display:swap}
                @font-face{font-family:'Dana';src:url('/fonts/dana/dana-extralight.woff2') format('woff2'),url('/fonts/dana/dana-extralight.woff') format('woff');font-weight:200;font-style:normal;font-display:swap}
                body{font-family:'Rubik',Arial,sans-serif;background:#f6f7fb;color:#1f2937;padding:32px}
                td:not(:first-child),.total{font-family:'Dana',Arial,sans-serif;font-weight:200}
                .card{max-width:640px;margin:auto;background:#fff;border-radius:16px;padding:32px;box-shadow:0 8px 30px rgba(0,0,0,.08)}
                h1{font-size:20px;margin:0 0 24px}
                table{width:100%;border-collapse:collapse}
                td{padding:10px 4px;border-bottom:1px dashed #e5e7eb}
                td:first-child{color:#6b7280;width:45%}
                .total{font-size:18px;font-weight:700;color:#0f766e}
                .muted{color:#6b7280;font-size:12px;margin-top:24px;line-height:1.8}
                @media print{
                  body{background:#fff;padding:0}
                  .card{box-shadow:none}
                }
              </style>
            </head>
            <body>
              <div class="card">
                <h1>رسید پرداخت بیمه‌نامه</h1>
                <table>
                  <tr><td>شماره سفارش</td><td>{{Encode(order.OrderNo.ToString(System.Globalization.CultureInfo.InvariantCulture))}}</td></tr>
                  <tr><td>شرکت بیمه</td><td>{{Encode(order.CompanyName)}}</td></tr>
                  {{policyRow}}
                  {{trackingRow}}
                  <tr><td>مبلغ پرداخت‌شده (ریال)</td><td class="total">{{Money(payment.Amount)}}</td></tr>
                  <tr><td>شماره مرجع پرداخت</td><td>{{Encode(payment.ReferenceId ?? payment.Authority)}}</td></tr>
                  <tr><td>درگاه</td><td>{{Encode(payment.Gateway)}}</td></tr>
                  <tr><td>تاریخ پرداخت</td><td>{{Encode(payment.VerifiedAt?.ToString("yyyy/MM/dd HH:mm", System.Globalization.CultureInfo.InvariantCulture))}}</td></tr>
                </table>
                <p class="muted">این رسید به‌صورت سیستمی صادر شده و برای ارائه به کارفرما یا مراجع ذی‌ربط قابل چاپ است.</p>
              </div>
            </body>
            </html>
            """;
    }

    private static object MapOrder(Order order) => new
    {
        id = order.Id,
        orderNo = order.OrderNo,
        status = order.Status.ToString().ToLowerInvariant(),
        quoteId = order.QuoteId,
        inquiryId = order.InquiryId,
        companyCode = order.CompanyCode,
        companyName = order.CompanyName,
        totalAmount = order.TotalAmount,
        additionalQuoteId = order.AdditionalQuoteId,
        additionalAmount = order.AdditionalAmount,
        additionalPolicyId = order.AdditionalPolicyId,
        createdAt = order.CreatedAt,
        paymentDeadline = order.PaymentDeadline,
        paidAt = order.PaidAt,
        paymentId = order.PaymentId,
        policyId = order.PolicyId,
        reviewReasonCode = order.ReviewReasonCode,
    };

    private static object MapOrderDetail(
        Order order,
        IReadOnlyList<Payment> payments,
        object? policy) => new
        {
            id = order.Id,
            orderNo = order.OrderNo,
            status = order.Status.ToString().ToLowerInvariant(),
            quoteId = order.QuoteId,
            inquiryId = order.InquiryId,
            companyCode = order.CompanyCode,
            companyName = order.CompanyName,
            totalAmount = order.TotalAmount,
            additionalQuoteId = order.AdditionalQuoteId,
            additionalAmount = order.AdditionalAmount,
            additionalPolicyId = order.AdditionalPolicyId,
            createdAt = order.CreatedAt,
            paymentDeadline = order.PaymentDeadline,
            paidAt = order.PaidAt,
            paymentId = order.PaymentId,
            policyId = order.PolicyId,
            reviewReasonCode = order.ReviewReasonCode,
            cancellationReason = order.CancellationReason,
            events = order.Events.Select(e => new
            {
                type = e.Type,
                from = e.From?.ToString().ToLowerInvariant(),
                to = e.To.ToString().ToLowerInvariant(),
                at = e.At,
                actorType = e.ActorType,
            }),
            payments = payments.Select(MapPayment).ToArray(),
            policy,
        };

    private static object MapPayment(Payment payment) => new
    {
        id = payment.Id,
        orderId = payment.OrderId,
        gateway = payment.Gateway,
        amount = payment.Amount,
        status = payment.Status.ToString().ToLowerInvariant(),
        authority = payment.Authority,
        referenceId = payment.ReferenceId,
        failureCode = payment.FailureCode,
        createdAt = payment.CreatedAt,
        verifiedAt = payment.VerifiedAt,
    };
}
