-- ST-032, ADR-16: no JIT compilation in this database. Postgres JIT-compiles a plan whose estimated cost passes
-- jit_above_cost (100,000), and PostGIS's function costs get a scan of a few thousand rows there: a search
-- candidate query that runs in 43 ms without JIT took 1.7 s, nearly all of it compiling. The app runs short OLTP
-- statements, where compiling never pays back. A database default (not a connection option) so it also holds
-- behind a pooler such as PgBouncer. It applies to sessions opened after it: the migrator closes the pooled
-- connections it had. Where JIT is already off (set in a managed server's configuration because the migration role
-- may not alter the database), nothing is changed and the migration still records itself.
DO $$
BEGIN
  IF current_setting('jit') <> 'off' THEN
    EXECUTE format('ALTER DATABASE %I SET jit = off', current_database());
  END IF;
END
$$;
