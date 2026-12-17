-- SQL equivalent of migration 20261217151328_HardenDatabaseAccess, for the
-- Supabase SQL editor. Use this OR "dotnet ef database update", not both.
-- The API must connect as the role that owns these tables.
BEGIN;

DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM "__EFMigrationsHistory"
                   WHERE "MigrationId" = '20261111210445_AddUserSecurityVersion') THEN
        RAISE EXCEPTION 'Apply the earlier migrations first.';
    END IF;
END
$$;

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20261217151328_HardenDatabaseAccess', '10.0.10');

ALTER TABLE "Users" ALTER COLUMN "Role" SET DEFAULT 'User';


UPDATE "Users" SET "Role" = 'User' WHERE "Role" = '';

ALTER TABLE "Users" ADD CONSTRAINT "CK_Users_Role" CHECK ("Role" IN ('User','Admin'));
ALTER TABLE "Users" ENABLE ROW LEVEL SECURITY;
ALTER TABLE "Teams" ENABLE ROW LEVEL SECURITY;
ALTER TABLE "Competitions" ENABLE ROW LEVEL SECURITY;
ALTER TABLE "CompetitionTeams" ENABLE ROW LEVEL SECURITY;
ALTER TABLE "Matches" ENABLE ROW LEVEL SECURITY;
ALTER TABLE "MatchStatistics" ENABLE ROW LEVEL SECURITY;
ALTER TABLE "Standings" ENABLE ROW LEVEL SECURITY;
ALTER TABLE "KnockoutTies" ENABLE ROW LEVEL SECURITY;
ALTER TABLE "KnockoutMatches" ENABLE ROW LEVEL SECURITY;
ALTER TABLE "Notifications" ENABLE ROW LEVEL SECURITY;
ALTER TABLE "__EFMigrationsHistory" ENABLE ROW LEVEL SECURITY;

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
                'REVOKE ALL ON TABLE "Users", "Teams", "Competitions", "CompetitionTeams", "Matches", "MatchStatistics", "Standings", "KnockoutTies", "KnockoutMatches", "Notifications", "__EFMigrationsHistory" FROM %I',
                api_role);

            -- Tables added by later migrations.
            EXECUTE format(
                'ALTER DEFAULT PRIVILEGES IN SCHEMA public REVOKE ALL ON TABLES FROM %I',
                api_role);
        END IF;
    END LOOP;
END
$$;


COMMIT;
