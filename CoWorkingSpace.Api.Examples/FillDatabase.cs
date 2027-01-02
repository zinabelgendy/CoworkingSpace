using CoWorkingSpace.Api.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace CoWorkingSpace.Api.Examples;

/// <summary>
/// Makes the database of the visitor app's example workspaces on this PC. It
/// can run every day: it only adds what is missing. Started by run.ps1.
/// </summary>
static class FillDatabase
{
    /// <summary>The only database it ever writes to.</summary>
    const string Database = "FlatseatExamples";

    static async Task Main()
    {
        var connection = OnThisPc(Environment.GetEnvironmentVariable("ConnectionStrings__Default"));
        await WaitForServerAsync(connection);

        await using var db = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(connection.ConnectionString).Options);
        await db.Database.MigrateAsync();

        var examples = new ExampleWorkspaces(db, DateTimeOffset.UtcNow);
        await examples.AddPlacesAsync();
        Console.WriteLine($"Ready: {ExampleWorkspaces.All.Count} example workspaces, {await examples.AddBookingsAsync()} new bookings.");
    }

    /// <summary>Refuses every database but the example one on this PC.</summary>
    static SqlConnectionStringBuilder OnThisPc(string? text)
    {
        var connection = new SqlConnectionStringBuilder(text);
        var server = connection.DataSource.Split(',', '\\')[0].Trim();
        if (server is not ("127.0.0.1" or "localhost") || connection.InitialCatalog != Database)
            throw new InvalidOperationException($"The examples only go to the database {Database} on this PC. Start them with run.ps1.");
        return connection;
    }

    /// <summary>A SQL Server that was just started needs some seconds.</summary>
    static async Task WaitForServerAsync(SqlConnectionStringBuilder connection)
    {
        var any = new SqlConnectionStringBuilder(connection.ConnectionString) { InitialCatalog = "master", ConnectTimeout = 3 };
        for (var tries = 1; ; tries++)
            try
            {
                await using var open = new SqlConnection(any.ConnectionString);
                await open.OpenAsync();
                return;
            }
            catch (SqlException) when (tries < 30) { await Task.Delay(TimeSpan.FromSeconds(2)); }
    }
}
