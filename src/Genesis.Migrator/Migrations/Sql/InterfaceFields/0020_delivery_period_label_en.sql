-- A delivery period defined by the general secretariat carries its name in Romanian (label) and, optionally, in English.
-- The default periods have no English label here: the interface translates them from their code.

ALTER TABLE genesis.delivery_period
    ADD COLUMN label_en text;

COMMENT ON COLUMN genesis.delivery_period.label_en IS
    'Owner module: Calendar. The English name of a period defined by the general secretariat; NULL for the default periods, which the interface translates.';
