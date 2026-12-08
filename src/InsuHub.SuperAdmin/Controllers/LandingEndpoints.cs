using InsuHub.Application.Landing;
using InsuHub.Domain.Landing;
using Microsoft.AspNetCore.Mvc;

namespace InsuHub.Web.Api;

public static class LandingEndpoints
{
    public static IEndpointRouteBuilder MapLandingEndpoints(this IEndpointRouteBuilder app)
    {
        var leads = app.MapGroup("/api/v1/landing/leads").AllowAnonymous();
        leads.MapPost("/", async (
            [FromBody] CreateLandingLeadRequest request,
            ILandingLeadStore store,
            CancellationToken cancellationToken) =>
        {
            if (string.IsNullOrWhiteSpace(request.Name) || string.IsNullOrWhiteSpace(request.Email))
            {
                return Results.BadRequest(new { error = "name and email are required" });
            }

            var lead = LandingLead.Create(
                string.IsNullOrWhiteSpace(request.Type) ? "demo" : request.Type,
                request.Name,
                request.Email,
                request.Company,
                request.Phone,
                request.Message);

            await store.AddAsync(lead, cancellationToken).ConfigureAwait(false);
            return Results.Ok(new { id = lead.Id });
        });

        leads.MapGet("/", async (ILandingLeadStore store, CancellationToken cancellationToken) =>
            Results.Ok(await store.ListAsync(cancellationToken).ConfigureAwait(false)));

        var content = app.MapGroup("/api/v1/landing/content").AllowAnonymous();
        content.MapGet("/{key}", async (string key, ILandingContentStore store, CancellationToken cancellationToken) =>
        {
            var block = await store.FindAsync(key, cancellationToken).ConfigureAwait(false);
            return block is null ? Results.NotFound() : Results.Ok(block);
        });

        return app;
    }
}

public sealed record CreateLandingLeadRequest(
    string? Type,
    string Name,
    string Email,
    string? Company,
    string? Phone,
    string? Message);
