using InsuHub.Infrastructure.Persistence;
using InsuHub.Web.Auth;
using InsuHub.Web.Hosting;
using InsuHub.Customer.Controllers;
using Microsoft.Extensions.FileProviders;

namespace InsuHub.Customer;

public static class CustomerApplication
{
    public static async Task Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        builder.AddInsuHubPlatform();

        var app = builder.Build();
        app.ValidateInsuHubConfiguration();

        var databaseConfigured = !string.IsNullOrWhiteSpace(app.Configuration.GetConnectionString("Default"));
        var autoMigrate = app.Configuration.GetValue<bool>("Database:AutoMigrate");
        if (databaseConfigured && (app.Environment.IsDevelopment() || autoMigrate))
        {
            await app.Services.InitializeInsuHubDatabaseAsync(seedDevelopmentStaff: app.Environment.IsDevelopment());
        }

        foreach (var (name, dir) in new[] { ("InsuHub.Core", "InsuHub.Core"), ("InsuHub.Customer", "InsuHub.Customer") })
        {
            var path = Path.GetFullPath(Path.Combine(app.Environment.ContentRootPath, "..", dir, "wwwroot"));
            if (Directory.Exists(path))
            {
                app.UseStaticFiles(new StaticFileOptions { FileProvider = new PhysicalFileProvider(path) });
            }
        }

        app.UseInsuHubPlatform();
        app.MapCustomerEndpoints();
        app.MapInsuHubPlatformEndpoints();
        app.Run();
    }
}
