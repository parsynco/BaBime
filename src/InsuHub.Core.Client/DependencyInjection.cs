using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace InsuHub.Core.Client;

public static class DependencyInjection
{
    /// <summary>Registers the Core API client. Module hosts use this to consume Core (the single source of truth).</summary>
    public static IServiceCollection AddCoreApiClient(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<CoreApiOptions>(configuration.GetSection(CoreApiOptions.SectionName));
        services.AddHttpClient<CoreApiClient>((sp, http) =>
        {
            var options = sp.GetRequiredService<IOptions<CoreApiOptions>>().Value;
            http.BaseAddress = new Uri(options.BaseUrl.TrimEnd('/') + "/");
            if (!string.IsNullOrWhiteSpace(options.ApiKey))
                http.DefaultRequestHeaders.Add("X-Core-Key", options.ApiKey);
        });
        return services;
    }
}
