using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ChampionsLeagueSimulatorApi.Migrations
{
    /// <inheritdoc />
    public partial class HardenDatabaseAccess : Migration
    {
        private static readonly string[] Tables =
        {
            "Users",
            "Teams",
            "Competitions",
            "CompetitionTeams",
            "Matches",
            "MatchStatistics",
            "Standings",
            "KnockoutTies",
            "KnockoutMatches",
            "Notifications",
            "__EFMigrationsHistory"
        };

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Accounts created before the Role column existed have an
            // empty role and cannot sign in. Give them the lowest role.
            migrationBuilder.Sql("""
                UPDATE "Users" SET "Role" = 'User' WHERE "Role" = '';
                """);

            migrationBuilder.AlterColumn<string>(
                name: "Role",
                table: "Users",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "User",
                oldClrType: typeof(string),
                oldType: "character varying(20)",
                oldMaxLength: 20);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Users_Role",
                table: "Users",
                sql: "\"Role\" IN ('User', 'Admin')");

            // ==========================================
            // CLOSE THE SUPABASE DATA API
            // ==========================================
            // Supabase serves the public schema over HTTP to its "anon"
            // and "authenticated" roles. Only this API may read the data,
            // so row-level security is enabled with no policies, which
            // denies every role except the table owner.
            //
            // This API must connect as the role that owns the tables,
            // which is the role that runs these migrations.

            foreach (var table in Tables)
            {
                migrationBuilder.Sql(
                    $"""ALTER TABLE "{table}" ENABLE ROW LEVEL SECURITY;""");
            }

            // The roles exist only on Supabase, not on a plain PostgreSQL.
            var tableList = string.Join(
                ", ",
                System.Linq.Enumerable.Select(Tables, t => $"\"{t}\""));

            migrationBuilder.Sql($"""
                DO $$
                DECLARE
                    api_role text;
                BEGIN
                    FOREACH api_role IN ARRAY ARRAY['anon', 'authenticated']
                    LOOP
                        IF EXISTS (
                            SELECT 1 FROM pg_roles WHERE rolname = api_role
                        ) THEN
                            EXECUTE format(
                                'REVOKE ALL ON TABLE {tableList} FROM %I',
                                api_role);

                            -- Tables added by later migrations.
                            EXECUTE format(
                                'ALTER DEFAULT PRIVILEGES IN SCHEMA public REVOKE ALL ON TABLES FROM %I',
                                api_role);
                        END IF;
                    END LOOP;
                END
                $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Data API privileges are deliberately not granted again.
            foreach (var table in Tables)
            {
                migrationBuilder.Sql(
                    $"""ALTER TABLE "{table}" DISABLE ROW LEVEL SECURITY;""");
            }

            migrationBuilder.DropCheckConstraint(
                name: "CK_Users_Role",
                table: "Users");

            migrationBuilder.AlterColumn<string>(
                name: "Role",
                table: "Users",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(20)",
                oldMaxLength: 20,
                oldDefaultValue: "User");
        }
    }
}
