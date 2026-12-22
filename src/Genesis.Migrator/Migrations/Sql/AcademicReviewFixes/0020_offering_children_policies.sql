-- Faculty-scoped writes on the tables an offering owns (code review WR-A-03, SA-C-02; ADR-0006, D-47). offering_component,
-- component_section, section_group, section_teacher and meeting_series lose their blanket api_all policy: reading stays open,
-- as the API shows them to every faculty that reads the offering, and writing is limited to the context of the offering's
-- initiating faculty, the faculty whose secretariat writes the offering and everything below it (D-14, D-55), or of the
-- administrator. The API decides first; these policies are the second barrier when it has a bug, so a secretariat of another
-- faculty, a scheduling faculty included, can no longer rewrite the sections of an offering it does not own.
--
-- The faculty of a row is found by walking up to the offering (section_group/section_teacher/meeting_series -> section ->
-- component -> offering). The helpers run as the caller and read tables whose reads are open, so they see the rows the caller
-- does, including rows the caller has just written in the same transaction. Referential actions (the cascade from a section to
-- its series) are not subject to row-level security. Later phases that write meeting_series.anchor_status in a system context
-- (the coupling anchor, P07 §6.8) extend the meeting_series update policy with that context.
--
-- Policy counts after this file: 117 in total (102 - 5 api_all + 5 tables x 4), 45 named api_all.

CREATE FUNCTION genesis.faculty_writable(p_faculty uuid) RETURNS boolean
    LANGUAGE sql STABLE SECURITY INVOKER SET search_path = genesis, pg_temp
    AS $$
    SELECT p_faculty = ANY ((SELECT genesis.ctx_faculty_ids())::uuid[])
        OR 'admin' = ANY ((SELECT genesis.ctx_roles())::text[])
$$;

CREATE FUNCTION genesis.offering_faculty(p_offering uuid) RETURNS uuid
    LANGUAGE sql STABLE SECURITY INVOKER SET search_path = genesis, pg_temp
    AS $$
    SELECT initiating_faculty_id FROM genesis.course_offering WHERE id = p_offering
$$;

CREATE FUNCTION genesis.component_faculty(p_component uuid) RETURNS uuid
    LANGUAGE sql STABLE SECURITY INVOKER SET search_path = genesis, pg_temp
    AS $$
    SELECT o.initiating_faculty_id
      FROM genesis.offering_component c
      JOIN genesis.course_offering o ON o.id = c.offering_id
     WHERE c.id = p_component
$$;

CREATE FUNCTION genesis.section_faculty(p_section uuid) RETURNS uuid
    LANGUAGE sql STABLE SECURITY INVOKER SET search_path = genesis, pg_temp
    AS $$
    SELECT o.initiating_faculty_id
      FROM genesis.component_section s
      JOIN genesis.offering_component c ON c.id = s.component_id
      JOIN genesis.course_offering o ON o.id = c.offering_id
     WHERE s.id = p_section
$$;

REVOKE ALL ON FUNCTION genesis.faculty_writable(uuid) FROM PUBLIC;
REVOKE ALL ON FUNCTION genesis.offering_faculty(uuid) FROM PUBLIC;
REVOKE ALL ON FUNCTION genesis.component_faculty(uuid) FROM PUBLIC;
REVOKE ALL ON FUNCTION genesis.section_faculty(uuid) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION genesis.faculty_writable(uuid) TO genesis_api;
GRANT EXECUTE ON FUNCTION genesis.offering_faculty(uuid) TO genesis_api;
GRANT EXECUTE ON FUNCTION genesis.component_faculty(uuid) TO genesis_api;
GRANT EXECUTE ON FUNCTION genesis.section_faculty(uuid) TO genesis_api;

-- offering_component
DROP POLICY api_all ON genesis.offering_component;
CREATE POLICY offering_component_read ON genesis.offering_component FOR SELECT TO genesis_api USING (true);
CREATE POLICY offering_component_insert ON genesis.offering_component FOR INSERT TO genesis_api
    WITH CHECK (genesis.faculty_writable(genesis.offering_faculty(offering_id)));
CREATE POLICY offering_component_update ON genesis.offering_component FOR UPDATE TO genesis_api
    USING (genesis.faculty_writable(genesis.offering_faculty(offering_id)))
    WITH CHECK (genesis.faculty_writable(genesis.offering_faculty(offering_id)));
CREATE POLICY offering_component_delete ON genesis.offering_component FOR DELETE TO genesis_api
    USING (genesis.faculty_writable(genesis.offering_faculty(offering_id)));

-- component_section
DROP POLICY api_all ON genesis.component_section;
CREATE POLICY component_section_read ON genesis.component_section FOR SELECT TO genesis_api USING (true);
CREATE POLICY component_section_insert ON genesis.component_section FOR INSERT TO genesis_api
    WITH CHECK (genesis.faculty_writable(genesis.component_faculty(component_id)));
CREATE POLICY component_section_update ON genesis.component_section FOR UPDATE TO genesis_api
    USING (genesis.faculty_writable(genesis.component_faculty(component_id)))
    WITH CHECK (genesis.faculty_writable(genesis.component_faculty(component_id)));
CREATE POLICY component_section_delete ON genesis.component_section FOR DELETE TO genesis_api
    USING (genesis.faculty_writable(genesis.component_faculty(component_id)));

-- section_group
DROP POLICY api_all ON genesis.section_group;
CREATE POLICY section_group_read ON genesis.section_group FOR SELECT TO genesis_api USING (true);
CREATE POLICY section_group_insert ON genesis.section_group FOR INSERT TO genesis_api
    WITH CHECK (genesis.faculty_writable(genesis.section_faculty(section_id)));
CREATE POLICY section_group_update ON genesis.section_group FOR UPDATE TO genesis_api
    USING (genesis.faculty_writable(genesis.section_faculty(section_id)))
    WITH CHECK (genesis.faculty_writable(genesis.section_faculty(section_id)));
CREATE POLICY section_group_delete ON genesis.section_group FOR DELETE TO genesis_api
    USING (genesis.faculty_writable(genesis.section_faculty(section_id)));

-- section_teacher
DROP POLICY api_all ON genesis.section_teacher;
CREATE POLICY section_teacher_read ON genesis.section_teacher FOR SELECT TO genesis_api USING (true);
CREATE POLICY section_teacher_insert ON genesis.section_teacher FOR INSERT TO genesis_api
    WITH CHECK (genesis.faculty_writable(genesis.section_faculty(section_id)));
CREATE POLICY section_teacher_update ON genesis.section_teacher FOR UPDATE TO genesis_api
    USING (genesis.faculty_writable(genesis.section_faculty(section_id)))
    WITH CHECK (genesis.faculty_writable(genesis.section_faculty(section_id)));
CREATE POLICY section_teacher_delete ON genesis.section_teacher FOR DELETE TO genesis_api
    USING (genesis.faculty_writable(genesis.section_faculty(section_id)));

-- meeting_series
DROP POLICY api_all ON genesis.meeting_series;
CREATE POLICY meeting_series_read ON genesis.meeting_series FOR SELECT TO genesis_api USING (true);
CREATE POLICY meeting_series_insert ON genesis.meeting_series FOR INSERT TO genesis_api
    WITH CHECK (genesis.faculty_writable(genesis.section_faculty(section_id)));
CREATE POLICY meeting_series_update ON genesis.meeting_series FOR UPDATE TO genesis_api
    USING (genesis.faculty_writable(genesis.section_faculty(section_id)))
    WITH CHECK (genesis.faculty_writable(genesis.section_faculty(section_id)));
CREATE POLICY meeting_series_delete ON genesis.meeting_series FOR DELETE TO genesis_api
    USING (genesis.faculty_writable(genesis.section_faculty(section_id)));
