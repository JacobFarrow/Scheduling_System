using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Schedule.Infrastructure.Persistence.Migrations.SqlServer
{
    /// <inheritdoc />
    public partial class AddDocFolders : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Docs_TaskProjects_ProjectId",
                table: "Docs");

            migrationBuilder.RenameColumn(
                name: "ProjectId",
                table: "Docs",
                newName: "FolderId");

            migrationBuilder.RenameIndex(
                name: "IX_Docs_ProjectId",
                table: "Docs",
                newName: "IX_Docs_FolderId");

            migrationBuilder.AddColumn<int>(
                name: "TaskAttachmentId",
                table: "DocVersions",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "DocFolders",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    GroupId = table.Column<int>(type: "int", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    ParentId = table.Column<int>(type: "int", nullable: true),
                    ProjectId = table.Column<int>(type: "int", nullable: true),
                    TaskCardId = table.Column<int>(type: "int", nullable: true),
                    IsPictures = table.Column<bool>(type: "bit", nullable: false),
                    CreatedOn = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    LastUpdatedOn = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    CreatedById = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    CreatedByName = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    LastUpdatedById = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    LastUpdatedByName = table.Column<string>(type: "nvarchar(max)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DocFolders", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DocFolders_DocFolders_ParentId",
                        column: x => x.ParentId,
                        principalTable: "DocFolders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DocFolders_Groups_GroupId",
                        column: x => x.GroupId,
                        principalTable: "Groups",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DocFolders_TaskCards_TaskCardId",
                        column: x => x.TaskCardId,
                        principalTable: "TaskCards",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DocFolders_TaskProjects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "TaskProjects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DocVersions_TaskAttachmentId",
                table: "DocVersions",
                column: "TaskAttachmentId");

            migrationBuilder.CreateIndex(
                name: "IX_DocFolders_GroupId_ParentId",
                table: "DocFolders",
                columns: new[] { "GroupId", "ParentId" });

            migrationBuilder.CreateIndex(
                name: "IX_DocFolders_ParentId",
                table: "DocFolders",
                column: "ParentId");

            migrationBuilder.CreateIndex(
                name: "IX_DocFolders_ProjectId",
                table: "DocFolders",
                column: "ProjectId");

            migrationBuilder.CreateIndex(
                name: "IX_DocFolders_TaskCardId",
                table: "DocFolders",
                column: "TaskCardId");

            // The old column held project numbers, not folder numbers: start every existing file at the top of Docs

            migrationBuilder.Sql("UPDATE Docs SET FolderId = NULL");


            migrationBuilder.AddForeignKey(
                name: "FK_Docs_DocFolders_FolderId",
                table: "Docs",
                column: "FolderId",
                principalTable: "DocFolders",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Docs_DocFolders_FolderId",
                table: "Docs");

            migrationBuilder.DropTable(
                name: "DocFolders");

            migrationBuilder.DropIndex(
                name: "IX_DocVersions_TaskAttachmentId",
                table: "DocVersions");

            migrationBuilder.DropColumn(
                name: "TaskAttachmentId",
                table: "DocVersions");

            migrationBuilder.RenameColumn(
                name: "FolderId",
                table: "Docs",
                newName: "ProjectId");

            migrationBuilder.RenameIndex(
                name: "IX_Docs_FolderId",
                table: "Docs",
                newName: "IX_Docs_ProjectId");

            migrationBuilder.AddForeignKey(
                name: "FK_Docs_TaskProjects_ProjectId",
                table: "Docs",
                column: "ProjectId",
                principalTable: "TaskProjects",
                principalColumn: "Id");
        }
    }
}
