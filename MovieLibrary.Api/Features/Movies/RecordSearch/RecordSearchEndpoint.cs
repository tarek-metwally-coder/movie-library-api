namespace MovieLibrary.Api.Features.Movies.RecordSearch;

public static class RecordSearchEndpoint
{
    public static IEndpointRouteBuilder MapRecordSearch(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/movies/searches", async (RecordSearchRequest request, RecordSearchHandler handler, CancellationToken ct) =>
        {
            await handler.HandleAsync(request, ct);
            return TypedResults.NoContent();
        })
       .ProducesValidationProblem();

        return app;
    }
}
