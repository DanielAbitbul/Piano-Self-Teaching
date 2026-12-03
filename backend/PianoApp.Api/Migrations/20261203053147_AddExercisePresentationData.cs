using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PianoApp.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddExercisePresentationData : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "PresentationData",
                table: "Exercises",
                type: "jsonb",
                nullable: false,
                defaultValue: "{}");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PresentationData",
                table: "Exercises");
        }
    }
}
