-- Predicates of the row-level-security policies that read tables. They are plain STABLE functions (no SECURITY DEFINER):
-- they run with the rights of the calling role, so the policies of the tables they read apply to them too.

-- The proposal the system context may write: the accepted one (apply, SG decision on escalation) or the one
-- the force-majeure request in the context targets, whatever its status.
CREATE FUNCTION genesis.ctx_writable_proposal() RETURNS uuid
    LANGUAGE sql STABLE AS $$
    SELECT CASE
        WHEN genesis.ctx_kind() IN ('apply_proposal', 'escalation') THEN
            (SELECT p.id FROM genesis.conflict_proposal p
              WHERE p.id = genesis.ctx_proposal_id() AND p.status = 'accepted')
        WHEN genesis.ctx_kind() = 'override' THEN
            (SELECT o.proposal_id FROM genesis.constraint_override o
              WHERE o.id = genesis.ctx_override_id())
    END
$$;

-- The receiver of a coupling that rejects the sent placement: the series is pending_confirmation and the user
-- is a participant of the coupling_anchor thread opened on it.
CREATE FUNCTION genesis.ctx_receives_series(p_series uuid) RETURNS boolean
    LANGUAGE sql STABLE AS $$
    SELECT EXISTS (SELECT 1 FROM genesis.conflict_item i
                     JOIN genesis.conflict_thread t ON t.id = i.thread_id
                     JOIN genesis.conflict_participant cp ON cp.thread_id = t.id
                     JOIN genesis.meeting_series ms ON ms.id = i.meeting_series_id
                    WHERE i.meeting_series_id = p_series
                      AND t.origin = 'coupling_anchor'
                      AND t.status NOT IN ('resolved', 'cancelled', 'expired')
                      AND ms.anchor_status = 'pending_confirmation'
                      AND cp.user_id = genesis.ctx_user_id())
$$;

-- Common predicate: the faculty is in the user's context, or the series is listed in the writable proposal.
CREATE FUNCTION genesis.ctx_allows_series(p_faculty uuid, p_series uuid) RETURNS boolean
    LANGUAGE sql STABLE AS $$
    SELECT p_faculty = ANY (genesis.ctx_faculty_ids())
        OR EXISTS (SELECT 1 FROM genesis.conflict_proposal p
                    WHERE p.id = genesis.ctx_writable_proposal()
                      AND p_series = ANY (p.affected_series_ids))
$$;

-- Commitments: general-secretariat commitments have no faculty; in a system context the touched commitments are those
-- of the occurrences of the writable proposal's series, the place held in the proposal's name, and the booking
-- reservation of its thread.
CREATE FUNCTION genesis.ctx_allows_commitment(p_faculty uuid, p_occurrence uuid,
                                              p_proposal uuid, p_booking uuid) RETURNS boolean
    LANGUAGE sql STABLE AS $$
    SELECT p_faculty = ANY (genesis.ctx_faculty_ids())
        OR (p_faculty IS NULL AND 'general_secretariat' = ANY (genesis.ctx_roles()))
        OR (p_proposal IS NOT NULL AND p_proposal = genesis.ctx_writable_proposal())
        OR EXISTS (SELECT 1 FROM genesis.session_occurrence so
                     JOIN genesis.conflict_proposal p ON p.id = genesis.ctx_writable_proposal()
                    WHERE so.id = p_occurrence
                      AND (so.meeting_series_id = ANY (p.affected_series_ids)
                           OR so.id = ANY (p.affected_occurrence_ids)))
        OR EXISTS (SELECT 1 FROM genesis.conflict_proposal p
                     JOIN genesis.conflict_thread t ON t.id = p.thread_id
                    WHERE p.id = genesis.ctx_writable_proposal() AND t.booking_id = p_booking)
        OR EXISTS (SELECT 1 FROM genesis.session_occurrence so
                    WHERE so.id = p_occurrence AND genesis.ctx_receives_series(so.meeting_series_id))
$$;
