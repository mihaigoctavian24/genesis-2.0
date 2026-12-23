import { describe, expect, it } from "vitest";
import {
  activeRoleCookie,
  activeRoleValue,
  grantForArea,
  homePathFor,
  resolveActiveRole,
  roleOptions,
  type ActiveRole,
} from "./active-role";

const IM = {
  id: "22222222-2222-4222-8222-000000000001",
  shortCode: "IM",
  name: "Informatică",
  nameEn: "Informatics",
  color: "#2f6fed",
  homeBuildingId: null,
  isActive: true,
};
const grant = (role: string, facultyId: string | null = null) => ({
  role,
  facultyId,
  programId: null,
});

describe("activeRoleCookie", () => {
  it("writes a year-long Lax cookie, Secure over HTTPS", () => {
    expect(activeRoleCookie("faculty_secretariat:IM", true)).toBe(
      "active_role=faculty_secretariat%3AIM; Path=/; Max-Age=31536000; SameSite=Lax; Secure",
    );
    expect(activeRoleCookie("admin", false)).toBe(
      "active_role=admin; Path=/; Max-Age=31536000; SameSite=Lax",
    );
  });

  it("refuses a role that does not exist", () => {
    expect(() => activeRoleCookie("root", true)).toThrow();
    expect(() => activeRoleCookie("root:IM", true)).toThrow();
  });
});

describe("resolveActiveRole", () => {
  const me = { roles: [grant("faculty_secretariat", IM.id), grant("general_secretariat")] };

  it("takes the role of the cookie when the person holds it", () => {
    expect(resolveActiveRole(me, "faculty_secretariat%3AIM", [IM])).toEqual({
      role: "faculty_secretariat",
      facultyId: IM.id,
      shortCode: "IM",
    });
    expect(resolveActiveRole(me, "general_secretariat", [IM])?.role).toBe("general_secretariat");
  });

  it("falls back to the first role in the order of P11.3 for a role the person does not hold", () => {
    expect(resolveActiveRole(me, "admin", [IM])?.role).toBe("general_secretariat");
    expect(resolveActiveRole(me, "faculty_secretariat:DR", [IM])?.role).toBe("general_secretariat");
    expect(resolveActiveRole(me, undefined, [IM])?.role).toBe("general_secretariat");
    expect(resolveActiveRole(me, "%E0%A4%A", [IM])?.role).toBe("general_secretariat");
  });

  it("is null for a person without roles", () => {
    expect(resolveActiveRole({ roles: [] }, "admin", [IM])).toBeNull();
  });
});

describe("homePathFor", () => {
  const faculties = [IM];
  const role = (name: ActiveRole["role"], shortCode: string | null = null): ActiveRole => ({
    role: name,
    facultyId: shortCode === null ? null : IM.id,
    shortCode,
  });

  it("leads each role to its home screen", () => {
    expect(homePathFor(role("faculty_secretariat", "IM"), faculties, "ro")).toBe("/ro/f/IM");
    expect(homePathFor(role("general_secretariat"), faculties, "ro")).toBe("/ro/sg");
    expect(homePathFor(role("admin"), faculties, "ro")).toBe("/ro/admin/utilizatori");
    expect(homePathFor(role("teacher"), faculties, "en")).toBe("/en/profesor");
    expect(homePathFor(role("student"), faculties, "ro")).toBe("/ro/student");
    expect(homePathFor(role("dean_office", "IM"), faculties, "ro")).toBe("/ro/decanat/IM");
  });

  it("finds the short code of a faculty by its id", () => {
    expect(
      homePathFor(
        { role: "faculty_secretariat", facultyId: IM.id, shortCode: null },
        faculties,
        "ro",
      ),
    ).toBe("/ro/f/IM");
  });

  it("round-trips through the cookie value", () => {
    expect(activeRoleValue(role("faculty_secretariat", "IM"))).toBe("faculty_secretariat:IM");
    expect(activeRoleValue(role("student"))).toBe("student");
  });
});

describe("grantForArea", () => {
  const DR = { ...IM, id: "22222222-2222-4222-8222-000000000002", shortCode: "DR" };
  const sf = { roles: [grant("faculty_secretariat", IM.id)] };

  it("lets a person into the area of a role they hold", () => {
    expect(
      grantForArea({ roles: [grant("general_secretariat")] }, { kind: "general_secretariat" }),
    ).toEqual({
      role: "general_secretariat",
      facultyId: null,
      shortCode: null,
    });
    expect(grantForArea({ roles: [grant("admin")] }, { kind: "admin" })?.role).toBe("admin");
  });

  it("matches a faculty by its short code, whatever the case", () => {
    expect(grantForArea(sf, { kind: "faculty_secretariat", code: "im" }, [IM, DR])).toEqual({
      role: "faculty_secretariat",
      facultyId: IM.id,
      shortCode: "IM",
    });
  });

  it("gives the same answer for a foreign faculty and one that does not exist", () => {
    expect(grantForArea(sf, { kind: "faculty_secretariat", code: "DR" }, [IM, DR])).toBeNull();
    expect(grantForArea(sf, { kind: "faculty_secretariat", code: "XX" }, [IM, DR])).toBeNull();
  });

  it("refuses the areas of roles the person lacks", () => {
    expect(grantForArea(sf, { kind: "general_secretariat" })).toBeNull();
    expect(grantForArea(sf, { kind: "admin" })).toBeNull();
    expect(grantForArea({ roles: [] }, { kind: "admin" })).toBeNull();
  });
});

describe("roleOptions", () => {
  it("lists each role with a shell once, in the order of P11.3", () => {
    const options = roleOptions(
      {
        roles: [
          grant("faculty_secretariat", IM.id),
          grant("faculty_secretariat", IM.id),
          grant("teacher"),
          grant("general_secretariat"),
        ],
      },
      [IM],
    );
    expect(options.map((option) => `${option.role}:${option.shortCode}`)).toEqual([
      "general_secretariat:null",
      "faculty_secretariat:IM",
    ]);
  });

  it("is empty for a person without a role", () => {
    expect(roleOptions({ roles: [] })).toEqual([]);
  });
});
