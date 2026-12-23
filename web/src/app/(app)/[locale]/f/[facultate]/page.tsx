import { use } from "react";
import { WorkshopLoading } from "@/components/shell/WorkshopLoading";

/**
 * The faculty workshop (A1). Plan 06-09 ships only its loading state, so the shell can be checked; plan 06-18 builds
 * the screen in its place.
 */
export default function FacultyHomePage({ params }: { params: Promise<{ facultate: string }> }) {
  const { facultate } = use(params);
  return <WorkshopLoading code={decodeURIComponent(facultate)} />;
}
