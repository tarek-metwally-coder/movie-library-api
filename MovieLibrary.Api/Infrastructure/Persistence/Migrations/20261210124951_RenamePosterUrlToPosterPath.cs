using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MovieLibrary.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RenamePosterUrlToPosterPath : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "PosterUrl",
                table: "SearchMetrics",
                newName: "PosterPath");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "PosterPath",
                table: "SearchMetrics",
                newName: "PosterUrl");
        }
    }
}
