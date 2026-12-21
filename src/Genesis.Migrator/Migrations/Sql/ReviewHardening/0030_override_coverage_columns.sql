-- The force-majeure coverage check reads the commitment's source (the occurrence's series and week), so it must run
-- again when the source changes, not only when the interval, status, override or group changes. Otherwise a covered
-- row repointed to an occurrence of another series, or moved from a proposal to an occurrence, keeps bypassing the
-- exclusion constraint while no approved override covers it (N-04, ADR-0005).
-- The function is unchanged; the constraint trigger is recreated with the full column list.

DROP TRIGGER commitment_override_coverage ON genesis.commitment;

CREATE CONSTRAINT TRIGGER commitment_override_coverage
    AFTER INSERT OR UPDATE OF during, status, override_id, group_id, resource_kind,
                              occurrence_id, booking_id, proposal_id, source_kind ON genesis.commitment
    DEFERRABLE INITIALLY DEFERRED
    FOR EACH ROW WHEN (NEW.resource_kind = 'group')
    EXECUTE FUNCTION genesis.tg_commitment_override_coverage();
