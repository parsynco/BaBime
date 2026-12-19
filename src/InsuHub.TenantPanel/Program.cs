using InsuHub.Infrastructure.Persistence;
using InsuHub.Infrastructure.Tenancy;
using InsuHub.Web.Api;
using InsuHub.Web.Auth;
using InsuHub.Web.Hosting;
using InsuHub.TenantPanel.Controllers;
using Microsoft.Extensions.FileProviders;

namespace InsuHub.TenantPanel;

public static class TenantPanelApplication
{
    public static async Task Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        builder.AddInsuHubPlatform();
        builder.Services.AddHostedService<InsuHub.Infrastructure.Orders.PaymentLinkExpiryService>();
        builder.Services.Configure<Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationOptions>(
            Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationDefaults.AuthenticationScheme,
            options => options.Cookie.Name = "insuhub.tenant.auth");

        var app = builder.Build();
        app.ValidateInsuHubConfiguration();

        var databaseConfigured = !string.IsNullOrWhiteSpace(app.Configuration.GetConnectionString("Default"));
        var autoMigrate = app.Configuration.GetValue<bool>("Database:AutoMigrate");
        if (databaseConfigured && (app.Environment.IsDevelopment() || autoMigrate))
        {
            await app.Services.InitializeInsuHubDatabaseAsync(seedDevelopmentStaff: app.Environment.IsDevelopment());
        }

        await app.Services.SeedStandaloneTenantAsync();

        foreach (var dir in new[] { "InsuHub.Core", "InsuHub.SuperAdmin", "InsuHub.TenantPanel" })
        {
            var path = Path.GetFullPath(Path.Combine(app.Environment.ContentRootPath, "..", dir, "wwwroot"));
            if (Directory.Exists(path))
            {
                app.UseStaticFiles(new StaticFileOptions { FileProvider = new PhysicalFileProvider(path) });
            }
        }

        app.UseInsuHubPlatform();
        app.MapTenantPanelEndpoints();
        app.MapAccountantQueueEndpoints();
        app.MapFlowEndpoints();
        app.MapOrderCommentEndpoints();
        app.MapTenantManagementEndpoints();
        app.MapInsuHubPlatformEndpoints();
        app.MapGet("/", () => Results.Redirect("/tenant"));
        app.Run();
    }
}
