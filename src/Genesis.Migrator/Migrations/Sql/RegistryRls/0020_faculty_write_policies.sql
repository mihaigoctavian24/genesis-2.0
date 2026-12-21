-- Faculty-scoped writes on the tables a faculty owns through its programs (D-47, D-55; ADR-0006). The blanket api_all policy
-- of program, student_group, course, course_offering and offering_audience gives way to open reads and writes limited to the
-- faculties of the request's context (genesis.ctx_faculty_ids(): the faculty secretariat and dean office grants). The API
-- decides first; these policies are the second barrier when it has a bug.
--
-- * program: the program's faculty;
-- * student_group and course: the faculty of the program (of the group, of the course's owner program);
-- * course_offering: the initiating faculty (the column on the row, D-55);
-- * offering_audience: the initiating faculty of the offering, which proposes groups, or the faculty of the group's program,
--   which decides on them (D-24).
--
-- The administrator and the general secretariat hold no faculty in the context, so they cannot write these tables, which
-- matches the API (only a faculty secretariat writes them, D-14). The installation (genesis-migrator init) and the other
-- jobs that run as the table owner are not subject to row-level security.
--
-- Policy counts after this file: 102 in total (87 - 5 api_all + 5 tables x 4), 50 named api_all.

-- program
DROP POLICY api_all ON genesis.program;
CREATE POLICY program_read ON genesis.program FOR SELECT TO genesis_api USING (true);
CREATE POLICY program_insert ON genesis.program FOR INSERT TO genesis_api
    WITH CHECK (faculty_id = ANY ((SELECT genesis.ctx_faculty_ids())::uuid[]));
CREATE POLICY program_update ON genesis.program FOR UPDATE TO genesis_api
    USING (faculty_id = ANY ((SELECT genesis.ctx_faculty_ids())::uuid[]))
    WITH CHECK (faculty_id = ANY ((SELECT genesis.ctx_faculty_ids())::uuid[]));
CREATE POLICY program_delete ON genesis.program FOR DELETE TO genesis_api
    USING (faculty_id = ANY ((SELECT genesis.ctx_faculty_ids())::uuid[]));

-- student_group
DROP POLICY api_all ON genesis.student_group;
CREATE POLICY student_group_read ON genesis.student_group FOR SELECT TO genesis_api USING (true);
CREATE POLICY student_group_insert ON genesis.student_group FOR INSERT TO genesis_api
    WITH CHECK (genesis.program_faculty(program_id) = ANY ((SELECT genesis.ctx_faculty_ids())::uuid[]));
CREATE POLICY student_group_update ON genesis.student_group FOR UPDATE TO genesis_api
    USING (genesis.program_faculty(program_id) = ANY ((SELECT genesis.ctx_faculty_ids())::uuid[]))
    WITH CHECK (genesis.program_faculty(program_id) = ANY ((SELECT genesis.ctx_faculty_ids())::uuid[]));
CREATE POLICY student_group_delete ON genesis.student_group FOR DELETE TO genesis_api
    USING (genesis.program_faculty(program_id) = ANY ((SELECT genesis.ctx_faculty_ids())::uuid[]));

-- course
DROP POLICY api_all ON genesis.course;
CREATE POLICY course_read ON genesis.course FOR SELECT TO genesis_api USING (true);
CREATE POLICY course_insert ON genesis.course FOR INSERT TO genesis_api
    WITH CHECK (genesis.program_faculty(owner_program_id) = ANY ((SELECT genesis.ctx_faculty_ids())::uuid[]));
CREATE POLICY course_update ON genesis.course FOR UPDATE TO genesis_api
    USING (genesis.program_faculty(owner_program_id) = ANY ((SELECT genesis.ctx_faculty_ids())::uuid[]))
    WITH CHECK (genesis.program_faculty(owner_program_id) = ANY ((SELECT genesis.ctx_faculty_ids())::uuid[]));
CREATE POLICY course_delete ON genesis.course FOR DELETE TO genesis_api
    USING (genesis.program_faculty(owner_program_id) = ANY ((SELECT genesis.ctx_faculty_ids())::uuid[]));

-- course_offering
DROP POLICY api_all ON genesis.course_offering;
CREATE POLICY course_offering_read ON genesis.course_offering FOR SELECT TO genesis_api USING (true);
CREATE POLICY course_offering_insert ON genesis.course_offering FOR INSERT TO genesis_api
    WITH CHECK (initiating_faculty_id = ANY ((SELECT genesis.ctx_faculty_ids())::uuid[]));
CREATE POLICY course_offering_update ON genesis.course_offering FOR UPDATE TO genesis_api
    USING (initiating_faculty_id = ANY ((SELECT genesis.ctx_faculty_ids())::uuid[]))
    WITH CHECK (initiating_faculty_id = ANY ((SELECT genesis.ctx_faculty_ids())::uuid[]));
CREATE POLICY course_offering_delete ON genesis.course_offering FOR DELETE TO genesis_api
    USING (initiating_faculty_id = ANY ((SELECT genesis.ctx_faculty_ids())::uuid[]));

-- offering_audience
DROP POLICY api_all ON genesis.offering_audience;
CREATE POLICY offering_audience_read ON genesis.offering_audience FOR SELECT TO genesis_api USING (true);
CREATE POLICY offering_audience_insert ON genesis.offering_audience FOR INSERT TO genesis_api
    WITH CHECK (EXISTS (SELECT 1 FROM genesis.course_offering o
                         WHERE o.id = offering_audience.offering_id
                           AND o.initiating_faculty_id = ANY ((SELECT genesis.ctx_faculty_ids())::uuid[]))
                OR genesis.group_faculty(student_group_id) = ANY ((SELECT genesis.ctx_faculty_ids())::uuid[]));
CREATE POLICY offering_audience_update ON genesis.offering_audience FOR UPDATE TO genesis_api
    USING (EXISTS (SELECT 1 FROM genesis.course_offering o
                    WHERE o.id = offering_audience.offering_id
                      AND o.initiating_faculty_id = ANY ((SELECT genesis.ctx_faculty_ids())::uuid[]))
           OR genesis.group_faculty(student_group_id) = ANY ((SELECT genesis.ctx_faculty_ids())::uuid[]))
    WITH CHECK (EXISTS (SELECT 1 FROM genesis.course_offering o
                         WHERE o.id = offering_audience.offering_id
                           AND o.initiating_faculty_id = ANY ((SELECT genesis.ctx_faculty_ids())::uuid[]))
                OR genesis.group_faculty(student_group_id) = ANY ((SELECT genesis.ctx_faculty_ids())::uuid[]));
CREATE POLICY offering_audience_delete ON genesis.offering_audience FOR DELETE TO genesis_api
    USING (EXISTS (SELECT 1 FROM genesis.course_offering o
                    WHERE o.id = offering_audience.offering_id
                      AND o.initiating_faculty_id = ANY ((SELECT genesis.ctx_faculty_ids())::uuid[]))
           OR genesis.group_faculty(student_group_id) = ANY ((SELECT genesis.ctx_faculty_ids())::uuid[]));
