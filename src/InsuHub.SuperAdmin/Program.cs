using InsuHub.Infrastructure.Persistence;
using InsuHub.Web.Auth;
using InsuHub.Web.Hosting;
using InsuHub.SuperAdmin.Controllers;
using Microsoft.Extensions.FileProviders;

namespace InsuHub.SuperAdmin;

public static class SuperAdminApplication
{
    public static async Task Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        builder.AddInsuHubPlatform();
        builder.Services.Configure<Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationOptions>(
            Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationDefaults.AuthenticationScheme,
            options => options.Cookie.Name = "insuhub.superadmin.auth");

        var app = builder.Build();
        app.ValidateInsuHubConfiguration();

        var databaseConfigured = !string.IsNullOrWhiteSpace(app.Configuration.GetConnectionString("Default"));
        var autoMigrate = app.Configuration.GetValue<bool>("Database:AutoMigrate");
        if (databaseConfigured && (app.Environment.IsDevelopment() || autoMigrate))
        {
            await app.Services.InitializeInsuHubDatabaseAsync(seedDevelopmentStaff: app.Environment.IsDevelopment());
        }

        foreach (var dir in new[] { "InsuHub.Core", "InsuHub.SuperAdmin" })
        {
            var path = Path.GetFullPath(Path.Combine(app.Environment.ContentRootPath, "..", dir, "wwwroot"));
            if (Directory.Exists(path))
            {
                app.UseStaticFiles(new StaticFileOptions { FileProvider = new PhysicalFileProvider(path) });
            }
        }

        app.UseInsuHubPlatform();
        app.MapSuperAdminEndpoints();
        app.MapInsuHubPlatformEndpoints();
        app.MapGet("/", () => Results.Redirect("/Admin"));
        app.Run();
    }
}
