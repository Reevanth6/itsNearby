-- ST-091 follow-up (CS-46; architect review of the merge into ST-043, 2026-12-15): one open enrolment code per staff
-- member, kept by the database. The ops command already ends a staff member's open code before issuing another, and
-- now takes the user's row lock first, so two commands take turns; this index is the backstop under that lock. With
-- one open code, two enrolments take turns on its row, so the factor's own unique index is never what refuses one.
--
-- Any extra open codes left by the race are ended first, keeping each staff member's newest.

UPDATE identity.staff_enrolment_codes code SET used_at = now()
WHERE code.used_at IS NULL
  AND EXISTS (SELECT 1 FROM identity.staff_enrolment_codes newer
              WHERE newer.user_id = code.user_id AND newer.used_at IS NULL
                AND (newer.created_at, newer.id) > (code.created_at, code.id));

DROP INDEX identity.ix_staff_enrolment_codes_user;
CREATE UNIQUE INDEX ux_staff_enrolment_codes_open ON identity.staff_enrolment_codes (user_id) WHERE used_at IS NULL;
