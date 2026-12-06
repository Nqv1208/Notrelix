import { useMemo } from "react";
import { useQuery } from "@tanstack/react-query";
import { useParams } from "@tanstack/react-router";
import { createPublicPageApi } from "@notrelix/docs-state";
import { DocPublicPageSurface, useDocPageCopy } from "@notrelix/docs-web";
import { useFeatureRuntimeDependencies } from "@notrelix/runtime-web";

/**
 * A page opened from its public link by someone with no account: outside the auth guard and the app shell, so the
 * page is only the page. The token is the whole address and the only credential, and it opens one page read-only.
 * A 404 is final (the link was turned off or has ended, public links are off, or the page is in the trash).
 */
export function PublicPageRoutePage() {
  const { linkToken } = useParams({ from: "/p/$linkToken" });
  const copy = useDocPageCopy();
  const deps = useFeatureRuntimeDependencies();
  const reader = useMemo(
    () => createPublicPageApi(deps.api, deps.endpoints),
    [deps],
  );
  const query = useQuery({
    queryKey: ["public-page", linkToken],
    queryFn: () => reader.read(linkToken),
    // Never keep a public page around: revoking the link must show on the next visit.
    gcTime: 0,
    staleTime: 0,
    retry: (count, error) => {
      const status = (error as { status?: number }).status;
      return status === 404 || status === 429 ? false : count < 2;
    },
  });
  const status = query.data
    ? "ready"
    : (query.error as { status?: number } | null)?.status === 404
      ? "unavailable"
      : query.isError
        ? "error"
        : "loading";
  return (
    <DocPublicPageSurface
      copy={copy}
      status={status}
      page={query.data ?? null}
      onRetry={() => void query.refetch()}
    />
  );
}
