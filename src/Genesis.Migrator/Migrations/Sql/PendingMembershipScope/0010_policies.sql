-- Pending student membership, faculty-scoped (phase 4 review, C-SA-02 and A-IN-15). The table holds the e-mail addresses
-- of students without an account, so the blanket api_all policy is replaced by policies on the faculty of the group,
-- like placement: the API decides first, these policies are the second barrier.
--
-- * read: a faculty in the context (faculty secretariat, dean office) owns the group, or the context is an administrator
--   or the general secretariat (both read every group);
-- * insert and delete: a faculty in the context owns the group, or the context is an administrator;
-- * the first sign-in of a student runs in a system context (no user yet), which reads and deletes the links of its
--   own address;
-- * rows are only inserted and deleted, so UPDATE is no longer granted.
-- The faculty of a group is the faculty of its program.

CREATE FUNCTION genesis.ctx_allows_group_students(p_group uuid, p_write boolean) RETURNS boolean
    LANGUAGE sql STABLE AS $$
    SELECT genesis.ctx_kind() = 'system_job'
        OR 'admin' = ANY (genesis.ctx_roles())
        OR (NOT p_write AND 'general_secretariat' = ANY (genesis.ctx_roles()))
        OR EXISTS (SELECT 1 FROM genesis.student_group g
                     JOIN genesis.program p ON p.id = g.program_id
                    WHERE g.id = p_group
                      AND p.faculty_id = ANY (genesis.ctx_faculty_ids()))
$$;

-- PUBLIC holds no EXECUTE (bootstrap's default privileges revoke it); only the API evaluates these policies.
GRANT EXECUTE ON FUNCTION genesis.ctx_allows_group_students(uuid, boolean) TO genesis_api;

DROP POLICY api_all ON genesis.pending_student_membership;

CREATE POLICY pending_membership_read ON genesis.pending_student_membership FOR SELECT TO genesis_api
    USING (genesis.ctx_allows_group_students(student_group_id, false));
CREATE POLICY pending_membership_insert ON genesis.pending_student_membership FOR INSERT TO genesis_api
    WITH CHECK (genesis.ctx_allows_group_students(student_group_id, true));
CREATE POLICY pending_membership_delete ON genesis.pending_student_membership FOR DELETE TO genesis_api
    USING (genesis.ctx_allows_group_students(student_group_id, true));

REVOKE UPDATE ON genesis.pending_student_membership FROM genesis_api;
