/**
 * Week masks in the browser.
 *
 * The API sends a mask as `weekMask`, an int64 JSON number: JavaScript numbers keep 53 bits, so weeks 54..63
 * would be silently corrupted. Always build the mask from `weeks[]` (`maskFromWeeks`) or from a canonical hex
 * string (`maskFromHex`), never from the `weekMask` number. All helpers work on `bigint` and refuse an
 * illegal mask (negative or using bit 63) like the .NET `WeekMask`; complement with `not`, never with the bare `~`.
 */
export {
  ALL_WEEKS,
  MAX_WEEKS,
  assertWeekMask,
  evenWeeks,
  maskFromHex,
  maskFromWeeks,
  not,
  oddWeeks,
  popcount,
  toHex,
  weeksOf,
} from "./week-mask";
export { deriveBadge } from "./badge";
export type { BadgeKind, RecurrenceBadge } from "./badge";
export { deriveStrip } from "./strip";
export type { WeekStrip } from "./strip";
