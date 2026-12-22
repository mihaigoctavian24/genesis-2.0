-- The privacy notice (GDPR art. 13) is confirmed once per version, and the server remembers which version each account
-- has seen, so a new device or a cleared browser does not show it again. The columns hold the last confirmed version and
-- the moment of that confirmation; both are NULL until the first confirmation.

ALTER TABLE genesis.app_user
    ADD COLUMN privacy_notice_version text,
    ADD COLUMN privacy_notice_seen_at timestamptz;

COMMENT ON COLUMN genesis.app_user.privacy_notice_version IS
    'Owner module: Identity. The last version of the privacy notice the account confirmed (GDPR art. 13); NULL until the first confirmation.';
COMMENT ON COLUMN genesis.app_user.privacy_notice_seen_at IS
    'Owner module: Identity. When privacy_notice_version was confirmed; NULL until the first confirmation.';
