using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace QuickApp.Core.Infrastructure
{
    public class TestDatabaseSeeder(ApplicationDbContext dbContext, ILogger<TestDatabaseSeeder> logger) : IDatabaseSeeder
    {
        public async Task SeedAsync()
        {
            logger.LogInformation("Test environment detected: ensuring database schema exists and skipping demo data seeding.");

            for (var attempt = 1; attempt <= 10; attempt++)
            {
                try
                {
                    await dbContext.Database.EnsureCreatedAsync();
                    return;
                }
                catch (Exception ex) when (attempt < 10)
                {
                    logger.LogWarning(ex, "EnsureCreatedAsync attempt {Attempt} failed; retrying...", attempt);
                    await Task.Delay(TimeSpan.FromSeconds(1));
                }
            }
        }
    }
}
