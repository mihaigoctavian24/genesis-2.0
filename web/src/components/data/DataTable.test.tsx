// @vitest-environment jsdom
import { QueryClient } from "@tanstack/react-query";
import { act, createElement } from "react";
import { describe, expect, it, vi } from "vitest";
import { expectMotion } from "@/test/motion";
import { click, render } from "@/test/render";
import { DataTable, type Column } from "./DataTable";

interface Row {
  id: string;
  name: string;
}

const columns: Column<Row>[] = [
  { key: "name", header: "Nume", width: 120, cell: (row) => row.name, sortable: true },
  { key: "id", header: "Cod", width: "fill", cell: (row) => row.id },
];
const rows: Row[] = [
  { id: "a", name: "Ana" },
  { id: "b", name: "Bogdan" },
];

describe("DataTable", () => {
  it("exposes table, row and columnheader roles with row indexes", async () => {
    const { container } = await render(
      createElement(DataTable<Row>, {
        columns,
        sections: [{ label: "Grup", rows }],
        rowKey: (r) => r.id,
        label: "Tabel",
      }),
    );
    expect(container.querySelector("[role=table]")?.getAttribute("aria-label")).toBe("Tabel");
    expect(container.querySelectorAll("[role=columnheader]")).toHaveLength(2);
    const body = [...container.querySelectorAll("[role=row][aria-rowindex]")];
    expect(body.map((r) => r.getAttribute("aria-rowindex"))).toEqual(["1", "2", "3"]);
    expectMotion(container, ["lift"]);
  });

  it("shows the empty copy and the loading skeleton", async () => {
    const empty = await render(
      createElement(DataTable<Row>, { columns, sections: [], rowKey: (r) => r.id, label: "T" }),
    );
    expect(empty.container.textContent).toContain("Nu există nimic de arătat");
    const loading = await render(
      createElement(DataTable<Row>, {
        columns,
        sections: [],
        rowKey: (r) => r.id,
        label: "T",
        loading: true,
      }),
    );
    expect(loading.container.querySelector("[role=status]")).not.toBeNull();
    expect(loading.container.querySelector(".skeleton")).not.toBeNull();
  });

  it("reports the sort a header asks for", async () => {
    const onSortChange = vi.fn();
    const { container } = await render(
      createElement(DataTable<Row>, {
        columns,
        sections: [{ rows }],
        rowKey: (r) => r.id,
        label: "T",
        onSortChange,
        sort: { key: "name", direction: "asc" },
      }),
    );
    expect(container.querySelector("[aria-sort=ascending]")).not.toBeNull();
    await click(container.querySelector("[role=columnheader] button") as Element);
    expect(onSortChange).toHaveBeenCalledWith({ key: "name", direction: "desc" });
  });

  it("warms the detail of a row once, on hover and on focus (D-19)", async () => {
    const client = new QueryClient();
    const spy = vi.spyOn(client, "prefetchQuery").mockResolvedValue(undefined);
    const rowPrefetch = vi.fn((row: Row) => ({
      queryKey: ["user", row.id],
      queryFn: () => Promise.resolve(row),
    }));
    const { container } = await render(
      createElement(DataTable<Row>, {
        columns,
        sections: [{ rows }],
        rowKey: (r) => r.id,
        label: "T",
        rowPrefetch,
      }),
      { client },
    );
    const first = container.querySelectorAll<HTMLElement>(
      "[role=row][aria-rowindex]",
    )[1] as HTMLElement;
    expect(first.tabIndex).toBe(0);
    act(() => {
      first.dispatchEvent(new PointerEvent("pointerover", { bubbles: true }));
      first.dispatchEvent(new FocusEvent("focusin", { bubbles: true }));
    });
    expect(spy).toHaveBeenCalledTimes(1);
    expect(spy.mock.calls[0]?.[0]).toMatchObject({ queryKey: ["user", "a"] });
  });
});
