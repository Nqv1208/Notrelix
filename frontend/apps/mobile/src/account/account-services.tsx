import React, {
  createContext,
  useContext,
  useMemo,
  type ReactNode,
} from "react";
import {
  createAccountService,
  type AccountApiClient,
  type AccountEndpoints,
  type AccountService,
} from "@notrelix/features-account/core";
import {
  createNotificationsService,
  type NotificationsApiClient,
  type NotificationsEndpoints,
} from "@notrelix/features-notifications/core";

/** The two producers the account screens speak to, on the session's API client. */
export interface AccountServices {
  readonly account: AccountService;
  readonly notifications: ReturnType<typeof createNotificationsService>;
}

/** The part of the contracts client these services need. */
export interface AccountClient {
  readonly api: unknown;
  readonly endpoints: unknown;
}

const Context = createContext<AccountServices | null>(null);

export function AccountServicesProvider({
  client,
  children,
}: {
  readonly client: AccountClient;
  readonly children: ReactNode;
}): React.ReactNode {
  const services = useMemo<AccountServices>(
    () => ({
      account: createAccountService(
        client.api as AccountApiClient,
        client.endpoints as AccountEndpoints,
      ),
      notifications: createNotificationsService(
        client.api as NotificationsApiClient,
        client.endpoints as NotificationsEndpoints,
      ),
    }),
    [client],
  );
  return <Context.Provider value={services}>{children}</Context.Provider>;
}

export function useAccountServices(): AccountServices {
  const services = useContext(Context);
  if (!services)
    throw new Error("useAccountServices needs an AccountServicesProvider");
  return services;
}
