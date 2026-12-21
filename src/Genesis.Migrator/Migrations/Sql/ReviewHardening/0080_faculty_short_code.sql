-- Faculty short codes have one stored form, upper case, like department and delivery-period codes. The unique key
-- and init's ON CONFLICT (short_code) compare text exactly, so a re-run with "fi" against an existing "FI" created a
-- second faculty; init now normalises the code and the table refuses any other form.
-- Added NOT VALID and then validated, per the migration rules (existing rows are checked; a violating row stops the
-- migration instead of being rewritten silently).

ALTER TABLE genesis.faculty
    ADD CONSTRAINT faculty_short_code_ck CHECK (short_code ~ '^[A-Z][A-Z0-9_]{0,15}$') NOT VALID;
ALTER TABLE genesis.faculty VALIDATE CONSTRAINT faculty_short_code_ck;
