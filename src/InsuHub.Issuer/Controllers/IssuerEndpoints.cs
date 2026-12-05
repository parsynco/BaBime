using InsuHub.Web.Api;

namespace InsuHub.Issuer.Controllers;

public static class IssuerEndpoints
{
    public static IEndpointRouteBuilder MapIssuerEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapDiscountTransferReviewEndpoints();
        app.MapExpertEndpoints();
        return app;
    }
}