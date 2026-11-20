using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Schedule.Infrastructure.Persistence.Migrations.Sqlite
{
    /// <inheritdoc />
    public partial class DayReportCards : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DayReportCards",
                columns: table => new
                {
                    DayReportId = table.Column<int>(type: "INTEGER", nullable: false),
                    TaskCardId = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DayReportCards", x => new { x.DayReportId, x.TaskCardId });
                    table.ForeignKey(
                        name: "FK_DayReportCards_DayReports_DayReportId",
                        column: x => x.DayReportId,
                        principalTable: "DayReports",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DayReportCards_TaskCards_TaskCardId",
                        column: x => x.TaskCardId,
                        principalTable: "TaskCards",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DayReportCards_TaskCardId",
                table: "DayReportCards",
                column: "TaskCardId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DayReportCards");
        }
    }
}
