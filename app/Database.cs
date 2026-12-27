using System.Data;
using Microsoft.Data.SqlClient;

namespace RunningLate;

public class Database(string connectionString)
{
    // a live restart gets the same run back, and a replay gets a new one.
    // the lock is so two copies can't both create today's run
    public async Task<int> StartRunAsync(string label, Journey journey, DateOnly day)
    {
        const string sql = """
            set xact_abort on;
            begin transaction;
            declare @run_id int;
            if @label = 'LIVE'
                select @run_id = run_id from dbo.run with (updlock, holdlock)
                where label = 'LIVE' and journey_date = @day and journey = @journey;
            if @run_id is null
            begin
                insert into dbo.run (label, journey_date, journey, needed_at_utc) values (@label, @day, @journey, @needed);
                set @run_id = scope_identity();
            end;
            commit;
            select @run_id;
            """;
        await using var connection = await OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        Add(command, "@label", SqlDbType.VarChar, label, 20);
        Add(command, "@day", SqlDbType.Date, day.ToDateTime(TimeOnly.MinValue));
        Add(command, "@journey", SqlDbType.VarChar, journey.Key, 200);
        Add(command, "@needed", SqlDbType.DateTime2, journey.NeededAtWorkUtc(day));
        return (int)(await command.ExecuteScalarAsync())!;
    }

    // the check and its other routes are saved together. gives null if this minute is already saved
    public async Task<int?> SaveCheckAsync(int runId, CheckResult check)
    {
        await using var connection = await OpenAsync();
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync();

        await using var command = new SqlCommand("""
            insert into dbo.journey_check
                (run_id, checked_at_utc, outcome, train_id, on_board, board_at_utc, arrive_at_utc, late_minutes, line_status, note)
            output inserted.check_id
            values (@run_id, @at, @outcome, @train, @on_board, @board, @arrive, @late, @status, @note);
            """, connection, transaction);
        Add(command, "@run_id", SqlDbType.Int, runId);
        Add(command, "@at", SqlDbType.DateTime2, check.At);
        Add(command, "@outcome", SqlDbType.VarChar, ToText(check.Outcome), 10);
        Add(command, "@train", SqlDbType.VarChar, check.TrainId, 50);
        Add(command, "@on_board", SqlDbType.Bit, check.OnBoard);
        Add(command, "@board", SqlDbType.DateTime2, check.BoardAt);
        Add(command, "@arrive", SqlDbType.DateTime2, check.ArriveAt);
        Add(command, "@late", SqlDbType.Int, check.LateMinutes);
        Add(command, "@status", SqlDbType.VarChar, check.LineStatus, 100);
        Add(command, "@note", SqlDbType.VarChar, check.Note, 400);

        int checkId;
        try
        {
            checkId = (int)(await command.ExecuteScalarAsync())!;
        }
        catch (SqlException ex) when (IsDuplicate(ex))
        {
            return null;
        }

        for (var i = 0; i < check.OtherRoutes.Count; i++)
        {
            await using var route = new SqlCommand(
                "insert into dbo.other_route (check_id, route_no, route, arrive_at_utc) values (@check_id, @no, @route, @arrive);",
                connection, transaction);
            Add(route, "@check_id", SqlDbType.Int, checkId);
            Add(route, "@no", SqlDbType.Int, i + 1);
            Add(route, "@route", SqlDbType.VarChar, check.OtherRoutes[i].Name, 200);
            Add(route, "@arrive", SqlDbType.DateTime2, check.OtherRoutes[i].ArriveAtUtc);
            await route.ExecuteNonQueryAsync();
        }

        await transaction.CommitAsync();
        return checkId;
    }

    // the last check that knew which train I am getting
    public async Task<CheckResult?> LastKnownAsync(int runId)
    {
        await using var connection = await OpenAsync();
        await using var command = new SqlCommand("""
            select top (1) checked_at_utc, train_id, on_board, board_at_utc, arrive_at_utc
            from dbo.journey_check
            where run_id = @run_id and outcome = 'known'
            order by checked_at_utc desc;
            """, connection);
        Add(command, "@run_id", SqlDbType.Int, runId);
        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync())
            return null;
        return new CheckResult(Utc(reader, 0), Outcome.Known)
        {
            TrainId = reader.GetString(1),
            OnBoard = reader.GetBoolean(2),
            BoardAt = Utc(reader, 3),
            ArriveAt = Utc(reader, 4)
        };
    }

    private async Task<SqlConnection> OpenAsync()
    {
        var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        return connection;
    }

    // text is cut to the column size so a long TfL answer can't fail the save
    private static void Add(SqlCommand command, string name, SqlDbType type, object? value, int size = 0)
    {
        if (value is string text && text.Length > size)
            value = text[..size];
        var parameter = command.Parameters.Add(name, type);
        if (size > 0)
            parameter.Size = size;
        if (type == SqlDbType.DateTime2)
            parameter.Scale = 0;
        parameter.Value = value ?? DBNull.Value;
    }

    private static bool IsDuplicate(SqlException ex) => ex.Number is 2601 or 2627;

    private static DateTime Utc(SqlDataReader reader, int column) =>
        DateTime.SpecifyKind(reader.GetDateTime(column), DateTimeKind.Utc);

    private static string ToText(Outcome outcome) => outcome == Outcome.NoTrains ? "no trains" : outcome.ToString().ToLowerInvariant();
}
