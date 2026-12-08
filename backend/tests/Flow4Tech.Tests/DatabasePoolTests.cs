using Flow4Tech.Infrastructure.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Flow4Tech.Tests;

/// <summary>F4-0215: the application pool stays below the connection slots the application role has. No database: the data source opens nothing until used.</summary>
public sealed class DatabasePoolTests
{
    private const string Connection = "Host=db;Username=u;Password=p;Database=d";

    [Theory]
    [InlineData(Connection, null, 40)]
    [InlineData(Connection, "", 40)]
    [InlineData(Connection, "25", 25)]
    [InlineData(Connection + ";Maximum Pool Size=70", null, 70)]
    [InlineData(Connection + ";maximum pool size=70", "25", 70)]
    [InlineData(Connection + ";MaxPoolSize=70", "25", 70)]
    public void The_pool_is_capped_unless_the_connection_says_otherwise(string connection, string? configured, int expected) =>
        Assert.Equal(expected, new NpgsqlConnectionStringBuilder(DatabasePool.Cap(connection, configured)).MaxPoolSize);

    [Fact]
    public void A_pool_size_in_database_url_wins_over_the_variable()
    {
        var connection = DatabaseUrl.Normalize("postgres://u:p@host:5432/db?sslmode=require&maxpoolsize=12");

        Assert.Equal(12, new NpgsqlConnectionStringBuilder(DatabasePool.Cap(connection, "25")).MaxPoolSize);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-3")]
    [InlineData("many")]
    public void A_variable_that_is_not_a_positive_number_is_refused(string configured) =>
        Assert.Contains("Flow4Tech__Banco__PoolMaximo", Assert.Throws<InvalidOperationException>(() => DatabasePool.Cap(Connection, configured)).Message, StringComparison.Ordinal);

    [Theory]
    [InlineData(null, 40)]
    [InlineData("17", 17)]
    public async Task The_host_builds_its_data_source_with_the_cap(string? configured, int expected)
    {
        await using var root = new WebApplicationFactory<Program>();
        await using var api = root.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = Connection,
                ["Flow4Tech:Banco:PoolMaximo"] = configured,
            }));
        });

        var source = api.Services.GetRequiredService<NpgsqlDataSource>();

        Assert.Equal(expected, new NpgsqlConnectionStringBuilder(source.ConnectionString).MaxPoolSize);
    }
}
