using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Schedule.Infrastructure.Persistence.Migrations.SqlServer
{
    /// <inheritdoc />
    public partial class AddReviewStages : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "PeerReviewedByName",
                table: "TaskCards",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PeerReviewerId",
                table: "TaskCards",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReviewStage",
                table: "TaskCards",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ReviewerId",
                table: "TaskCards",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TeamReviewedByName",
                table: "TaskCards",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "TeamReviewerId",
                table: "TaskCards",
                type: "int",
                nullable: true);

            // Cards already waiting in Review were waiting for a supervisor, so they start at the supervisor review
            migrationBuilder.Sql("UPDATE TaskCards SET ReviewStage = 'Supervisor' WHERE [Column] = 'Review'");

            migrationBuilder.CreateIndex(
                name: "IX_TaskCards_ReviewerId",
                table: "TaskCards",
                column: "ReviewerId");

            migrationBuilder.AddForeignKey(
                name: "FK_TaskCards_Employees_ReviewerId",
                table: "TaskCards",
                column: "ReviewerId",
                principalTable: "Employees",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_TaskCards_Employees_ReviewerId",
                table: "TaskCards");

            migrationBuilder.DropIndex(
                name: "IX_TaskCards_ReviewerId",
                table: "TaskCards");

            migrationBuilder.DropColumn(
                name: "PeerReviewedByName",
                table: "TaskCards");

            migrationBuilder.DropColumn(
                name: "PeerReviewerId",
                table: "TaskCards");

            migrationBuilder.DropColumn(
                name: "ReviewStage",
                table: "TaskCards");

            migrationBuilder.DropColumn(
                name: "ReviewerId",
                table: "TaskCards");

            migrationBuilder.DropColumn(
                name: "TeamReviewedByName",
                table: "TaskCards");

            migrationBuilder.DropColumn(
                name: "TeamReviewerId",
                table: "TaskCards");
        }
    }
}
