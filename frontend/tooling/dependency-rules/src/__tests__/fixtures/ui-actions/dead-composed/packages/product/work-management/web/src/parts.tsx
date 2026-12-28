import type { ButtonHTMLAttributes, ReactElement } from "react";

export function Pill(props: ButtonHTMLAttributes<HTMLButtonElement>) {
  return <button type="button" {...props} />;
}

export function Toolbar({ action }: { action: ReactElement }) {
  return <div>{action}</div>;
}
