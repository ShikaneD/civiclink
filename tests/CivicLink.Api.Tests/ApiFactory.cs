using CivicLink.Infrastructure;
using CivicLink.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace CivicLink.Api.Tests;

/// <summary>Runs the real API pipeline against a throwaway LocalDB database built from the real migrations.</summary>
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    public string ConnectionString { get; } = DbDefaults.LocalDb($"CivicLink_ApiTest_{Guid.NewGuid():N}");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Default", ConnectionString);
        builder.UseSetting("Jwt:SigningKey", "test-only-signing-key-0123456789-abcdefghij");
        builder.UseSetting("RateLimiting:AuthPermitPerMinute", "100000");
    }

    protected override IHost CreateHost(IHostBuilder builder)
    {
        var host = base.CreateHost(builder);
        using var scope = host.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<CivicLinkDbContext>().Database.Migrate();
        return host;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (!disposing) return;
        SqlConnection.ClearAllPools();
        var options = new DbContextOptionsBuilder<CivicLinkDbContext>()
            .UseSqlServer(ConnectionString, o => o.UseNetTopologySuite()).Options;
        using var db = new CivicLinkDbContext(options);
        db.Database.EnsureDeleted();
    }
}
