\set ON_ERROR_STOP on
\encoding UTF8
\ir 00_create_database.sql
\connect systracker
BEGIN;
\ir 01_schema.sql
\ir 02_triggers.sql
\ir 11_sessions.sql
\ir 03_routines.sql
\ir 08_inventory.sql
\ir 04_seed.sql
\ir 09_inventory_seed.sql
\ir 10_guard.sql
\ir 06_roles.sql
COMMIT;
\ir 07_verify.sql
