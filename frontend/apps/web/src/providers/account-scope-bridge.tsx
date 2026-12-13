import {
  type ReactNode,
  useCallback,
  useEffect,
  useLayoutEffect,
  useMemo,
  useRef,
  useState,
} from "react";
import { useQueryClient } from "@tanstack/react-query";
import {
  authQueryKeys,
  createUseBootstrapAccount,
  createUseLogout,
  useAuth,
} from "@notrelix/features-auth";
import { createAccountService } from "@notrelix/features-account";
import { useLocale } from "@notrelix/i18n";
import {
  AccountScopeProvider,
  AccountSwitchProvider,
  runSessionReset,
  type AccountSwitch,
  type AccountSwitchResult,
} from "@notrelix/query";
import { useAppRuntime } from "@notrelix/runtime-web";
import { Button, ErrorState, LoadingState } from "@notrelix/ui-web";
import { useApplicationServices } from "../composition/application-services-context";
import { en, vi } from "./account-scope-bridge.copy";

/** The router is not mounted here, so leaving for the sign-in page is a full navigation. */
const leaveForSignIn = () => window.location.assign("/sign-in");

/** The Account a person chose last, kept per person so a reload stays in it; the server keeps no such choice. */
const choiceKey = (userId: string) => `notrelix.active-account.${userId}`;

function readChoice(userId: string | null): string | null {
  if (userId === null) return null;
  try {
    return window.localStorage.getItem(choiceKey(userId)) || null;
  } catch {
    return null; // Private mode: the default Account applies.
  }
}

function writeChoice(userId: string, accountId: string | null): void {
  try {
    if (accountId === null) window.localStorage.removeItem(choiceKey(userId));
    else window.localStorage.setItem(choiceKey(userId), accountId);
  } catch {
    // Private mode: the choice lasts for this page only.
  }
}

interface Choice {
  readonly userId: string | null;
  readonly accountId: string | null;
  /** The server answered that the person is a member; a stored choice starts unverified. */
  readonly verified: boolean;
}

/**
 * Feeds the active Account scope and runs the Account-change cache transition.
 *
 * The default is the person's own Account (the `accountId` of
 * `GET /auth/bootstrap`, never `User.id`), the same on every sign-in. A person
 * in several Accounts may choose another through `useAccountSwitch()`: the
 * choice is checked against the server first (only an active member may act in
 * an Account), kept per person, and checked again after a reload. A choice that
 * no longer holds falls back to the default.
 *
 * A switch unmounts the whole tree (its route, selections, unsent drafts and
 * realtime subscriptions go with it), sends the host to the Account launcher,
 * and mounts it again under the new Account.
 *
 * A signed-in person's tree renders only once that Account is known: pending,
 * failed and "belongs to no Account" each show their own screen, because
 * `useAccountId()` throws without one. Signed-out visitors are not gated.
 */
export function AccountScopeBridge({
  children,
  navigateToSignIn = leaveForSignIn,
  navigateAfterSwitch,
}: {
  children: ReactNode;
  /** Where Sign out ends up; the host default is a full navigation to the sign-in page. */
  navigateToSignIn?: () => void;
  /** Runs while the tree is unmounted after a switch: the route of the old Account must not outlive it. */
  navigateAfterSwitch?: () => void;
}) {
  const { user } = useAuth();
  const userId = user?.id ?? null;
  const { lifecycle } = useApplicationServices();
  const { api } = useAppRuntime();
  const queryClient = useQueryClient();
  const { locale } = useLocale();
  const copy = locale === "vi" ? vi : en;

  const { useBootstrapAccount, useLogout } = useMemo(
    () => ({
      useBootstrapAccount: createUseBootstrapAccount({
        api: api.api,
        endpoints: api.endpoints,
      }),
      useLogout: createUseLogout({
        api: api.api,
        endpoints: api.endpoints,
        navigate: navigateToSignIn,
        getSearchParams: () => new URLSearchParams(window.location.search),
        onSignedOut: runSessionReset,
      }),
    }),
    [api, navigateToSignIn],
  );
  const bootstrap = useBootstrapAccount(userId);
  const logout = useLogout();
  const defaultAccountId = bootstrap.accountId;

  const [choice, setChoice] = useState<Choice>(() => ({
    userId,
    accountId: readChoice(userId),
    verified: false,
  }));
  // Another person signed in: their own choice, never the previous person's.
  if (choice.userId !== userId) {
    setChoice({ userId, accountId: readChoice(userId), verified: false });
  }
  const [switchingTo, setSwitchingTo] = useState<string | null>(null);

  const service = useMemo(
    () => createAccountService(api.api, api.endpoints),
    [api],
  );
  // The default Account needs no check: it is the one the server named.
  const chosen =
    defaultAccountId !== null &&
    choice.accountId !== null &&
    choice.accountId !== defaultAccountId
      ? choice
      : null;
  const checking = chosen !== null && !chosen.verified;
  const accountId =
    defaultAccountId === null || checking || switchingTo !== null
      ? null
      : (chosen?.accountId ?? defaultAccountId);

  // A reload keeps the stored choice only if the person is still a member there.
  useEffect(() => {
    if (!checking || chosen === null || chosen.accountId === null) return;
    const target = chosen.accountId;
    let current = true;
    service.isMemberOf(target).then(
      (member) => {
        if (!current) return;
        if (!member && userId !== null) writeChoice(userId, null);
        setChoice({
          userId,
          accountId: member ? target : null,
          verified: member,
        });
      },
      () => {
        // Unknown (offline): stay in the default Account for now and keep the choice.
        if (current) setChoice({ userId, accountId: null, verified: false });
      },
    );
    return () => {
      current = false;
    };
  }, [checking, chosen, service, userId]);

  // Two quick switches keep the last: an older answer that arrives late is dropped.
  const latestSwitch = useRef(0);
  const accountIdRef = useRef(accountId);
  accountIdRef.current = accountId;
  const switchAccount = useCallback(
    async (target: string): Promise<AccountSwitchResult> => {
      const attempt = ++latestSwitch.current;
      if (userId === null || target === accountIdRef.current) {
        return "already";
      }
      let member: boolean;
      try {
        member = await service.isMemberOf(target);
      } catch {
        return attempt === latestSwitch.current ? "unavailable" : "superseded";
      }
      if (attempt !== latestSwitch.current) return "superseded";
      if (!member) return "lost";
      writeChoice(userId, target);
      setSwitchingTo(target);
      return "switched";
    },
    [service, userId],
  );
  const accountSwitch = useMemo<AccountSwitch>(
    () => ({ switchAccount }),
    [switchAccount],
  );

  // Passive, so the unmounted tree's own cleanups (subscriptions, timers) have run: leave the old route,
  // then mount under the new Account.
  useEffect(() => {
    if (switchingTo === null) return;
    navigateAfterSwitch?.();
    setChoice({ userId, accountId: switchingTo, verified: true });
    setSwitchingTo(null);
  }, [switchingTo, navigateAfterSwitch, userId]);

  // Layout effect: runs before children subscribe their queries, so the reset
  // never wipes a fetch the new Account just started.
  useLayoutEffect(() => {
    lifecycle.prepareAccountTransition(accountId);
    // The reset drops every cached query, this person's bootstrap answer included;
    // putting it back keeps the gate open instead of reading it a second time.
    // It holds the server's default, not the Account the person chose.
    if (accountId !== null && defaultAccountId !== null && userId !== null) {
      queryClient.setQueryData(authQueryKeys.bootstrapAccount(userId), {
        accountId: defaultAccountId,
      });
    }
  }, [lifecycle, queryClient, userId, accountId, defaultAccountId]);

  if (userId === null) {
    return (
      <AccountScopeProvider accountId={null}>{children}</AccountScopeProvider>
    );
  }

  if (accountId !== null) {
    return (
      <AccountScopeProvider accountId={accountId}>
        <AccountSwitchProvider value={accountSwitch}>
          {children}
        </AccountSwitchProvider>
      </AccountScopeProvider>
    );
  }

  if (bootstrap.isFailed) {
    return (
      <div
        role="alert"
        className="h-screen w-screen flex items-center justify-center bg-background p-4"
      >
        <ErrorState
          title={copy.unavailable.title}
          description={copy.unavailable.description}
          action={
            <Button
              type="button"
              className="max-md:h-touch!"
              onClick={bootstrap.retry}
            >
              {copy.unavailable.retry}
            </Button>
          }
        />
      </div>
    );
  }

  if (bootstrap.isResolved && defaultAccountId === null) {
    return (
      <div
        role="alert"
        className="h-screen w-screen flex items-center justify-center bg-background p-4"
      >
        <ErrorState
          title={copy.noAccount.title}
          description={copy.noAccount.description}
          action={
            <div className="flex flex-wrap items-center justify-center gap-2">
              <Button
                type="button"
                className="max-md:h-touch!"
                onClick={bootstrap.retry}
              >
                {copy.noAccount.retry}
              </Button>
              <Button
                type="button"
                variant="outline"
                className="max-md:h-touch!"
                disabled={logout.isPending}
                onClick={() => logout.mutate()}
              >
                {logout.isPending
                  ? copy.noAccount.signingOut
                  : copy.noAccount.signOut}
              </Button>
            </div>
          }
        />
      </div>
    );
  }

  return (
    <div
      role="status"
      aria-live="polite"
      className="h-screen w-screen flex items-center justify-center bg-background"
    >
      <LoadingState
        title={copy.loading.title}
        description={copy.loading.description}
      />
    </div>
  );
}
