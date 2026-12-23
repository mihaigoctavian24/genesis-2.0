import { describe, expect, it } from "vitest";
import { pickNamespaces } from "./load-messages";

describe("pickNamespaces", () => {
  const all = { Auth: { a: "1" }, Common: { b: "2" }, Errors: { c: "3" } };

  it("keeps only the requested namespaces", () => {
    expect(pickNamespaces(all, ["Auth", "Errors"])).toEqual({ Auth: all.Auth, Errors: all.Errors });
  });

  it("ignores a namespace the catalogue does not have", () => {
    expect(pickNamespaces(all, ["Missing"])).toEqual({});
  });
});
