-- Nur-Lese-Rolle für die Datenbank-Seite im Admin-Bereich der Web-App.
--
-- Den Namen der Rolle vorher in derselben Verbindung setzen:
--   SELECT set_config('kb.readonly_role', 'kickbase_readonly', false);
-- Ein Passwort bekommt sie hier nicht, das setzt der Aufrufer (deploy/server.sh, tools/dev/run-local.sh).
--
-- Leserechte gibt es je Spalte. Spalten, deren Name nach einem Geheimnis klingt (Kickbase-Passwort,
-- Sitzungs-Token, Push-Schlüssel), bleiben gesperrt: Postgres lehnt dann jede Abfrage ab, die sie
-- berührt, auch SELECT * und Umwege über Funktionen. Datums-, Zahlen- und Ja/Nein-Spalten können
-- kein Geheimnis enthalten und sind ausgenommen (z. B. "CredentialsRejectedAt").
--
-- Darf beliebig oft laufen und muss es nach jeder Migration: neue Tabellen und Spalten sind so lange
-- gesperrt. Braucht einen Superuser oder den Besitzer der Tabellen mit CREATEROLE.

DO $$
DECLARE
    role_name text := current_setting('kb.readonly_role');
    entry record;
BEGIN
    IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = role_name) THEN
        EXECUTE format('CREATE ROLE %I', role_name);
    END IF;

    EXECUTE format('ALTER ROLE %I LOGIN NOCREATEDB NOCREATEROLE NOINHERIT CONNECTION LIMIT 8', role_name);
    EXECUTE format('ALTER ROLE %I SET default_transaction_read_only = on', role_name);
    EXECUTE format('ALTER ROLE %I SET statement_timeout = %L', role_name, '15s');
    EXECUTE format('ALTER ROLE %I SET idle_in_transaction_session_timeout = %L', role_name, '30s');
    IF current_setting('is_superuser') = 'on' THEN
        EXECUTE format('ALTER ROLE %I NOSUPERUSER NOREPLICATION NOBYPASSRLS', role_name);
        -- Eine ausufernde Abfrage soll die Festplatte des Servers nicht füllen.
        EXECUTE format('ALTER ROLE %I SET temp_file_limit = %L', role_name, '256MB');
    END IF;

    EXECUTE format('GRANT CONNECT ON DATABASE %I TO %I', current_database(), role_name);
    EXECUTE format('GRANT USAGE ON SCHEMA public TO %I', role_name);

    -- Nimmt auch die Rechte auf einzelne Spalten zurück, danach gelten nur die folgenden.
    EXECUTE format('REVOKE ALL ON ALL TABLES IN SCHEMA public FROM %I', role_name);

    FOR entry IN
        SELECT class.oid::regclass AS table_name,
               string_agg(quote_ident(attribute.attname), ', ' ORDER BY attribute.attnum) AS columns
        FROM pg_class class
        JOIN pg_attribute attribute ON attribute.attrelid = class.oid AND attribute.attnum > 0 AND NOT attribute.attisdropped
        JOIN pg_type type ON type.oid = attribute.atttypid
        WHERE class.relnamespace = 'public'::regnamespace
          AND class.relkind IN ('r', 'p')
          AND (type.typcategory IN ('B', 'D', 'N')
               OR attribute.attname !~* 'password|passwd|secret|token|hash|credential|api_?key|private_?key|p256dh|endpoint|^auth$')
        GROUP BY class.oid
    LOOP
        EXECUTE format('GRANT SELECT (%s) ON %s TO %I', entry.columns, entry.table_name, role_name);
    END LOOP;
END
$$;
