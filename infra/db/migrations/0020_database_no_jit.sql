-- ST-032, ADR-16: no JIT compilation in this database. Postgres JIT-compiles a plan whose estimated cost passes
-- jit_above_cost (100,000), and PostGIS's function costs get a scan of a few thousand rows there: a search
-- candidate query that runs in 43 ms without JIT took 1.7 s, nearly all of it compiling. The app runs short OLTP
-- statements, where compiling never pays back. A database default (not a connection option) so it also holds
-- behind a pooler such as PgBouncer. It applies to sessions opened after it: the migrator closes the pooled
-- connections it had. Where the server configuration already turns JIT off (a managed server whose migration role
-- may not alter the database), nothing is changed and the migration still records itself. Only the configuration
-- counts: this session's own value can also come from its role, its client options or SET.
DO $$
BEGIN
  IF NOT EXISTS (
    SELECT 1 FROM pg_catalog.pg_settings
    WHERE name = 'jit' AND setting = 'off' AND source = 'configuration file'
  ) THEN
    EXECUTE format('ALTER DATABASE %I SET jit = off', current_database());
  END IF;
END
$$;
