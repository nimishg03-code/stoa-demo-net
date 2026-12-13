using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace Stoa.Tests;

// Give each integration test class it's own clean temp SQLite database.
public sealed class TestApiFactory : WebApplicationFactory<Program>, IDisposable
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"stoa-test-{Guid.NewGuid():N}.db");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureAppConfiguration((_, config) => 
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Payments"] = $"Data Source = {_dbPath}"
            });
        });
    }
    public new void Dispose()
    {
        base.Dispose();
        foreach (var suffix in new[] { "", "-wal", "-shm"})
        {
            var path = _dbPath + suffix;
            if(File.Exists(path)) File.Delete(path);
        }
    }
}