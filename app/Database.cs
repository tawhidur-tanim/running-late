using System.Data;
using Microsoft.Data.SqlClient;

namespace RunningLate;

public class Database(string connectionString)
{
    // a live restart gets the same run back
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
                insert into dbo.run
                    (label, journey_date, journey, needed_at_utc)
                values
                    (@label, @day, @journey, @needed);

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

    // the newest one, because a morning can be replayed many times
    public async Task<int?> FindRunAsync(string label, Journey journey, DateOnly day)
    {
        const string sql = """
            select max(run_id)
            from dbo.run
            where label = @label and journey = @journey and journey_date = @day;
            """;

        await using var connection = await OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        Add(command, "@label", SqlDbType.VarChar, label, 20);
        Add(command, "@journey", SqlDbType.VarChar, journey.Key, 200);
        Add(command, "@day", SqlDbType.Date, day.ToDateTime(TimeOnly.MinValue));

        return await command.ExecuteScalarAsync() as int?;
    }

    // gives null if this minute is already saved
    public async Task<int?> SaveCheckAsync(int runId, Check check)
    {
        await using var connection = await OpenAsync();
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync();

        await using var command = new SqlCommand("""
            insert into dbo.journey_check
                (run_id, checked_at_utc, outcome, train_id, on_board, board_at_utc,
                 change_at_utc, second_train_id, second_board_at_utc,
                 arrive_at_utc, late_minutes, line_status, note)
            output inserted.check_id
            values
                (@run_id, @at, @outcome, @train, @on_board, @board,
                 @change, @second_train, @second_board,
                 @arrive, @late, @status, @note);
            """, connection, transaction);
        Add(command, "@run_id", SqlDbType.Int, runId);
        Add(command, "@at", SqlDbType.DateTime2, check.At);
        Add(command, "@outcome", SqlDbType.VarChar, ToText(check.Outcome), 10);
        Add(command, "@train", SqlDbType.VarChar, check.TrainId, 50);
        Add(command, "@on_board", SqlDbType.Bit, check.OnBoard);
        Add(command, "@board", SqlDbType.DateTime2, check.BoardAt);
        Add(command, "@change", SqlDbType.DateTime2, check.ChangeAt);
        Add(command, "@second_train", SqlDbType.VarChar, check.SecondTrainId, 50);
        Add(command, "@second_board", SqlDbType.DateTime2, check.SecondBoardAt);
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
                """
                insert into dbo.other_route (check_id, route_no, route, arrive_at_utc)
                values (@check_id, @no, @route, @arrive);
                """,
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

    // the newest check that found my train
    public async Task<Check?> LastSeenAsync(int runId)
    {
        const string sql = """
            select top (1)
                checked_at_utc, outcome, train_id, on_board, board_at_utc, arrive_at_utc,
                change_at_utc, second_train_id, second_board_at_utc
            from dbo.journey_check
            where run_id = @run_id and train_id is not null
            order by checked_at_utc desc;
            """;

        await using var connection = await OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        Add(command, "@run_id", SqlDbType.Int, runId);

        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync())
            return null;

        return new Check(Utc(reader, 0), FromText(reader.GetString(1)))
        {
            TrainId = reader.GetString(2),
            OnBoard = reader.GetBoolean(3),
            BoardAt = Utc(reader, 4),
            ArriveAt = reader.IsDBNull(5) ? null : Utc(reader, 5),
            ChangeAt = reader.IsDBNull(6) ? null : Utc(reader, 6),
            SecondTrainId = reader.IsDBNull(7) ? null : reader.GetString(7),
            SecondBoardAt = reader.IsDBNull(8) ? null : Utc(reader, 8)
        };
    }

    public async Task<List<Check>> RecentChecksAsync(int runId, int count)
    {
        await using var connection = await OpenAsync();
        await using var command = new SqlCommand("""
            select c.checked_at_utc, c.outcome, c.arrive_at_utc, c.late_minutes, r.route, r.arrive_at_utc,
                c.board_at_utc, c.line_status, c.note
            from (select top (@count) * from dbo.journey_check where run_id = @run_id order by checked_at_utc desc) c
            left join dbo.other_route r on r.check_id = c.check_id
            order by c.checked_at_utc desc, r.route_no;
            """, connection);
        Add(command, "@run_id", SqlDbType.Int, runId);
        Add(command, "@count", SqlDbType.Int, count);

        await using var reader = await command.ExecuteReaderAsync();

        var checks = new List<Check>();
        while (await reader.ReadAsync())
        {
            var at = Utc(reader, 0);
            if (checks.Count == 0 || checks[^1].At != at)
                checks.Add(new Check(at, FromText(reader.GetString(1)))
                {
                    ArriveAt = reader.IsDBNull(2) ? null : Utc(reader, 2),
                    LateMinutes = reader.IsDBNull(3) ? null : reader.GetInt32(3),
                    BoardAt = reader.IsDBNull(6) ? null : Utc(reader, 6),
                    LineStatus = reader.IsDBNull(7) ? null : reader.GetString(7),
                    Note = reader.IsDBNull(8) ? null : reader.GetString(8)
                });

            if (!reader.IsDBNull(4))
                checks[^1].OtherRoutes.Add(new OtherRoute(reader.GetString(4), Utc(reader, 5)));
        }

        return checks;
    }

    public async Task<LastDecision?> LastDecisionAsync(int runId)
    {
        // the same rule as dbo.start_send: one email, one update, and stop if one didn't go
        const string sql = """
            select top (1)
                d.decision_id, d.decision_no, d.best_arrive_at_utc, d.best_route, d.advice, d.message,
                case when d.send_started_at_utc is not null then isnull(d.send_result, 'started') end,
                emails.started,
                emails.sent
            from dbo.decision d
            cross join
            (
                select
                    count(send_started_at_utc) as started,
                    count(case when send_result = 'send pressed' then 1 end) as sent
                from dbo.decision
                where run_id = @run_id
            ) emails
            where d.run_id = @run_id
            order by d.decision_no desc;
            """;

        await using var connection = await OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        Add(command, "@run_id", SqlDbType.Int, runId);

        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync())
            return null;

        var email = reader.IsDBNull(6) ? null : reader.GetString(6);
        var started = reader.GetInt32(7);
        var sent = reader.GetInt32(8);

        return new LastDecision(reader.GetInt32(1), Utc(reader, 2), reader.GetString(3), ToldWork: sent > 0)
        {
            Id = reader.GetInt32(0),
            Advice = reader.GetString(4),
            Message = reader.IsDBNull(5) ? null : reader.GetString(5),
            Email = email,
            CanSend = email is null && started == sent && started < 2
        };
    }

    // dbo.start_send only accepts a message that was right in the last two minutes
    public async Task SaveStillTrueAsync(int decisionId, bool stillTrue)
    {
        const string sql = """
            update dbo.decision
            set true_at_utc = case when @still_true = 1 then sysutcdatetime() end
            where decision_id = @id;
            """;

        await using var connection = await OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        Add(command, "@id", SqlDbType.Int, decisionId);
        Add(command, "@still_true", SqlDbType.Bit, stillTrue);

        await command.ExecuteNonQueryAsync();
    }

    // does nothing if another copy of the program has already saved this one
    public async Task SaveDecisionAsync(int runId, int number, int checkId, Decision decision)
    {
        await using var connection = await OpenAsync();
        await using var command = new SqlCommand("""
            insert into dbo.decision
                (run_id, decision_no, check_id, usual_arrive_at_utc, best_arrive_at_utc, best_route, advice, message)
            values
                (@run_id, @no, @check_id, @usual, @best, @route, @advice, @message);
            """, connection);
        Add(command, "@run_id", SqlDbType.Int, runId);
        Add(command, "@no", SqlDbType.Int, number);
        Add(command, "@check_id", SqlDbType.Int, checkId);
        Add(command, "@usual", SqlDbType.DateTime2, decision.UsualArriveAt);
        Add(command, "@best", SqlDbType.DateTime2, decision.BestArriveAt);
        Add(command, "@route", SqlDbType.VarChar, decision.BestRoute, 200);
        Add(command, "@advice", SqlDbType.VarChar, decision.Advice, 500);
        Add(command, "@message", SqlDbType.NVarChar, decision.Message, 1000);

        try
        {
            await command.ExecuteNonQueryAsync();
        }
        catch (SqlException ex) when (IsDuplicate(ex))
        {
        }
    }

    public async Task<DateTime?> FirstArrivalAsync(int runId)
    {
        await using var connection = await OpenAsync();
        await using var command = new SqlCommand("""
            select top (1) arrive_at_utc from dbo.journey_check
            where run_id = @run_id and outcome = 'known'
            order by checked_at_utc;
            """, connection);
        Add(command, "@run_id", SqlDbType.Int, runId);

        var time = await command.ExecuteScalarAsync() as DateTime?;
        if (time is null)
            return null;

        return DateTime.SpecifyKind(time.Value, DateTimeKind.Utc);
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

    private static Outcome FromText(string text)
    {
        if (text == "no trains")
            return Outcome.NoTrains;

        return Enum.Parse<Outcome>(text, true);
    }

    private static string ToText(Outcome outcome)
    {
        if (outcome == Outcome.NoTrains)
            return "no trains";

        return outcome.ToString().ToLowerInvariant();
    }
}
