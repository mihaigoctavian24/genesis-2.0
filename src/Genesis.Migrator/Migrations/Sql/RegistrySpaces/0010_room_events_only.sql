-- Rooms used only for events (design E9.1, D-13).

ALTER TABLE genesis.room ADD COLUMN events_only boolean NOT NULL DEFAULT false;

COMMENT ON COLUMN genesis.room.events_only IS
    'True for a room used only for events: it is left out of the planning search and is never a candidate for the timetable engine.';
