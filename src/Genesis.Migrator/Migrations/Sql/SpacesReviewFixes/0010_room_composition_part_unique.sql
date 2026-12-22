-- A room is a part of at most one divisible room (SRS-SPA-09, D-12): the API refuses a part that already belongs to another
-- whole, and this index is the second barrier when two compositions race. A part is also never a whole itself; that rule stays
-- in the API, which locks the rooms involved before it reads them.

CREATE UNIQUE INDEX room_composition_part_uk ON genesis.room_composition (part_room_id);
