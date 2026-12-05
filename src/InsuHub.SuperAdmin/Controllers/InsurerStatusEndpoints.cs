using InsuHub.Application.Policies;
using InsuHub.Web.Auth;
using Microsoft.AspNetCore.Mvc;

namespace InsuHub.Web.Api;

public static class InsurerStatusEndpoints
{
    public static IEndpointRouteBuilder MapInsurerStatusEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/admin/insurer-status")
            .RequireAuthorization(StaffPolicies.PlatformAdmin);

        group.MapGet("/query", async (
            string insurerCode,
            string policyNumber,
            IInsurerPolicyStatusSync sync,
            CancellationToken cancellationToken) =>
        {
            var result = await sync.QueryAsync(insurerCode, policyNumber, cancellationToken).ConfigureAwait(false);
            return Results.Ok(result);
        });

        return app;
    }
}
