using Microsoft.Data.SqlClient;
using Xunit;

namespace RunningLate.Tests;

// a real SQL Server database called running_late_test
public class TestDatabase : IAsyncLifetime
{
    public Database Database { get; } = new(Connection("running_late_test"));

    public async Task InitializeAsync()
    {
        await RunAsync("master", "if db_id('running_late_test') is null create database running_late_test;");

        // twice, because the scripts should be safe to run again
        for (var i = 0; i < 2; i++)
        {
            foreach (var script in new[] { "02_checks.sql", "03_decisions.sql", "04_emails.sql", "05_change.sql", "06_report.sql" })
                await RunScriptAsync(script);
        }
    }

    private static async Task RunScriptAsync(string script)
    {
        var sql = await File.ReadAllTextAsync(Path.Combine("sql", script));

        foreach (var batch in sql.ReplaceLineEndings("\n").Split("\ngo\n"))
        {
            if (batch.Trim() != "")
                await RunAsync("running_late_test", batch);
        }
    }

    public Task DisposeAsync() => Task.CompletedTask;

    // what the flow calls
    public async Task<bool> StartSendAsync(int id) => await RunAsync("exec dbo.start_send @id = @id", id) == 1;

    public async Task<bool> SaveSendAsync(int id, string result) =>
        await RunAsync($"exec dbo.save_send @id = @id, @result = '{result}'", id) == 1;

    public async Task<int> RunAsync(string sql, int id)
    {
        await using var connection = await OpenAsync("running_late_test");
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@id", id);

        return (int)(await command.ExecuteScalarAsync())!;
    }

    public async Task<int> CountAsync(string sql, int runId)
    {
        await using var connection = await OpenAsync("running_late_test");
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@run_id", runId);
        return (int)(await command.ExecuteScalarAsync())!;
    }

    private static string Connection(string name) => $"Server=localhost;Database={name};Integrated Security=True;TrustServerCertificate=True";

    private static async Task<SqlConnection> OpenAsync(string name)
    {
        var connection = new SqlConnection(Connection(name));
        await connection.OpenAsync();

        return connection;
    }

    private static async Task RunAsync(string name, string sql)
    {
        await using var connection = await OpenAsync(name);
        await using var command = new SqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}

[CollectionDefinition("database")]
public class DatabaseTests : ICollectionFixture<TestDatabase>;
