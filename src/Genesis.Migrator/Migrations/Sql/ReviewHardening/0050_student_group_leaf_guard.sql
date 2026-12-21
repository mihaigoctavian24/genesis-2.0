-- Group commitments are written only on leaf groups (commitment_leaf_group), but a leaf could later receive children
-- (a group split into subgroups mid-semester): the old leaf would keep its commitments while the new subgroups carry
-- none, so a later commitment on a subgroup would never meet the parent's in the exclusion constraint (N-04).
-- A group with active commitments therefore cannot become a parent; its commitments are re-materialised on the
-- subgroups first (cancelled on the parent, then written on the leaves).
--
-- Both sides lock the group row so a concurrent split and commitment write serialise: the new child takes the parent
-- row FOR UPDATE before looking for commitments, and the commitment guard takes it FOR SHARE before looking for
-- children; each query after the lock reads a fresh snapshot, so whichever commits second sees the other.

CREATE FUNCTION genesis.tg_student_group_parent_uncommitted() RETURNS trigger
    LANGUAGE plpgsql SECURITY DEFINER SET search_path = genesis, pg_temp AS $$
BEGIN
    PERFORM 1 FROM genesis.student_group g WHERE g.id = NEW.parent_id FOR UPDATE;
    IF EXISTS (SELECT 1 FROM genesis.commitment c
                WHERE c.group_id = NEW.parent_id AND c.status <> 'cancelled') THEN
        RAISE EXCEPTION 'student group % has active commitments and cannot receive subgroups', NEW.parent_id
            USING ERRCODE = 'check_violation', CONSTRAINT = 'student_group_parent_uncommitted';
    END IF;
    RETURN NEW;
END $$;

CREATE TRIGGER student_group_parent_uncommitted
    BEFORE INSERT OR UPDATE OF parent_id ON genesis.student_group
    FOR EACH ROW WHEN (NEW.parent_id IS NOT NULL)
    EXECUTE FUNCTION genesis.tg_student_group_parent_uncommitted();

GRANT EXECUTE ON FUNCTION genesis.tg_student_group_parent_uncommitted() TO genesis_api, genesis_worker;

-- Same checks as before, after a share lock on the group row (see above).
CREATE OR REPLACE FUNCTION genesis.tg_commitment_leaf_group() RETURNS trigger
    LANGUAGE plpgsql SECURITY DEFINER SET search_path = genesis, pg_temp AS $$
BEGIN
    -- fail closed: a group the function cannot see cannot be declared a leaf
    PERFORM 1 FROM genesis.student_group g WHERE g.id = NEW.group_id FOR SHARE;
    IF NOT FOUND THEN
        RAISE EXCEPTION 'commitment: group % not found', NEW.group_id
            USING ERRCODE = 'check_violation', CONSTRAINT = 'commitment_leaf_group';
    END IF;
    IF EXISTS (SELECT 1 FROM genesis.student_group g WHERE g.parent_id = NEW.group_id) THEN
        RAISE EXCEPTION 'commitment: group % is not a leaf group', NEW.group_id
            USING ERRCODE = 'check_violation', CONSTRAINT = 'commitment_leaf_group';
    END IF;
    RETURN NEW;
END $$;
