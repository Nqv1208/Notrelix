import React from "react";

type Item = unknown;
type ListProps = {
  data?: readonly Item[];
  renderItem: (info: { item: Item; index: number }) => React.ReactNode;
  keyExtractor?: (item: Item, index: number) => string;
  ListHeaderComponent?: React.ReactNode;
  ListFooterComponent?: React.ReactNode;
  ListEmptyComponent?: React.ReactNode;
  refreshControl?: React.ReactNode;
  [prop: string]: unknown;
};

/** Test control: the imperative calls the list received, in order. */
export const flashListCalls: Array<[string, unknown]> = [];

/** Renders every item (no windowing) with its header, footer and empty parts; `ref` exposes the scroll calls. */
export const FlashList = React.forwardRef<unknown, ListProps>(
  function FlashList(
    {
      data,
      renderItem,
      keyExtractor,
      ListHeaderComponent,
      ListFooterComponent,
      ListEmptyComponent,
      refreshControl,
      ...props
    },
    ref,
  ) {
    React.useImperativeHandle(ref, () => ({
      scrollToEnd: (options?: unknown) =>
        flashListCalls.push(["scrollToEnd", options]),
      scrollToOffset: (options?: unknown) =>
        flashListCalls.push(["scrollToOffset", options]),
    }));
    const items = data ?? [];
    return React.createElement(
      "scroll-view",
      props,
      refreshControl,
      ListHeaderComponent,
      items.length === 0
        ? ListEmptyComponent
        : items.map((item, index) =>
            React.createElement(
              React.Fragment,
              { key: keyExtractor ? keyExtractor(item, index) : index },
              renderItem({ item, index }),
            ),
          ),
      ListFooterComponent,
    );
  },
);
