using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CivicLink.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddIncidentSpatialIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("CREATE SPATIAL INDEX SIX_Incidents_Location ON dbo.Incidents(Location) USING GEOGRAPHY_AUTO_GRID;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP INDEX SIX_Incidents_Location ON dbo.Incidents;");
        }
    }
}