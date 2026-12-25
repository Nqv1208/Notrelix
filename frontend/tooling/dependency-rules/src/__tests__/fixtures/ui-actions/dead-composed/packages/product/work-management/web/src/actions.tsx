import { Sheet, SheetClose, SheetTrigger } from "@notrelix/ui-web";
import { Pill, Toolbar } from "./parts";

export function DeadComposed() {
  const shared = <button type="button">dead: also rendered loose</button>;
  const local = { label: "not the caller's props" };
  return (
    <Sheet>
      <SheetTrigger asChild>{shared}</SheetTrigger>
      <div>{shared}</div>
      <SheetClose>
        <button type="button">dead: no asChild</button>
      </SheetClose>
      <div>
        <button type="button" aria-label="dead: self-closing" />
      </div>
      <Pill>dead: wrapper without a callback</Pill>
      <Toolbar action={<button type="button">dead: prop in a div</button>} />
      <button {...local}>dead: spreads its own object</button>
    </Sheet>
  );
}
