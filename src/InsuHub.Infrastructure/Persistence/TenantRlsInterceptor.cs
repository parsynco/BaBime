using System.Data;
using System.Data.Common;
using InsuHub.Application.Common;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace InsuHub.Infrastructure.Persistence;

/// <summary>
/// FR-MT-005: sets the tenant session context for SQL Server row-level security.
/// Works on any DbConnection. On SQL Server it uses sp_set_session_context.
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
        await using var command = CreateCommand(connection);
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private void Apply(DbConnection connection)
    {
        using var command = CreateCommand(connection);
        command.ExecuteNonQuery();
    }

    private DbCommand CreateCommand(DbConnection connection)
    {
        var isSqlServer = connection.GetType().Name.Contains("SqlConnection", StringComparison.Ordinal);
        var command = connection.CreateCommand();
        if (isSqlServer)
        {
            command.CommandText =
                "EXEC sp_set_session_context @key = N'app.tenant_code', @value = @tenant_code, @read_only = 0; " +
                "EXEC sp_set_session_context @key = N'app.is_platform_admin', @value = @is_platform_admin, @read_only = 0;";
        }
        else
        {
            command.CommandText = "SELECT 1";
        }
        var tenantParam = command.CreateParameter();
        tenantParam.ParameterName = "@tenant_code";
        tenantParam.Value = (object?)tenantContext.TenantCode ?? DBNull.Value;
        command.Parameters.Add(tenantParam);
        var adminParam = command.CreateParameter();
        adminParam.ParameterName = "@is_platform_admin";
        adminParam.Value = tenantContext.IsPlatformAdmin ? "true" : "false";
        command.Parameters.Add(adminParam);
        // SqlClient is referenced through EF SqlServer; keep a type reference so the compiler keeps the assembly.
        _ = typeof(SqlConnection);
        return command;
    }
}
