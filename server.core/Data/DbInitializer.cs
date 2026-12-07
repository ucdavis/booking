using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Server.Core.Data;

public interface IDbInitializer
{
    Task InitializeAsync(bool includeSampleData, CancellationToken cancellationToken = default);
}

public class DbInitializer : IDbInitializer
{
    private readonly AppDbContext _db;
    private readonly ILogger<DbInitializer> _logger;
    private readonly IHostEnvironment _environment;

    public DbInitializer(AppDbContext db, ILogger<DbInitializer> logger, IHostEnvironment environment)
    {
        _db = db;
        _logger = logger;
        _environment = environment;
    }

    public async Task InitializeAsync(bool includeSampleData, CancellationToken cancellationToken = default)
    {
        _logger.LogInformation("Applying database migrations...");
        await _db.Database.MigrateAsync(cancellationToken);
        _logger.LogInformation("Migrations applied.");

        await SeedDevelopmentAsync(includeSampleData, cancellationToken);
    }

    private async Task SeedDevelopmentAsync(bool includeSampleData, CancellationToken ct)
    {
        if (!includeSampleData)
        {
            return;
        }

        if (!_environment.IsDevelopment() && !_environment.IsEnvironment("Test"))
        {
            _logger.LogWarning("Sample-data seeding is disabled in {Environment}; only Development and Test allow it.",
                _environment.EnvironmentName);
            return;
        }

        await new BookingSeedData(_db).SeedAsync(ct);
        _logger.LogInformation("Development booking fixtures are ready.");
    }
}
