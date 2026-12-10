using Microsoft.EntityFrameworkCore;
using MovieLibrary.Api.Infrastructure.Persistence;
using Npgsql;

namespace MovieLibrary.Api.Features.Movies.RecordSearch;

public class RecordSearchHandler(MovieLibraryDbContext db)
{
    public async Task HandleAsync(RecordSearchRequest request, CancellationToken ct)
    {
        var term = request.SearchTerm.Trim().ToLowerInvariant();
        var updated = await IncrementAsync(term, ct);
        if (updated > 0) return;

        db.SearchMetrics.Add(new SearchMetric
        {
            SearchTerm = term,
            Count = 1,
            MovieId = request.MovieId,
            PosterPath = request.PosterPath,
        });

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            db.ChangeTracker.Clear();
            await IncrementAsync(term, ct);
        }
    }

    private Task<int> IncrementAsync(string term, CancellationToken ct) =>
        db.SearchMetrics
            .Where(m => m.SearchTerm == term)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.Count, m => m.Count + 1), ct);
}
