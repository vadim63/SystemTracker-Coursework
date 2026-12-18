\set ON_ERROR_STOP on
\encoding UTF8
BEGIN;
\ir 11_sessions.sql
\ir 03_routines.sql
\ir 06_roles.sql
COMMIT;
