import type { DocsApiClient, PageApiEndpoints } from "./page.api";

/** Whether the viewer follows a page, and who else does (UC-COL-B17). */
export interface PageFollowing {
  readonly following: boolean;
  readonly followers: readonly {
    readonly userId: string;
    readonly name: string;
  }[];
}

interface FollowingWire {
  following?: boolean;
  followers?: { userId?: string; name?: string }[] | null;
}

/** `Collaboration.Watchers.GetPageFollowing` / `FollowPage` / `UnfollowPage`. */
export function createPageFollowingApi(
  api: DocsApiClient,
  endpoints: PageApiEndpoints,
) {
  return {
    async get(pageId: string): Promise<PageFollowing> {
      const dto = await api.get<FollowingWire | null>(
        endpoints.pages.following(pageId),
      );
      return {
        following: dto?.following === true,
        followers: (dto?.followers ?? [])
          .filter((person) => Boolean(person.userId))
          .map((person) => ({
            userId: person.userId ?? "",
            name: person.name ?? "",
          })),
      };
    },
    async set(pageId: string, following: boolean): Promise<void> {
      const options = { idempotencyKey: crypto.randomUUID() };
      if (!following) {
        await api.delete<void>(endpoints.pages.following(pageId), options);
        return;
      }
      if (!api.put) throw new Error("This client cannot follow a page.");
      await api.put<void>(
        endpoints.pages.following(pageId),
        undefined,
        options,
      );
    },
  };
}
