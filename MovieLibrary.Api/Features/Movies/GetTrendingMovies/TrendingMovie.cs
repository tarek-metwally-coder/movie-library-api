namespace MovieLibrary.Api.Features.Movies.GetTrendingMovies;

public record TrendingMovie(int MovieId, string SearchTerm, string? PosterUrl);