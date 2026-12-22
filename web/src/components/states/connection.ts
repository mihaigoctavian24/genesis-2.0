"use client";

import { useSyncExternalStore } from "react";

export type ConnectionState = "online" | "offline" | "reconnecting";

function subscribe(onChange: () => void): () => void {
  window.addEventListener("online", onChange);
  window.addEventListener("offline", onChange);
  return () => {
    window.removeEventListener("online", onChange);
    window.removeEventListener("offline", onChange);
  };
}

/** Network state from `navigator.onLine`; the real-time client can override with "reconnecting" through `forced`. */
export function useConnectionState(forced?: ConnectionState): ConnectionState {
  const online = useSyncExternalStore(
    subscribe,
    () => navigator.onLine,
    () => true,
  );
  return forced ?? (online ? "online" : "offline");
}
