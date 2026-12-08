-- ST-032, ADR-16: no JIT compilation in this database. Postgres JIT-compiles a plan whose estimated cost passes
-- jit_above_cost (100,000), and PostGIS's function costs get a scan of a few thousand rows there: a search
-- candidate query that runs in 43 ms took 1.7 s, nearly all of it compiling. The app runs short OLTP statements,
-- where compiling never pays back. A database default (not a connection option) so it also holds behind a pooler
-- such as PgBouncer. It applies to sessions opened after this migration; pooled connections pick it up as they are
-- replaced.
DO $$
BEGIN
  EXECUTE format('ALTER DATABASE %I SET jit = off', current_database());
END
$$;
