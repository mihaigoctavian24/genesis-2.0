"use client";

import { useQueryClient, type FetchQueryOptions, type QueryKey } from "@tanstack/react-query";
import { useRef } from "react";

export interface IntentHandlers {
  onPointerEnter: () => void;
  onFocus: () => void;
  onTouchStart: () => void;
}

/**
 * Warms the cache when a person shows intent (hover, keyboard focus, first touch), so the screen they are about to
 * open already has its data (ADR-0015 §3, R-UI-9). It is the only way screens prefetch on intent. The fetch runs once
 * per mount of the element; `prefetchQuery` itself skips data that is still fresh. With no options the handlers do
 * nothing, so a link without a known resource can use the same props.
 */
export function usePrefetchOnIntent<TQueryFnData, TError, TData, TQueryKey extends QueryKey>(
  options?: FetchQueryOptions<TQueryFnData, TError, TData, TQueryKey>,
): IntentHandlers {
  const client = useQueryClient();
  const done = useRef(false);

  const prefetch = () => {
    if (options === undefined || done.current) {
      return;
    }
    done.current = true;
    void client.prefetchQuery(options);
  };

  return { onPointerEnter: prefetch, onFocus: prefetch, onTouchStart: prefetch };
}
