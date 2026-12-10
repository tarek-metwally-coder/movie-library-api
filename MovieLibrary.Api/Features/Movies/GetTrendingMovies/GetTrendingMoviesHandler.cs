using Microsoft.EntityFrameworkCore;
using MovieLibrary.Api.Infrastructure.Persistence;

namespace MovieLibrary.Api.Features.Movies.GetTrendingMovies;

public class GetTrendingMoviesHandler(MovieLibraryDbContext db)
{
    public async Task<IReadOnlyList<TrendingMovie>> HandleAsync(CancellationToken ct)
    {
        var top = await db.SearchMetrics
            .AsNoTracking()
            .OrderByDescending(m => m.Count)
            .ThenBy(m => m.SearchTerm)
            .Take(5)
            .ToListAsync(ct);

        return [.. top.Select(m => new TrendingMovie(m.MovieId, m.SearchTerm, MovieMapper.ToPosterUrl(m.PosterPath)))];
    }
}
