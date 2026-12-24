using System.Data.Common;
using System.Globalization;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace QrManager.Infrastructure.Data;

/// <summary>
/// Tells PostgreSQL which tenant a connection works for, every time EF opens one. Row-level security then refuses other
/// tenants' rows even if a query forgets its filter. Pooled connections are reset by Npgsql when they are returned.
/// </summary>
public sealed class TenantConnectionInterceptor : DbConnectionInterceptor
{
    public const string Sql = "SELECT set_config('app.current_org_id', @org, false), set_config('app.platform_scope', @platform, false)";

    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
    {
        using var command = Create(connection, eventData);
        command?.ExecuteNonQuery();
    }

    public override async Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        await using var command = Create(connection, eventData);
        if (command is not null) await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static DbCommand? Create(DbConnection connection, ConnectionEndEventData eventData)
    {
        if (eventData.Context is not QrManagerDbContext context) return null;
        var command = connection.CreateCommand();
        command.CommandText = Sql;
        Add("org", context.CurrentOrganizationId?.ToString(CultureInfo.InvariantCulture) ?? "");
        Add("platform", context.IsPlatformScope ? "on" : "");
        return command;

        void Add(string name, string value)
        {
            var parameter = command.CreateParameter();
            parameter.ParameterName = name;
            parameter.Value = value;
            command.Parameters.Add(parameter);
        }
    }
}
