import type { ShellApi, ShellPorts, ShellSessionSnapshot } from "./ports";

/**
 * Canned ports for looking at the shell on a simulator without a backend or a sign-in. Reached only in a
 * development build started with `EXPO_PUBLIC_SHELL_PREVIEW=1`; a production bundle drops it.
 */
const day = (offset: number) => {
  const d = new Date();
  d.setDate(d.getDate() + offset);
  d.setHours(12, 0, 0, 0);
  return d.toISOString();
};

const WORKSPACES = [
  { id: "ws-ma", name: "Minh An Group", memberCount: 128 },
  { id: "ws-mr", name: "Minh An Retail", memberCount: 40 },
  { id: "ws-bp", name: "Công ty Bình Phát", memberCount: 9 },
];

const ROUTES: [prefix: string, body: (path: string) => unknown][] = [
  [
    "/workspaces/ws-ma/my-work/items",
    () => ({
      items: [
        { dueAt: day(-1) },
        { dueAt: day(0) },
        { dueAt: day(0) },
        { dueAt: day(0) },
        { dueAt: day(2) },
        { dueAt: day(4) },
        { dueAt: null },
      ],
    }),
  ],
  ["/workspaces/ws-mr/my-work/items", () => ({ items: [{ dueAt: day(3) }] })],
  ["/workspaces/ws-bp/my-work/items", () => ({ items: [] })],
  [
    "/workspaces/ws-mr/home/feed",
    () => ({ replies: [], summary: { approvalsPending: 1 } }),
  ],
  [
    "/workspaces/ws-bp/home/feed",
    () => ({
      replies: [{ kind: "mention", actor: { name: "Lê Văn Bình" } }],
      summary: {},
    }),
  ],
  [
    "/workspaces/",
    (path) =>
      path.includes("/home/feed") ? { replies: [], summary: {} } : null,
  ],
];

export function createPreviewApi(): ShellApi {
  return {
    async get<T>(path: string): Promise<T> {
      const body = (): unknown => {
        if (path === "/workspaces") return WORKSPACES;
        if (path === "/inbox/summary")
          return {
            total: 8,
            perWorkspace: [
              { workspaceId: "ws-ma", unread: 5, hasMention: false },
              { workspaceId: "ws-mr", unread: 2, hasMention: false },
              { workspaceId: "ws-bp", unread: 1, hasMention: true },
            ],
          };
        if (path.endsWith("/chat/me/unread"))
          return { spaces: [{ unreadCount: 5 }, { unreadCount: 1 }] };
        if (path.includes("/spaces"))
          return {
            items: ["Công nghệ", "Kế toán", "Kinh doanh", "Nhân sự"].map(
              (name) => ({ id: name, name }),
            ),
          };
        if (path.endsWith("/members/me")) return { role: "admin" };
        if (path.includes("/command-search")) {
          return {
            work: [
              {
                id: "i1",
                key: "KT-27",
                title: "Đối chiếu sao kê ngân hàng tháng 9",
                boardId: "b1",
                boardName: "Đóng sổ tháng 10",
              },
              {
                id: "i2",
                key: "ERP-144",
                title: "Kiểm thử phân hệ công nợ — đối chiếu số liệu",
                boardId: "b2",
                boardName: "Triển khai ERP Q4",
              },
            ],
            docs: [
              {
                id: "d1",
                title: "Hướng dẫn đối chiếu sao kê",
                location: "Kế toán",
              },
            ],
            boards: [],
          };
        }
        return (
          ROUTES.find(([prefix]) => path.startsWith(prefix))?.[1](path) ?? null
        );
      };
      return body() as T;
    },
  };
}

const SIGNED_IN: ShellSessionSnapshot = {
  status: "signedIn",
  user: { id: "u1", name: "Nguyễn Thu Hà", email: "ha.nguyen@minhan.vn" },
};

export function createPreviewPorts(): ShellPorts {
  return {
    api: createPreviewApi(),
    session: {
      getSnapshot: () => SIGNED_IN,
      subscribe: () => () => {},
      signOut: async () => {},
    },
  };
}

export const SHELL_PREVIEW =
  typeof __DEV__ !== "undefined" &&
  __DEV__ &&
  process.env.EXPO_PUBLIC_SHELL_PREVIEW === "1";
