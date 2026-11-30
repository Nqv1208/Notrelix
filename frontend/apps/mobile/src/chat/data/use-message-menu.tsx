import React, { useCallback, useMemo, useState } from "react";
import {
  chatFailureOf,
  type ChatChannelCapabilities,
  type ChatMessage,
} from "@notrelix/features-chat/core";
import { useToast, type MenuAction } from "@notrelix/ui-mobile";
import { MessageActionsSheet } from "../components/message-actions-sheet";
import { copy } from "../copy";
import { useChatHost } from "../host/host-context";
import {
  messageActionsFor,
  reactionChange,
  type MessageActions,
} from "../model/timeline-model";

export interface MessageMenuOptions {
  readonly spaceId: string;
  readonly archived: boolean;
  readonly capabilities: ChatChannelCapabilities | undefined;
  /** False inside a thread. */
  readonly allowReply: boolean;
  readonly onReply?: (message: ChatMessage) => void;
  readonly onEdit?: (message: ChatMessage) => void;
}

/**
 * What a long press on a message does: the sheet, the reaction toggle, copy,
 * pin, delete, and the same actions for a screen reader. Failed writes say so
 * in a toast; reactions roll back on their own.
 */
export function useMessageMenu(options: MessageMenuOptions) {
  const { hooks, workspaceId, viewer, nameOf, copyText } = useChatHost();
  const toast = useToast();
  const reaction = hooks.useReaction(workspaceId);
  const remove = hooks.useDeleteMessage(workspaceId, options.spaceId);
  const pin = hooks.usePinMessage(workspaceId, options.spaceId);
  const pins = hooks.usePins(workspaceId, options.spaceId);
  const [open, setOpen] = useState<ChatMessage | null>(null);

  const pinned = useMemo(
    () =>
      new Set(
        (pins.data?.pages ?? []).flatMap((page) =>
          page.items.map((entry) => entry.message.id),
        ),
      ),
    [pins.data],
  );
  const actionsOf = useCallback(
    (message: ChatMessage): MessageActions =>
      messageActionsFor(message, {
        viewerId: viewer.id,
        archived: options.archived,
        capabilities: options.capabilities,
        allowReply: options.allowReply,
        pinned: pinned.has(message.id),
      }),
    [
      viewer.id,
      options.archived,
      options.capabilities,
      options.allowReply,
      pinned,
    ],
  );

  const failed = (error: unknown) =>
    toast.show({
      message:
        chatFailureOf(error).kind === "stale"
          ? copy.actions.stale
          : copy.actions.failed,
      tone: "danger",
    });
  const toggleReaction = useCallback(
    (message: ChatMessage, emoji: string) =>
      reaction.mutate(reactionChange(message, emoji), { onError: failed }),
    [reaction.mutate],
  );
  const copyMessage = (message: ChatMessage) => {
    if (!copyText || !message.content) return;
    void Promise.resolve(copyText(message.content)).then(() =>
      toast.show({ message: copy.actions.copied }),
    );
  };

  /** The entries a screen reader gets on a message: the sheet holds the rest. */
  const rotorActionsOf = (message: ChatMessage): MenuAction[] => {
    const actions = actionsOf(message);
    const list: MenuAction[] = [];
    if (actions.reply && options.onReply)
      list.push({
        key: "reply",
        label: copy.actions.reply,
        onPress: () => options.onReply?.(message),
      });
    if (actions.copy && copyText)
      list.push({
        key: "copy",
        label: copy.actions.copy,
        onPress: () => copyMessage(message),
      });
    if (actions.edit && options.onEdit)
      list.push({
        key: "edit",
        label: copy.actions.edit,
        onPress: () => options.onEdit?.(message),
      });
    if (Object.values(actions).some(Boolean))
      list.push({
        key: "more",
        label: "Thêm thao tác",
        onPress: () => setOpen(message),
      });
    return list;
  };

  const sheet = (
    <MessageActionsSheet
      message={open}
      authorName={open ? nameOf(open.authorId) : ""}
      actions={
        open
          ? actionsOf(open)
          : {
              react: false,
              reply: false,
              copy: false,
              pin: false,
              unpin: false,
              edit: false,
              remove: false,
            }
      }
      canCopy={copyText !== undefined}
      onClose={() => setOpen(null)}
      onReact={toggleReaction}
      onReply={(message) => options.onReply?.(message)}
      onCopy={copyMessage}
      onPin={(message, pinNow) =>
        pin.mutate(
          { messageId: message.id, pinned: pinNow },
          { onError: failed },
        )
      }
      onEdit={(message) => options.onEdit?.(message)}
      onDelete={(message) =>
        remove.mutate(
          { messageId: message.id, expectedVersion: message.version },
          { onError: failed },
        )
      }
    />
  );

  return {
    sheet,
    openMenu: setOpen,
    actionsOf,
    rotorActionsOf,
    toggleReaction,
  };
}
