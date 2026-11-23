using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Schedule.Infrastructure.Persistence.Migrations.Sqlite
{
    /// <inheritdoc />
    public partial class AddSpiritualThoughts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "SpiritualThoughts",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    GroupId = table.Column<int>(type: "INTEGER", nullable: false),
                    WeekStart = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    Thought = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: false),
                    Invitation = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                    GivenById = table.Column<int>(type: "INTEGER", nullable: true),
                    CreatedOn = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                    LastUpdatedOn = table.Column<DateTimeOffset>(type: "TEXT", nullable: true),
                    CreatedById = table.Column<string>(type: "TEXT", nullable: true),
                    CreatedByName = table.Column<string>(type: "TEXT", nullable: true),
                    LastUpdatedById = table.Column<string>(type: "TEXT", nullable: true),
                    LastUpdatedByName = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SpiritualThoughts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SpiritualThoughts_Employees_GivenById",
                        column: x => x.GivenById,
                        principalTable: "Employees",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_SpiritualThoughts_Groups_GroupId",
                        column: x => x.GroupId,
                        principalTable: "Groups",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ThoughtResponses",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    SpiritualThoughtId = table.Column<int>(type: "INTEGER", nullable: false),
                    EmployeeId = table.Column<int>(type: "INTEGER", nullable: false),
                    Text = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: false),
                    CreatedOn = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                    LastUpdatedOn = table.Column<DateTimeOffset>(type: "TEXT", nullable: true),
                    CreatedById = table.Column<string>(type: "TEXT", nullable: true),
                    CreatedByName = table.Column<string>(type: "TEXT", nullable: true),
                    LastUpdatedById = table.Column<string>(type: "TEXT", nullable: true),
                    LastUpdatedByName = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ThoughtResponses", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ThoughtResponses_Employees_EmployeeId",
                        column: x => x.EmployeeId,
                        principalTable: "Employees",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ThoughtResponses_SpiritualThoughts_SpiritualThoughtId",
                        column: x => x.SpiritualThoughtId,
                        principalTable: "SpiritualThoughts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SpiritualThoughts_GivenById",
                table: "SpiritualThoughts",
                column: "GivenById");

            migrationBuilder.CreateIndex(
                name: "IX_SpiritualThoughts_GroupId_WeekStart",
                table: "SpiritualThoughts",
                columns: new[] { "GroupId", "WeekStart" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ThoughtResponses_EmployeeId",
                table: "ThoughtResponses",
                column: "EmployeeId");

            migrationBuilder.CreateIndex(
                name: "IX_ThoughtResponses_SpiritualThoughtId",
                table: "ThoughtResponses",
                column: "SpiritualThoughtId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ThoughtResponses");

            migrationBuilder.DropTable(
                name: "SpiritualThoughts");
        }
    }
}
