using KhayaMap.Application.Interfaces.Services;
using KhayaMap.Infrastructure;
using KhayaMap.Infrastructure.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace KhayaMap.Tests.Integration;

public sealed class SqlServerFixture : IAsyncLifetime
{
    private readonly string databaseName = "KhayaMap_Test_" + Guid.NewGuid().ToString("N");
    private bool migrationAttempted;
    public string ConnectionString { get; }
    public ServiceProvider Services { get; }

    public SqlServerFixture()
    {
        var connection = new SqlConnectionStringBuilder(
            Environment.GetEnvironmentVariable("KHAYAMAP_TEST_CONNECTION") ??
            "Server=lpc:.\\SQLEXPRESS;Integrated Security=true;Encrypt=false;TrustServerCertificate=false;Connect Timeout=5")
        {
            InitialCatalog = databaseName
        };
        ConnectionString = connection.ConnectionString;
        Services = CreateServices();
    }

    public ServiceProvider CreateServices(bool development = true, Dictionary<string, string?>? overrides = null)
    {
        var connection = new SqlConnectionStringBuilder(ConnectionString);
        if (!development) connection.Encrypt = SqlConnectionEncryptOption.Mandatory;
        var settings = new Dictionary<string, string?>
        {
            ["ConnectionStrings:KhayaMap"] = connection.ConnectionString,
            ["DevelopmentSeed:IncludeDemoListings"] = "true"
        };
        if (overrides is not null)
            foreach (var item in overrides) settings[item.Key] = item.Value;
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddSingleton<IHostEnvironment>(new TestEnvironment(development));
        services.AddInfrastructure(configuration, development);
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
    }

    public KhayaMapDbContext CreateContext() => new(new DbContextOptionsBuilder<KhayaMapDbContext>()
        .UseSqlServer(ConnectionString).Options);

    public async Task InitializeAsync()
    {
        migrationAttempted = true;
        try
        {
            await using var scope = Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<IDatabaseInitializer>().InitializeAsync(CancellationToken.None);
        }
        catch
        {
            await DisposeAsync();
            throw;
        }
    }

    public async Task DisposeAsync()
    {
        if (migrationAttempted)
        {
            await using var db = CreateContext();
            if (databaseName.StartsWith("KhayaMap_Test_", StringComparison.Ordinal) &&
                db.Database.GetDbConnection().Database == databaseName)
                await db.Database.EnsureDeletedAsync();
            migrationAttempted = false;
        }
        await Services.DisposeAsync();
    }

    private sealed class TestEnvironment(bool development) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = development ? Environments.Development : Environments.Production;
        public string ApplicationName { get; set; } = "KhayaMap.Tests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}

[CollectionDefinition("SqlServer")]
public sealed class SqlServerCollection : ICollectionFixture<SqlServerFixture>;
