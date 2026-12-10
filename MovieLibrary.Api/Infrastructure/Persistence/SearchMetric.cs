namespace MovieLibrary.Api.Infrastructure.Persistence;

public class SearchMetric
{
    public int Id { get; set; }
    public required string SearchTerm { get; set; }
    public int Count { get; set; }
    public int MovieId { get; set; }
    public string? PosterPath { get; set; }
}
