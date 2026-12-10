using System.ComponentModel.DataAnnotations;

namespace MovieLibrary.Api.Features.Movies.RecordSearch;

public record RecordSearchRequest(
    [Required, StringLength(100)] string SearchTerm,
    [Range(1, int.MaxValue)] int MovieId,
    [RegularExpression(@"^/[A-Za-z0-9_\-]+\.(jpg|png)$")] string? PosterPath);