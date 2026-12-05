using System.Data.Common;
using InsuHub.Application.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;

namespace InsuHub.Infrastructure.Persistence;

/// <summary>
/// FR-MT-005: <c>app.tenant_code</c> <c>app.is_platform_admin</c>
/// session. Npgsql (SQLite).
/// </summary>
public sealed class TenantRlsInterceptor(ITenantContext tenantContext) : DbConnectionInterceptor
{
    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        Apply(connection);
    }

    public override async Task ConnectionOpenedAsync(
        DbConnection connection,
        ConnectionEndEventData eventData,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        if (connection is not NpgsqlConnection npgsql)
        {
            return;
        }

        await using var command = npgsql.CreateCommand();
        Configure(command);
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private void Apply(DbConnection connection)
    {
        if (connection is not NpgsqlConnection npgsql)
        {
            return;
        }

        using var command = npgsql.CreateCommand();
        Configure(command);
        command.ExecuteNonQuery();
    }

    private void Configure(NpgsqlCommand command)
    {
        command.CommandText =
            "SELECT set_config('app.tenant_code', @tenant_code, false), "
            + "set_config('app.is_platform_admin', @is_platform_admin, false)";

        command.Parameters.AddWithValue(
            "tenant_code",
            tenantContext.TenantCode ?? string.Empty);
        command.Parameters.AddWithValue(
            "is_platform_admin",
            tenantContext.IsPlatformAdmin ? "true" : "false");
    }
}
