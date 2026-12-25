import {
  forwardRef,
  type ButtonHTMLAttributes,
  type ReactElement,
} from "react";
import { Sheet, SheetTrigger } from "@notrelix/ui-web";

export const Pill = forwardRef<
  HTMLButtonElement,
  ButtonHTMLAttributes<HTMLButtonElement>
>(function Pill({ className, ...props }, ref) {
  return <button ref={ref} className={className} {...props} />;
});

export function MoreSheet({ trigger }: { trigger: ReactElement }) {
  return (
    <Sheet>
      <SheetTrigger asChild>{trigger}</SheetTrigger>
    </Sheet>
  );
}
