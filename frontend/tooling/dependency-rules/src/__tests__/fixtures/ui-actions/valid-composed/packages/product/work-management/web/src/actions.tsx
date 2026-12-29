import {
  PopoverTrigger,
  Sheet,
  SheetClose,
  SheetTrigger,
} from "@notrelix/ui-web";
import { MoreSheet, Pill } from "./parts";

export function ComposedActions({ compact }: { compact: boolean }) {
  const trigger = (
    <button type="button">
      <span>Kept in a const</span>
    </button>
  );
  return (
    <Sheet>
      {compact ? (
        <SheetTrigger asChild>{trigger}</SheetTrigger>
      ) : (
        <PopoverTrigger asChild>{trigger}</PopoverTrigger>
      )}
      <PopoverTrigger asChild>
        <button type="button" aria-label="Self-closing" />
      </PopoverTrigger>
      <SheetClose asChild>
        <button type="button">Close</button>
      </SheetClose>
      <PopoverTrigger asChild>
        {compact ? <Pill>Pill trigger</Pill> : <button>Plain trigger</button>}
      </PopoverTrigger>
      <Pill onClick={() => undefined}>Pill with a callback</Pill>
      <MoreSheet trigger={<button type="button">More</button>} />
    </Sheet>
  );
}
