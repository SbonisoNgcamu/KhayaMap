using KhayaMap.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace KhayaMap.Tests.Unit;

public sealed class ConnectionConfigurationTests
{
    [Theory]
    [InlineData("Server=lpc:.\\SQLEXPRESS;Encrypt=true;TrustServerCertificate=true", true)]
    [InlineData("Server=tcp:example.invalid;Encrypt=false;TrustServerCertificate=false", true)]
    [InlineData("Server=lpc:.\\SQLEXPRESS;Encrypt=false;TrustServerCertificate=false", false)]
    public void Certificate_bypass_and_unencrypted_network_or_production_connections_are_refused(
        string connection, bool development)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:KhayaMap"] = connection
        }).Build();
        var services = new ServiceCollection();
        Assert.Throws<InvalidOperationException>(() => services.AddInfrastructure(configuration, development));
    }
}
