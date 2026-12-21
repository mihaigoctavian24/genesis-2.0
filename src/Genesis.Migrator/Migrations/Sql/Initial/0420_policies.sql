-- Permissive policies for genesis_api. Authorization decisions live in the API; the policies are a second barrier.
-- A table with row-level security enabled and no policy refuses everything, so every table has one.

-- 56 tables with no cross-faculty write risk: the API may do everything.
DO $$
DECLARE
    t text;
BEGIN
    FOREACH t IN ARRAY ARRAY[
        'institution','app_user','role_assignment','student_membership','building','room',
        'room_feature_definition','room_composition','booking','academic_year','semester','teaching_week',
        'delivery_period','calendar_exception','planning_phase','time_grid','faculty','department','program',
        'student_group','course','course_offering','offering_audience','offering_component',
        'component_section','section_group','section_teacher','meeting_series','teacher',
        'teacher_faculty_assignment','teacher_availability','teacher_unavailability','timetable',
        'generation_run','generation_snapshot','reconciliation_item','engine_profile','override_approval',
        'conflict_thread','conflict_item','conflict_participant','conflict_thread_watcher','conflict_message','conflict_proposal',
        'conflict_proposal_vote','notification','notification_preference','email_outbox','action_token',
        'audit_event','ics_feed','push_subscription','exchange_job','idempotency_request','user_invitation','job_outbox'] LOOP
        EXECUTE format('CREATE POLICY api_all ON genesis.%I FOR ALL TO genesis_api USING (true) WITH CHECK (true)', t);
    END LOOP;
END $$;

-- Sensitive tables: reading is open (the API filters drafts); writing is limited to the faculties of the context
-- or, in a system context, to the objects of the proposal the context may write.

-- placement
CREATE POLICY placement_read ON genesis.placement FOR SELECT TO genesis_api USING (true);
CREATE POLICY placement_insert ON genesis.placement FOR INSERT TO genesis_api
    WITH CHECK (genesis.ctx_allows_series(faculty_id, meeting_series_id));
CREATE POLICY placement_update ON genesis.placement FOR UPDATE TO genesis_api
    USING (genesis.ctx_allows_series(faculty_id, meeting_series_id))
    WITH CHECK (genesis.ctx_allows_series(faculty_id, meeting_series_id));
CREATE POLICY placement_delete ON genesis.placement FOR DELETE TO genesis_api
    USING (faculty_id = ANY ((SELECT genesis.ctx_faculty_ids())::uuid[]));
CREATE POLICY placement_worker_insert ON genesis.placement FOR INSERT TO genesis_worker
    WITH CHECK (EXISTS (SELECT 1 FROM genesis.timetable_version v
                         WHERE v.id = version_id AND v.source_run_id = (SELECT genesis.ctx_run_id())));

-- timetable_version
CREATE POLICY version_read ON genesis.timetable_version FOR SELECT TO genesis_api USING (true);
CREATE POLICY version_write ON genesis.timetable_version FOR INSERT TO genesis_api
    WITH CHECK (faculty_id = ANY ((SELECT genesis.ctx_faculty_ids())::uuid[])
                OR EXISTS (SELECT 1 FROM genesis.conflict_proposal p
                            WHERE p.id = (SELECT genesis.ctx_writable_proposal())
                              AND faculty_id = ANY (p.affected_faculty_ids)));
CREATE POLICY version_update ON genesis.timetable_version FOR UPDATE TO genesis_api
    USING (faculty_id = ANY ((SELECT genesis.ctx_faculty_ids())::uuid[])
           OR 'general_secretariat' = ANY ((SELECT genesis.ctx_roles())::text[])
           OR EXISTS (SELECT 1 FROM genesis.conflict_proposal p
                       WHERE p.id = (SELECT genesis.ctx_writable_proposal())
                         AND faculty_id = ANY (p.affected_faculty_ids)));
CREATE POLICY version_delete ON genesis.timetable_version FOR DELETE TO genesis_api
    USING (faculty_id = ANY ((SELECT genesis.ctx_faculty_ids())::uuid[]) AND status IN ('draft','discarded'));
CREATE POLICY version_worker_read ON genesis.timetable_version FOR SELECT TO genesis_worker
    USING (source_run_id = (SELECT genesis.ctx_run_id()));
CREATE POLICY version_worker_insert ON genesis.timetable_version FOR INSERT TO genesis_worker
    WITH CHECK (status = 'draft' AND source_run_id = (SELECT genesis.ctx_run_id())
                AND EXISTS (SELECT 1 FROM genesis.generation_run r
                             WHERE r.id = (SELECT genesis.ctx_run_id()) AND r.timetable_id = timetable_version.timetable_id));

-- session_occurrence
CREATE POLICY occurrence_read ON genesis.session_occurrence FOR SELECT TO genesis_api USING (true);
CREATE POLICY occurrence_insert ON genesis.session_occurrence FOR INSERT TO genesis_api
    WITH CHECK (genesis.ctx_allows_series(faculty_id, meeting_series_id));
CREATE POLICY occurrence_update ON genesis.session_occurrence FOR UPDATE TO genesis_api
    USING (genesis.ctx_allows_series(faculty_id, meeting_series_id)
           OR genesis.ctx_receives_series(meeting_series_id)
           OR EXISTS (SELECT 1 FROM genesis.conflict_proposal p
                       WHERE p.id = (SELECT genesis.ctx_writable_proposal())
                         AND session_occurrence.id = ANY (p.affected_occurrence_ids)));

-- scheduling_rule
CREATE POLICY rule_read ON genesis.scheduling_rule FOR SELECT TO genesis_api USING (true);
CREATE POLICY rule_write ON genesis.scheduling_rule FOR ALL TO genesis_api
    USING (owner_faculty_id = ANY ((SELECT genesis.ctx_faculty_ids())::uuid[]))
    WITH CHECK (owner_faculty_id = ANY ((SELECT genesis.ctx_faculty_ids())::uuid[]));

-- constraint_override
CREATE POLICY override_read ON genesis.constraint_override FOR SELECT TO genesis_api USING (true);
CREATE POLICY override_request ON genesis.constraint_override FOR INSERT TO genesis_api
    WITH CHECK (status = 'requested' AND requesting_faculty_id = ANY ((SELECT genesis.ctx_faculty_ids())::uuid[]));
CREATE POLICY override_decide ON genesis.constraint_override FOR UPDATE TO genesis_api
    USING ((SELECT genesis.ctx_roles()) && ARRAY['general_secretariat','dean_office']
           OR id = (SELECT genesis.ctx_override_id()))
    WITH CHECK ((SELECT genesis.ctx_roles()) && ARRAY['general_secretariat','dean_office']
                OR id = (SELECT genesis.ctx_override_id()));

-- commitment
CREATE POLICY commitment_read ON genesis.commitment FOR SELECT TO genesis_api USING (true);
CREATE POLICY commitment_write ON genesis.commitment FOR ALL TO genesis_api
    USING (genesis.ctx_allows_commitment(faculty_id, occurrence_id, proposal_id, booking_id))
    WITH CHECK (genesis.ctx_allows_commitment(faculty_id, occurrence_id, proposal_id, booking_id));
