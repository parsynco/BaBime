using System.Net.Http.Json;

namespace InsuHub.Core.Client;

/// <summary>
/// Typed HTTP client used by module services to read/write authoritative data from Core.
/// Modules must not own data; they delegate to Core through this client.
/// </summary>
public sealed class CoreApiClient(HttpClient http)
{
    public Task<T?> GetAsync<T>(string path, CancellationToken ct = default) =>
        http.GetFromJsonAsync<T>(path, ct);

    public async Task<HttpResponseMessage> PostAsync<T>(string path, T body, CancellationToken ct = default) =>
        await http.PostAsJsonAsync(path, body, ct).ConfigureAwait(false);

    public async Task<HttpResponseMessage> PutAsync<T>(string path, T body, CancellationToken ct = default) =>
        await http.PutAsJsonAsync(path, body, ct).ConfigureAwait(false);

    public Task<HttpResponseMessage> DeleteAsync(string path, CancellationToken ct = default) =>
        http.DeleteAsync(path, ct);
}
