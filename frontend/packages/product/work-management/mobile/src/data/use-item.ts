import { useMemo } from "react";
import { useQuery } from "@tanstack/react-query";
import type {
  CardDetail,
  FieldDefinition,
} from "@notrelix/work-management-core";
import {
  useCardActivity,
  useCardComments,
  useCardFiles,
  useItemLinks,
  useWorkManagementServices,
  wmQueryKeys,
} from "@notrelix/work-management-state";
import { useWorkHost } from "../host/work-host";
import {
  itemScreenState,
  peopleChoices,
  statusChoices,
  toItemView,
} from "../model/item-model";
import { isOffline } from "../model/row-writes";
import { useBoardEntries } from "./feed-queries";
import { useBoardFields } from "./use-board-fields";

const NO_FIELDS: readonly FieldDefinition[] = [];

/** Everything the item screen draws, with the state it is in. */
export function useItem(itemId: string) {
  const { workspaceId, now } = useWorkHost();
  const { cards } = useWorkManagementServices();
  const read = useQuery<CardDetail>({
    queryKey: wmQueryKeys.cardDetail(workspaceId, itemId),
    queryFn: () => cards.getCard(itemId),
    enabled: Boolean(itemId && workspaceId),
    staleTime: 10_000,
  });
  const card = read.data;
  const fields = useBoardFields(card?.boardId);
  const fieldDefinitions = fields.data?.fieldDefinitions ?? NO_FIELDS;
  const boards = useBoardEntries();
  const links = useItemLinks(itemId, workspaceId, card?.boardId ?? "");
  const files = useCardFiles(itemId, workspaceId);
  const activity = useCardActivity(itemId, workspaceId);
  const comments = useCardComments(itemId, workspaceId);

  const boardTitle =
    fields.data?.board.title ??
    boards.data?.find((entry) => entry.id === card?.boardId)?.title ??
    "";
  const view = useMemo(
    () => (card ? toItemView(card, fieldDefinitions, boardTitle, now()) : null),
    [card, fieldDefinitions, boardTitle, now],
  );
  const statuses = useMemo(
    () => statusChoices(fieldDefinitions),
    [fieldDefinitions],
  );
  const people = useMemo(
    () => peopleChoices(fields.data?.board.members ?? []),
    [fields.data?.board.members],
  );

  return {
    state: itemScreenState({
      hasData: Boolean(card),
      isLoading: read.isLoading,
      error: read.error,
    }),
    view,
    card,
    statuses,
    people,
    /** The read failed for lack of a connection while an earlier copy is on screen. */
    offline: Boolean(card) && isOffline(read.error),
    updatedAt: read.dataUpdatedAt,
    refreshing: read.isRefetching,
    refetch: () => {
      void read.refetch();
      void fields.refetch();
      void links.refetch();
      void files.refetch();
      void activity.refetch();
      void comments.refetch();
    },
    links,
    files,
    activity,
    comments,
  };
}
