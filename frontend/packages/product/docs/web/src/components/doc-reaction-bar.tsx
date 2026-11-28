import { useState } from "react";
import { SmilePlus } from "lucide-react";
import { COMMENT_REACTION_PALETTE } from "@notrelix/docs-core";
import { Popover, PopoverContent, PopoverTrigger, cn } from "@notrelix/ui-web";
import { fillDocCopy, type DocPageCopy } from "./doc-page.copy";
import type { DocCommentReactionView } from "./doc-page-models";

const CHIP =
  "inline-flex h-6 items-center gap-1 rounded-full border px-2 text-crumb leading-[1.45] outline-none focus-visible:ring-2 focus-visible:ring-focus-ring aria-disabled:cursor-default";

/**
 * The emoji chips of a page comment and, for someone who may comment, the
 * button that opens the six-emoji palette (UC-COL-A11). A chip is a toggle:
 * `aria-pressed` says whether the viewer chose it, and its title names who
 * did. Without `onToggle` the chips stay readable and inert.
 */
export function DocReactionBar({
  copy,
  reactions,
  onToggle,
}: {
  copy: DocPageCopy;
  reactions: readonly DocCommentReactionView[];
  onToggle?: (emoji: string, on: boolean) => void;
}) {
  const c = copy.comments;
  const [open, setOpen] = useState(false);
  const held = (emoji: string) =>
    reactions.some((reaction) => reaction.emoji === emoji && reaction.mine);
  if (reactions.length === 0 && !onToggle) return null;

  return (
    <div
      role="group"
      aria-label={c.reactions}
      className="mt-1 flex flex-wrap items-center gap-1"
    >
      {reactions.map((reaction) => (
        <button
          key={reaction.emoji}
          type="button"
          aria-pressed={reaction.mine}
          aria-disabled={onToggle ? undefined : true}
          aria-label={fillDocCopy(reaction.mine ? c.reactionMine : c.reaction, {
            emoji: reaction.emoji,
            count: reaction.count,
          })}
          title={fillDocCopy(c.reactedBy, { names: reaction.names.join(", ") })}
          onClick={() => onToggle?.(reaction.emoji, !reaction.mine)}
          className={cn(
            CHIP,
            reaction.mine
              ? "border-primary bg-state-selected text-foreground"
              : "border-line bg-transparent text-muted-foreground hover:bg-state-hover-strong",
          )}
        >
          <span aria-hidden="true">{reaction.emoji}</span>
          <span aria-hidden="true">{reaction.count}</span>
        </button>
      ))}
      {onToggle ? (
        <Popover open={open} onOpenChange={setOpen}>
          <PopoverTrigger asChild>
            <button
              type="button"
              aria-label={c.addReaction}
              title={c.addReaction}
              className={cn(
                CHIP,
                "border-transparent bg-transparent px-1.5 text-meta-foreground hover:bg-state-hover-strong hover:text-foreground",
              )}
            >
              <SmilePlus aria-hidden="true" className="size-3.5" />
            </button>
          </PopoverTrigger>
          <PopoverContent align="start" className="flex w-auto gap-1 p-1.5">
            {COMMENT_REACTION_PALETTE.map((emoji) => (
              <button
                key={emoji}
                type="button"
                aria-pressed={held(emoji)}
                aria-label={fillDocCopy(c.pickReaction, { emoji })}
                onClick={() => {
                  onToggle(emoji, !held(emoji));
                  setOpen(false);
                }}
                className={cn(
                  "grid size-8 place-items-center rounded-md border-0 text-base outline-none hover:bg-state-hover-strong focus-visible:ring-2 focus-visible:ring-focus-ring",
                  held(emoji) ? "bg-state-selected" : "bg-transparent",
                )}
              >
                {emoji}
              </button>
            ))}
          </PopoverContent>
        </Popover>
      ) : null}
    </div>
  );
}
