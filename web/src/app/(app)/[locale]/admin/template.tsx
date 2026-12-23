import type { ReactNode } from "react";
import { ScreenTemplate } from "@/components/shell/ScreenTemplate";

/** Remounted by every navigation inside the area: only the screen enters (the shell is in the layout above). */
export default function AreaTemplate({ children }: { children: ReactNode }) {
  return <ScreenTemplate>{children}</ScreenTemplate>;
}
