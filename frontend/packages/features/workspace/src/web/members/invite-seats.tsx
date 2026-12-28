import { cn } from "@notrelix/ui-web";
import { formatCopy } from "../shell/shell-models";
import { seatsLeft, type SeatCheck } from "./member-custom-role";
import type { WorkspaceMembersCopy } from "./workspace-members.copy";

/** The seats of the account's plan, for whoever may read them. An invitation takes no seat; joining does. */
export interface InviteSeats {
  readonly member: SeatCheck | null;
  readonly guest: SeatCheck | null;
  /** A payment is overdue past its grace: nobody new can join until it is paid. */
  readonly onHold: boolean;
  readonly billing: { readonly href: string; readonly onNavigate: () => void };
}

/** How many seats are free for the role the invitation offers, and what happens to people above that number. */
export function InviteSeatsNote({
  copy,
  seats,
  role,
  people,
}: {
  copy: WorkspaceMembersCopy["invitations"]["seats"];
  seats: InviteSeats;
  role: "member" | "guest";
  /** Addresses typed so far. */
  people: number;
}) {
  const check = seats[role];
  const left = check ? seatsLeft(check) : null;
  if (!seats.onHold && (left === null || check?.limit == null)) return null;
  const values = { left: left ?? 0, limit: check?.limit ?? 0 };
  const short = seats.onHold || left === 0 || people > (left ?? 0);
  const words = seats.onHold
    ? copy.onHold
    : left === 0
      ? copy.none[role]
      : people > (left ?? 0)
        ? copy.short[role]
        : left === 1
          ? copy.one[role]
          : copy.free[role];
  return (
    <p
      role="status"
      className={cn(
        "m-0 text-metadata",
        short ? "text-foreground" : "text-muted-foreground",
      )}
    >
      {formatCopy(words, values)}
      {short ? (
        <>
          {" "}
          <a
            href={seats.billing.href}
            onClick={(event) => {
              if (event.metaKey || event.ctrlKey || event.shiftKey) return;
              event.preventDefault();
              seats.billing.onNavigate();
            }}
            className="font-medium text-primary underline underline-offset-2 max-md:inline-flex max-md:min-h-touch max-md:items-center"
          >
            {seats.onHold ? copy.openBilling : copy.openPlans}
          </a>
        </>
      ) : null}
    </p>
  );
}
