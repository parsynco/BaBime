using InsuHub.Web.Api;

namespace InsuHub.Customer.Controllers;

public static class CustomerEndpoints
{
    public static IEndpointRouteBuilder MapCustomerEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapConsentEndpoints();
        app.MapCustomerVehicleEndpoints();
        app.MapDiscountTransferEndpoints();
        app.MapInquiryEndpoints();
        app.MapGuestInquiryEndpoints();
        app.MapNotificationEndpoints();
        app.MapQuoteEndpoints();
        app.MapGuestQuoteEndpoints();
        app.MapLoginHistoryEndpoints();
        return app;
    }
}