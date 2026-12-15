using InsuHub.Web.Api;

namespace InsuHub.SuperAdmin.Controllers;

public static class SuperAdminEndpoints
{
    public static IEndpointRouteBuilder MapSuperAdminEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapApiKeyEndpoints();
        app.MapFarazSmsEndpoints();
        app.MapInsurerStatusEndpoints();
        app.MapLandingEndpoints();
        app.MapMaintenanceEndpoints();
        app.MapNotificationTemplateEndpoints();
        app.MapPreservationCertificateEndpoints();
        app.MapRejectionReasonEndpoints();
        app.MapSettlementEndpoints();
        app.MapStaffAuthEndpoints();
        return app;
    }
}