import { describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen } from "@testing-library/react";
import { ScrollTabs } from "../components/ui/scroll-tabs";

const items = [
  { id: "needs", label: "Needs action", count: 0 },
  { id: "mentions", label: "Mentions", count: 3 },
  { id: "assigned", label: "Assigned" },
  { id: "off", label: "Following", disabled: true },
];

describe("ScrollTabs", () => {
  it("is one row of 44 px tabs that never wrap, with the count glued to its label", () => {
    render(
      <ScrollTabs
        aria-label="Inbox"
        items={items}
        value="needs"
        onValueChange={() => undefined}
      />,
    );
    const list = screen.getByRole("tablist", { name: "Inbox" });
    expect(list.className).toContain("flex-nowrap");
    expect(list.className).toContain("overflow-x-auto");
    const tab = screen.getByRole("tab", { name: "Mentions 3" });
    expect(tab.className).toContain("min-h-touch");
    expect(tab.className).toContain("whitespace-nowrap");
    expect(tab.className).toContain("shrink-0");
    expect(screen.getAllByRole("tab")).toHaveLength(4);
  });

  it("marks the selected tab, scrolls it into view when the value changes, and rolls the tab stop", () => {
    const scrolled: string[] = [];
    Element.prototype.scrollIntoView = function scroll(this: Element) {
      scrolled.push(this.textContent ?? "");
    };
    const { rerender } = render(
      <ScrollTabs
        items={items}
        value="needs"
        onValueChange={() => undefined}
      />,
    );
    expect(
      screen
        .getByRole("tab", { name: /Needs action/ })
        .getAttribute("aria-selected"),
    ).toBe("true");
    expect(
      screen.getByRole("tab", { name: /Mentions/ }).getAttribute("tabindex"),
    ).toBe("-1");
    rerender(
      <ScrollTabs
        items={items}
        value="assigned"
        onValueChange={() => undefined}
      />,
    );
    expect(scrolled.at(-1)).toBe("Assigned");
  });

  it("selects with the arrow keys, skips a disabled tab and wraps around", () => {
    const onValueChange = vi.fn();
    render(
      <ScrollTabs
        items={items}
        value="assigned"
        onValueChange={onValueChange}
      />,
    );
    const list = screen.getByRole("tablist");
    fireEvent.keyDown(list, { key: "ArrowRight" });
    expect(onValueChange).toHaveBeenLastCalledWith("needs");
    fireEvent.keyDown(list, { key: "ArrowLeft" });
    expect(onValueChange).toHaveBeenLastCalledWith("mentions");
    fireEvent.keyDown(list, { key: "Home" });
    expect(onValueChange).toHaveBeenLastCalledWith("needs");
    fireEvent.keyDown(list, { key: "End" });
    expect(onValueChange).toHaveBeenLastCalledWith("assigned");
  });
});
