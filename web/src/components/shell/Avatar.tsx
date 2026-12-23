/** The initials of a name: the first letters of the first and the last word. */
export function initialsOf(name: string): string {
  const words = name.trim().split(/\s+/).filter(Boolean);
  const first = words[0]?.[0] ?? "";
  const last = words.length > 1 ? (words[words.length - 1]?.[0] ?? "") : "";
  return `${first}${last}`.toLocaleUpperCase();
}

/**
 * The portrait of the signed-in person: a round badge with a 2 px raised ring and the panel shadow, as the frames
 * draw their photo. The person has no portrait yet, so the badge carries their initials.
 */
export function Avatar({ name, size }: { name: string; size: 40 | 42 | 44 }) {
  return (
    <span
      aria-hidden="true"
      className="inline-flex shrink-0 items-center justify-center rounded-full border-2 border-c-raised bg-c-inset font-display text-c-ink shadow-(--shadow-panel)"
      style={{ width: size, height: size, fontSize: size === 44 ? 15 : 14, fontWeight: 600 }}
    >
      {initialsOf(name)}
    </span>
  );
}
