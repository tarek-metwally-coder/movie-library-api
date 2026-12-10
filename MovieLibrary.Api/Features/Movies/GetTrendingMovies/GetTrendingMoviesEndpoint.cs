namespace MovieLibrary.Api.Features.Movies.GetTrendingMovies;

public static class GetTrendingMoviesEndpoint
{
    public static IEndpointRouteBuilder MapGetTrendingMovies(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/movies/trending", async (GetTrendingMoviesHandler handler, CancellationToken ct) =>
            TypedResults.Ok(await handler.HandleAsync(ct)));
        return app;
    }
}
