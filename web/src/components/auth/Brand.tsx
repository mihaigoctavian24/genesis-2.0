import { AsteriskIcon } from "./icons";

/** The brand mark of the frames: the dark 40 px chip with the asterisk, and "GENESIS 2.0" in Geist Mono. */
export function Brand({ label }: { label: string }) {
  return (
    <div className="flex items-center gap-2.5">
      <span
        aria-hidden="true"
        className="flex size-10 shrink-0 items-center justify-center rounded-12 bg-c-rail text-c-on-rail"
      >
        <AsteriskIcon className="size-5.5 [filter:drop-shadow(0_3px_1.5px_var(--c-float-ambient))_drop-shadow(0_9px_4px_var(--c-float-shadow))]" />
      </span>
      <span className="font-mono text-12 tracking-[1px] text-c-ink">{label}</span>
    </div>
  );
}
