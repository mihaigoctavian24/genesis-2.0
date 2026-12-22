import dynamic from "next/dynamic";

/*
 * The drawers of the shell load on intent (R-UI-6): the first hover, focus or touch on their trigger fetches the
 * chunk (`preload*`), the first opening renders it. Radix, which they use, stays out of the first load.
 */

export const loadNotifications = () => import("./NotificationsPanel");
export const loadMoreSheet = () => import("./MoreSheet");
export const loadPanelSheet = () => import("./PanelSheet");

export const NotificationsPanel = dynamic(
  () => loadNotifications().then((module) => module.NotificationsPanel),
  { ssr: false },
);
export const MoreSheet = dynamic(() => loadMoreSheet().then((module) => module.MoreSheet), {
  ssr: false,
});
export const PanelSheet = dynamic(() => loadPanelSheet().then((module) => module.PanelSheet), {
  ssr: false,
});

/** Handlers that fetch a drawer's code when the person shows intent. */
export function preloadOn(load: () => Promise<unknown>) {
  const preload = () => {
    void load();
  };
  return { onPointerEnter: preload, onFocus: preload, onTouchStart: preload };
}
