using System.Data;
using Microsoft.Data.SqlClient;
using Recommendations.Dal.Interfaces;

namespace Recommendations.Dal.Repositories;

/// <summary>
/// Запис EventId виконується в тій самій транзакції Unit of Work, що й бізнес-зміна: або застосовано все й подію позначено
/// обробленою, або нічого. PRIMARY KEY (EventId) і HOLDLOCK захищають від гонки двох екземплярів сервісу.
/// </summary>
public sealed class ProcessedEventRepository : RepositoryBase, IProcessedEventRepository
{
    public ProcessedEventRepository(SqlConnection connection, Func<SqlTransaction?> currentTransaction)
        : base(connection, currentTransaction) { }

    public Task<bool> TryAddAsync(Guid eventId, string eventType, CancellationToken ct = default) =>
        GuardAsync<bool>(async () =>
        {
            const string sql = @"
                INSERT INTO dbo.ProcessedEvents (EventId, EventType)
                SELECT @EventId, @EventType
                WHERE NOT EXISTS (SELECT 1 FROM dbo.ProcessedEvents WITH (UPDLOCK, HOLDLOCK) WHERE EventId = @EventId);";
            await EnsureOpenAsync(ct);
            await using var command = new SqlCommand(sql, Connection, Transaction);
            command.Parameters.Add("@EventId", SqlDbType.UniqueIdentifier).Value = eventId;
            command.Parameters.Add("@EventType", SqlDbType.NVarChar, 100).Value = eventType;
            try
            {
                return await command.ExecuteNonQueryAsync(ct) > 0;
            }
            catch (SqlException ex) when (ex.Number is 2627 or 2601)
            {
                return false;   // порушення PRIMARY KEY: уже оброблено
            }
        });
}
