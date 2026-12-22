/** The semester number as the frames write it (SEM. I, SEM. II). */
export function roman(value: number): string {
  return ["", "I", "II", "III", "IV"][value] ?? String(value);
}
