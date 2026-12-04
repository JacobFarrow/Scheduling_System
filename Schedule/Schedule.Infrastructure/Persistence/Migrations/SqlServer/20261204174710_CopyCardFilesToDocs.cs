using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Schedule.Infrastructure.Persistence.Migrations.SqlServer
{
    /// <inheritdoc />
    public partial class CopyCardFilesToDocs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // No table changes. This marks when the files already on cards are copied into Docs: the app does that once,
            // right after this update runs (see DatabaseStartup).

        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
