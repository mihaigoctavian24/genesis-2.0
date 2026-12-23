"use client";

import { useTranslations } from "next-intl";
import { useEffect, useState, type ComponentType } from "react";
import type { MaskEditor } from "./MaskEditor";

type EditorProps = Parameters<typeof MaskEditor>[0];

/** Starts loading the editor chunk; screens call it on hover or focus of the control that opens the editor. */
export function loadMaskEditor(): Promise<ComponentType<EditorProps>> {
  return import("./MaskEditor").then((module) => module.MaskEditor);
}

/*
 * The editor is a heavy client piece (D-35): its code is fetched on intent (hover, focus or touch of the wrapper) or
 * when it is asked for with `open`. Until it arrives the wrapper shows the cells of the strip as a calm skeleton.
 */
export function MaskEditorLazy({ open = false, ...props }: EditorProps & { open?: boolean }) {
  const t = useTranslations("Components.week.editor");
  const [Editor, setEditor] = useState<ComponentType<EditorProps> | null>(null);
  const [wanted, setWanted] = useState(open);

  useEffect(() => {
    if (!wanted) {
      return;
    }
    let cancelled = false;
    void loadMaskEditor().then((component) => {
      if (!cancelled) {
        setEditor(() => component);
      }
    });
    return () => {
      cancelled = true;
    };
  }, [wanted]);

  const want = () => setWanted(true);
  return (
    <div onPointerEnter={want} onFocus={want} onTouchStart={want} onClick={want}>
      {Editor === null ? (
        <div role="status" aria-label={t("loading")} className="flex w-full gap-[3px]">
          {Array.from({ length: props.weekCount }, (_, index) => (
            <span key={index} className="h-[26px] flex-1 rounded-md bg-[#ffffff14]" />
          ))}
        </div>
      ) : (
        <Editor {...props} />
      )}
    </div>
  );
}
