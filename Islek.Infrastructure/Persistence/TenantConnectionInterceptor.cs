using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Islek.Infrastructure.Persistence;

// Bağlam başına değişmez tenant; bağlantı havuzdan her alındığında tekrar ayarlanır.
internal sealed class TenantConnectionInterceptor(Guid? tenantId, Guid? userId = null) : DbConnectionInterceptor
{
    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
    {
        using var command = CreateCommand(connection);
        command.ExecuteNonQuery();
    }

    public override async Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData,
        CancellationToken cancellationToken = default)
    {
        await using var command = CreateCommand(connection);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private DbCommand CreateCommand(DbConnection connection)
    {
        var command = connection.CreateCommand();
        command.CommandText = "SELECT set_config('islek.tenant_id', @tenant, false), set_config('islek.user_id', @user, false)";
        var parameter = command.CreateParameter();
        parameter.ParameterName = "tenant";
        parameter.Value = tenantId?.ToString() ?? "";
        command.Parameters.Add(parameter);
        var userParameter = command.CreateParameter();
        userParameter.ParameterName = "user";
        userParameter.Value = userId?.ToString() ?? "";
        command.Parameters.Add(userParameter);
        return command;
    }
}
