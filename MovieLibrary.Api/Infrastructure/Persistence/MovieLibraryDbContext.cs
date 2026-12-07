using Microsoft.EntityFrameworkCore;

namespace MovieLibrary.Api.Infrastructure.Persistence;

public class MovieLibraryDbContext(DbContextOptions<MovieLibraryDbContext> options) : DbContext(options)
{
    public DbSet<SearchMetric> SearchMetrics => Set<SearchMetric>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<SearchMetric>()
            .HasIndex(m => m.SearchTerm)
            .IsUnique();
    }
}
