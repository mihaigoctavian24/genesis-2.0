-- The length of one teaching session of the programmes that use a grid (D-18, D-54): the divisor of the session count.

ALTER TABLE genesis.time_grid
    ADD COLUMN session_minutes smallint NOT NULL DEFAULT 80
    CONSTRAINT time_grid_session_minutes_ck CHECK (session_minutes > 0 AND session_minutes % 5 = 0 AND session_minutes <= 720);

COMMENT ON COLUMN genesis.time_grid.session_minutes IS
    'Minutes of one teaching session on this grid (default 80, a multiple of 5, at most 720). The number of sessions of a component is its weekly nominal hours times the weeks of the period, in 40-minute nominal hours, divided by this length.';
