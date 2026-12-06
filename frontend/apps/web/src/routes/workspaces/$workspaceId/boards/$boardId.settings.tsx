import { useCallback, useState } from "react";
import { useNavigate, useParams, useSearch } from "@tanstack/react-router";
import {
  BoardSettingsPage,
  type BoardSettingsSection,
} from "@notrelix/work-management-web";
import { useCurrentUser } from "@notrelix/features-auth";
import { useFullBoard } from "@notrelix/work-management-state";
import type { BoardSettingsSearch } from "../../../../router/schemas/board-settings-search-schema";
import { BoardShareDialog } from "../../../../shell/workspace/board-share-dialog";
import { useMoveToSpace } from "../../../../shell/workspace/use-move-to-space";
import { useBoardHeaderData } from "../../../../shell/workspace/use-board-header-data";

const ROUTE = "/workspaces/$workspaceId/boards/$boardId/settings";

/**
 * "Thiết lập board": the page the board header's "Thiết lập" opens, on every
 * view. The section and the open field or view live in the address, so a
 * panel can be linked to and Back closes it.
 */
export function BoardSettingsRoutePage() {
  const { workspaceId, boardId } = useParams({ from: ROUTE });
  const search: BoardSettingsSearch = useSearch({ from: ROUTE });
  const navigate = useNavigate({ from: ROUTE });
  const { board } = useFullBoard(boardId, workspaceId);
  // Access opens the share dialog over the settings page: the reader stays where they were.
  const [shareOpen, setShareOpen] = useState(false);
  const headerData = useBoardHeaderData(workspaceId, boardId, board);
  const mover = useMoveToSpace();
  const user = useCurrentUser();

  const boardPath = `/workspaces/${workspaceId}/boards/${encodeURIComponent(boardId)}?view=${search.from ?? "kanban"}`;

  const goToBoard = useCallback(
    (options: { share?: boolean } = {}) =>
      void navigate({
        to: "/workspaces/$workspaceId/boards/$boardId",
        params: { workspaceId, boardId },
        search: {
          view: search.from ?? "kanban",
          share: options.share ? true : undefined,
        },
      }),
    [boardId, navigate, search.from, workspaceId],
  );

  const select = useCallback(
    (patch: Partial<BoardSettingsSearch>, replace = false) =>
      void navigate({
        search: (prev: BoardSettingsSearch) => ({ ...prev, ...patch }),
        replace,
      }),
    [navigate],
  );

  return (
    <>
      <BoardSettingsPage
        workspaceId={workspaceId}
        boardId={boardId}
        section={search.section}
        onSelectSection={(section: BoardSettingsSection) =>
          select({
            section,
            field: undefined,
            view: undefined,
            form: undefined,
            preview: undefined,
          })
        }
        fieldId={search.field ?? null}
        onSelectField={(field) =>
          select({ field: field ?? undefined }, field === null)
        }
        viewId={search.view ?? null}
        onSelectView={(view) =>
          select({ view: view ?? undefined }, view === null)
        }
        space={
          headerData.space
            ? {
                name: headerData.space.label ?? headerData.space.name,
                mark: {
                  initials: headerData.space.initials,
                  tone: headerData.space.markTone,
                },
              }
            : undefined
        }
        boardHref={boardPath}
        billingHref={`/workspaces/${workspaceId}/billing`}
        onMoveBoard={() =>
          mover.openForBoard({ id: boardId, name: board?.title ?? "" })
        }
        formId={search.form ?? null}
        formPreview={search.preview === true}
        user={user ? { name: user.name, email: user.email } : undefined}
        onOpenForm={(formId) =>
          select({ section: "forms", form: formId, preview: undefined })
        }
        onFormPreview={(on) => select({ preview: on ? true : undefined }, !on)}
        onCloseForm={() => select({ form: undefined, preview: undefined })}
        onOpenFormResponses={(formId) =>
          void navigate({
            to: "/workspaces/$workspaceId/boards/$boardId/forms/$formId/responses",
            params: { workspaceId, boardId, formId },
          })
        }
        onBack={() => goToBoard()}
        onOpenAccess={() => setShareOpen(true)}
        onLeave={(reason) =>
          // The board left the working set: the page that lists it names the way back.
          void navigate({
            to: "/workspaces/$workspaceId/archived-boards",
            params: { workspaceId },
            search: { tab: reason },
          })
        }
      />
      {mover.dialog}
      <BoardShareDialog
        workspaceId={workspaceId}
        boardId={boardId}
        board={board}
        open={shareOpen}
        onClose={() => setShareOpen(false)}
      />
    </>
  );
}
