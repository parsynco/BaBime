using InsuHub.Infrastructure.Persistence;
using InsuHub.Customer.Controllers;
using InsuHub.Issuer.Controllers;
using InsuHub.SuperAdmin.Controllers;
using InsuHub.TenantPanel.Controllers;
using InsuHub.Web.Hosting;

var builder = WebApplication.CreateBuilder(args);
builder.AddInsuHubPlatform();

var app = builder.Build();
app.ValidateInsuHubConfiguration();

var databaseConfigured =
    !string.IsNullOrWhiteSpace(app.Configuration.GetConnectionString("Default"));
var autoMigrate = app.Configuration.GetValue<bool>("Database:AutoMigrate");
if (databaseConfigured && (app.Environment.IsDevelopment() || autoMigrate))
{
    await app.Services.InitializeInsuHubDatabaseAsync(
        seedDevelopmentStaff: app.Environment.IsDevelopment());
}

app.UseInsuHubPlatform();
app.MapCustomerEndpoints();
app.MapIssuerEndpoints();
app.MapSuperAdminEndpoints();
app.MapTenantPanelEndpoints();
app.MapInsuHubPlatformEndpoints();

app.Run();

public partial class Program
{
}