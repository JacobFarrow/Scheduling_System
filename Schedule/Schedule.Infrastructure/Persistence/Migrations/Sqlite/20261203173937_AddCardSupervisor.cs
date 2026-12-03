using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Schedule.Infrastructure.Persistence.Migrations.Sqlite
{
    /// <inheritdoc />
    public partial class AddCardSupervisor : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "SupervisorId",
                table: "TaskCards",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_TaskCards_SupervisorId",
                table: "TaskCards",
                column: "SupervisorId");

            migrationBuilder.AddForeignKey(
                name: "FK_TaskCards_Employees_SupervisorId",
                table: "TaskCards",
                column: "SupervisorId",
                principalTable: "Employees",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_TaskCards_Employees_SupervisorId",
                table: "TaskCards");

            migrationBuilder.DropIndex(
                name: "IX_TaskCards_SupervisorId",
                table: "TaskCards");

            migrationBuilder.DropColumn(
                name: "SupervisorId",
                table: "TaskCards");
        }
    }
}
