-- The week parity a secretariat fixes for the biweekly series of a component (SRS-ACA-09, D-20).

ALTER TABLE genesis.offering_component
    ADD COLUMN parity text NOT NULL DEFAULT 'free'
    CONSTRAINT offering_component_parity_ck CHECK (parity IN ('free', 'odd', 'even'));

COMMENT ON COLUMN genesis.offering_component.parity IS
    'Week parity the secretariat fixes for the biweekly series of the component: odd, even, or free to let the engine choose. The input of the series derivation; the derived series carry their own parity.';
