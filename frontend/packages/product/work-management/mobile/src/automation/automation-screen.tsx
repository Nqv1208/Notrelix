import React, { useCallback, useMemo, useState } from "react";
import { Pressable, RefreshControl, ScrollView, View } from "react-native";
import {
  Banner,
  Button,
  EmptyState,
  ErrorState,
  Pill,
  SegmentedControl,
  Sheet,
  Text,
  useTheme,
} from "@notrelix/ui-mobile";
import type {
  WorkspaceAutomationRuleDto,
  WorkspaceAutomationRunDto,
} from "@notrelix/work-management-core";
import { useWorkspaceAutomations } from "@notrelix/work-management-state";
import { RowsSkeleton, SectionLabel } from "../components/states";
import { useWorkHost } from "../host/work-host";
import { automationCopy as t } from "./copy";
import {
  disabledReasonText,
  fill,
  filterRuns,
  newestFirst,
  ruleSentence,
  runExplanation,
  runResult,
  runTime,
  splitRules,
  writeFailureText,
  type AutomationRunFilter,
  type ResultTone,
} from "./model";

export interface AutomationScreenProps {
  readonly boardId: string;
  /** Leaves the Automation screens for the board. */
  readonly onBack: () => void;
  /** Rules are written on the web: opens the board's rules there. */
  readonly onOpenOnWeb?: () => void;
  /** Shown above the title (the app's root header). */
  readonly header?: React.ReactNode;
}

type View_ =
  | { readonly kind: "list" }
  | { readonly kind: "rule"; readonly ruleId: string }
  | { readonly kind: "run"; readonly ruleId: string; readonly runId: string };

const PILL_TONE = {
  success: "success",
  danger: "danger",
  neutral: "neutral",
  info: "info",
} as const satisfies Record<ResultTone, string>;

function BackBar({
  label,
  onPress,
}: {
  readonly label: string;
  readonly onPress: () => void;
}): React.ReactNode {
  const theme = useTheme();
  return (
    <Pressable
      accessibilityRole="button"
      accessibilityLabel={`${t.back}, ${label}`}
      onPress={onPress}
      style={{
        minHeight: 44,
        justifyContent: "center",
        paddingHorizontal: theme.spacing[4],
      }}
    >
      <Text variant="body" tone="accent">
        {`‹ ${label}`}
      </Text>
    </Pressable>
  );
}

/** A rule's on/off control: a switch that names its rule and says why it cannot be turned on. */
function RuleSwitch({
  rule,
  disabled,
  onChange,
}: {
  readonly rule: WorkspaceAutomationRuleDto;
  readonly disabled: boolean;
  readonly onChange: (next: boolean) => void;
}): React.ReactNode {
  const theme = useTheme();
  // A rule the platform stopped needs its cause fixed first: the switch stays off and says so.
  const blocked = !rule.enabled && Boolean(rule.disabledReason);
  const label = rule.enabled
    ? fill(t.switchOn, { name: rule.name })
    : fill(blocked ? t.switchBlocked : t.switchOff, { name: rule.name });
  const off = disabled || blocked;
  return (
    <Pressable
      accessibilityRole="switch"
      accessibilityLabel={label}
      accessibilityState={{ checked: rule.enabled, disabled: off }}
      onPress={off ? undefined : () => onChange(!rule.enabled)}
      hitSlop={8}
      style={{
        width: 52,
        minHeight: 44,
        alignItems: "center",
        justifyContent: "center",
      }}
    >
      <View
        style={{
          width: 44,
          height: 26,
          borderRadius: 13,
          padding: 2,
          justifyContent: "center",
          alignItems: rule.enabled ? "flex-end" : "flex-start",
          backgroundColor: rule.enabled
            ? theme.colors.accent
            : theme.colors.lineStrong,
          opacity: off ? 0.5 : 1,
        }}
      >
        <View
          style={{
            width: 22,
            height: 22,
            borderRadius: 11,
            backgroundColor: theme.colors.raised,
          }}
        />
      </View>
    </Pressable>
  );
}

/** "Quy tắc" screens of the phone: read the rules, switch them, read the run log. Editing stays on the web. */
export function AutomationScreen({
  boardId,
  onBack,
  onOpenOnWeb,
  header,
}: AutomationScreenProps): React.ReactNode {
  const theme = useTheme();
  const { workspaceId } = useWorkHost();
  const automations = useWorkspaceAutomations(workspaceId, boardId);
  const [view, setView] = useState<View_>({ kind: "list" });
  const [confirmOff, setConfirmOff] =
    useState<WorkspaceAutomationRuleDto | null>(null);
  const [message, setMessage] = useState<string | null>(null);
  const [filter, setFilter] = useState<AutomationRunFilter>("all");

  const { rules } = automations;
  // A failed re-read that still holds the earlier answer is the offline read: switches stay off.
  const offline = automations.isError && rules.length > 0;
  const rule =
    view.kind === "list" ? null : rules.find((r) => r.id === view.ruleId);

  const openRule = useCallback(
    (ruleId: string) => {
      automations.openRuns(ruleId);
      setFilter("all");
      setView({ kind: "rule", ruleId });
    },
    [automations],
  );

  const change = useCallback(
    async (target: WorkspaceAutomationRuleDto, enabled: boolean) => {
      setMessage(null);
      const result = await automations.setEnabled(target.id, enabled);
      if (!result.ok) setMessage(writeFailureText(result.reason));
    },
    [automations],
  );

  const onSwitch = (target: WorkspaceAutomationRuleDto, next: boolean) => {
    if (next) void change(target, true);
    else setConfirmOff(target);
  };

  const sections = useMemo(() => splitRules(rules), [rules]);
  const runs = useMemo(() => newestFirst(automations.runs), [automations.runs]);

  const sheet = (
    <Sheet
      visible={confirmOff !== null}
      onClose={() => setConfirmOff(null)}
      title={confirmOff ? fill(t.offSheetTitle, { name: confirmOff.name }) : ""}
      closeLabel={t.closeSheet}
    >
      <View style={{ gap: theme.spacing[3], padding: theme.spacing[4] }}>
        <Text variant="body">{t.offSheetKept}</Text>
        <Text variant="body" tone="muted">
          {t.offSheetStops}
        </Text>
        <View style={{ flexDirection: "row", gap: theme.spacing[3] }}>
          <View style={{ flex: 1 }}>
            <Button
              title={t.cancel}
              variant="secondary"
              onPress={() => setConfirmOff(null)}
            />
          </View>
          <View style={{ flex: 1 }}>
            <Button
              title={t.disable}
              variant="danger"
              onPress={() => {
                const target = confirmOff;
                setConfirmOff(null);
                if (target) void change(target, false);
              }}
            />
          </View>
        </View>
      </View>
    </Sheet>
  );

  const states = (
    <>
      {automations.forbidden ? (
        <EmptyState title={t.forbidden} />
      ) : automations.isLoading ? (
        <RowsSkeleton />
      ) : automations.isError && rules.length === 0 ? (
        <ErrorState
          title={t.loadError}
          onRetry={() => void automations.refetch()}
          retryLabel={t.retry}
        />
      ) : null}
      {offline ? <Banner message={t.offline} tone="offline" /> : null}
      {message ? <Banner message={message} tone="warning" /> : null}
    </>
  );

  if (view.kind === "run") {
    const run = runs.find((r) => r.id === view.runId);
    return (
      <View style={{ flex: 1, backgroundColor: theme.colors.canvas }}>
        {header}
        <BackBar
          label={t.backToRule}
          onPress={() => setView({ kind: "rule", ruleId: view.ruleId })}
        />
        <ScrollView
          contentContainerStyle={{
            padding: theme.spacing[4],
            gap: theme.spacing[4],
          }}
        >
          {rule ? <Text variant="page-title">{rule.name}</Text> : null}
          {run ? <RunDetail run={run} /> : <EmptyState title={t.noRuns} />}
        </ScrollView>
      </View>
    );
  }

  if (view.kind === "rule" && rule) {
    const shown = filterRuns(runs, filter);
    const sentence = ruleSentence(rule);
    const failed = filterRuns(runs, "failed").length;
    const skipped = filterRuns(runs, "skipped").length;
    return (
      <View style={{ flex: 1, backgroundColor: theme.colors.canvas }}>
        {header}
        <BackBar
          label={t.backToRules}
          onPress={() => setView({ kind: "list" })}
        />
        <ScrollView
          contentContainerStyle={{
            padding: theme.spacing[4],
            gap: theme.spacing[4],
          }}
          refreshControl={
            <RefreshControl
              refreshing={false}
              onRefresh={() => automations.reloadRuns()}
            />
          }
        >
          <View style={{ gap: theme.spacing[2] }}>
            <Text variant="page-title">{rule.name}</Text>
            <View
              style={{
                flexDirection: "row",
                gap: theme.spacing[2],
                flexWrap: "wrap",
              }}
            >
              <Pill
                label={rule.enabled ? t.running : t.paused}
                tone={rule.enabled ? "success" : "warning"}
              />
              {failed > 0 ? (
                <Pill label={`${t.result.failed} ${failed}`} tone="danger" />
              ) : null}
            </View>
            {!rule.enabled && rule.disabledReason ? (
              <Text variant="body" tone="warning">
                {disabledReasonText(rule.disabledReason)}
              </Text>
            ) : null}
          </View>
          <View
            accessibilityLabel="Quy tắc đọc như một câu"
            style={{
              gap: theme.spacing[3],
              padding: theme.spacing[4],
              borderRadius: theme.radius.lg,
              backgroundColor: theme.colors.raised,
              borderWidth: theme.borderWidth.control,
              borderColor: theme.colors.line,
            }}
          >
            <Text variant="label" tone="muted">
              {t.when}
            </Text>
            <Text variant="body">{sentence.when}</Text>
            <Text variant="label" tone="muted">
              {t.then}
            </Text>
            {sentence.then.map((step, index) => (
              <Text key={index} variant="body">{`${index + 1}. ${step}`}</Text>
            ))}
            <Text
              variant="caption"
              tone="muted"
            >{`${t.version} ${rule.version}`}</Text>
          </View>
          <View style={{ gap: theme.spacing[3] }}>
            <Text variant="section-heading">{t.recentRuns}</Text>
            {automations.runsLoading ? (
              <RowsSkeleton rows={3} />
            ) : automations.runsError ? (
              <ErrorState
                title={t.runsError}
                onRetry={() => automations.reloadRuns()}
                retryLabel={t.retry}
              />
            ) : runs.length === 0 ? (
              <Text variant="body" tone="muted">
                {t.noRuns}
              </Text>
            ) : (
              <>
                <SegmentedControl
                  accessibilityLabel={t.runsFilter}
                  value={filter}
                  onChange={setFilter}
                  options={[
                    { value: "all", label: `${t.filterAll} ${runs.length}` },
                    { value: "failed", label: `${t.filterFailed} ${failed}` },
                    {
                      value: "skipped",
                      label: `${t.filterSkipped} ${skipped}`,
                    },
                  ]}
                />
                {shown.length === 0 ? (
                  <Text variant="body" tone="muted">
                    {t.noMatch}
                  </Text>
                ) : (
                  shown.map((run) => {
                    const result = runResult(run);
                    return (
                      <Pressable
                        key={run.id}
                        accessibilityRole="button"
                        accessibilityLabel={`${runTime(run.createdAt)}, ${result.label}`}
                        onPress={() =>
                          setView({
                            kind: "run",
                            ruleId: rule.id,
                            runId: run.id,
                          })
                        }
                        style={{
                          minHeight: 44,
                          gap: 4,
                          paddingVertical: theme.spacing[2],
                        }}
                      >
                        <View
                          style={{
                            flexDirection: "row",
                            justifyContent: "space-between",
                            alignItems: "center",
                          }}
                        >
                          <Text variant="body">{runTime(run.createdAt)}</Text>
                          <Pill
                            label={result.label}
                            tone={PILL_TONE[result.tone]}
                          />
                        </View>
                        {run.ruleVersion !== null ? (
                          <Text variant="caption" tone="muted">
                            {fill(t.runVersion, {
                              version: String(run.ruleVersion),
                            })}
                          </Text>
                        ) : null}
                      </Pressable>
                    );
                  })
                )}
              </>
            )}
          </View>
          {states}
          <View style={{ gap: theme.spacing[2] }}>
            <Button
              title={rule.enabled ? t.turnOff : t.turnOn}
              variant={rule.enabled ? "secondary" : "primary"}
              disabled={
                offline || (!rule.enabled && Boolean(rule.disabledReason))
              }
              onPress={() => onSwitch(rule, !rule.enabled)}
            />
            {onOpenOnWeb ? (
              <Button
                title={t.editOnWeb}
                variant="ghost"
                onPress={onOpenOnWeb}
              />
            ) : null}
          </View>
        </ScrollView>
        {sheet}
      </View>
    );
  }

  return (
    <View style={{ flex: 1, backgroundColor: theme.colors.canvas }}>
      {header}
      <BackBar label={t.back} onPress={onBack} />
      <ScrollView
        contentContainerStyle={{ paddingBottom: theme.spacing[6] }}
        refreshControl={
          <RefreshControl
            refreshing={false}
            onRefresh={() => void automations.refetch()}
          />
        }
      >
        <View style={{ padding: theme.spacing[4], gap: theme.spacing[1] }}>
          <Text variant="page-title">{t.title}</Text>
          <Text variant="caption" tone="muted">
            {t.subtitle}
          </Text>
        </View>
        {states}
        {!automations.isLoading &&
        !automations.forbidden &&
        rules.length === 0 &&
        !automations.isError ? (
          <EmptyState title={t.noRules} description={t.noRulesBody} />
        ) : null}
        {(
          [
            [t.running, sections.running],
            [t.paused, sections.paused],
          ] as const
        ).map(([title, list]) =>
          list.length === 0 ? null : (
            <View key={title}>
              <SectionLabel title={title} count={list.length} />
              {list.map((item) => (
                <RuleRow
                  key={item.id}
                  rule={item}
                  disabled={offline}
                  onOpen={() => openRule(item.id)}
                  onSwitch={(next) => onSwitch(item, next)}
                />
              ))}
            </View>
          ),
        )}
      </ScrollView>
      {sheet}
    </View>
  );
}

function RuleRow({
  rule,
  disabled,
  onOpen,
  onSwitch,
}: {
  readonly rule: WorkspaceAutomationRuleDto;
  readonly disabled: boolean;
  readonly onOpen: () => void;
  readonly onSwitch: (next: boolean) => void;
}): React.ReactNode {
  const theme = useTheme();
  const sentence = ruleSentence(rule);
  return (
    <View
      style={{
        flexDirection: "row",
        alignItems: "center",
        paddingLeft: theme.spacing[4],
        paddingRight: theme.spacing[2],
        borderBottomWidth: theme.borderWidth.control,
        borderBottomColor: theme.colors.line,
      }}
    >
      <Pressable
        accessibilityRole="button"
        accessibilityLabel={rule.name}
        onPress={onOpen}
        style={{
          flex: 1,
          minHeight: 64,
          paddingVertical: theme.spacing[3],
          gap: 2,
        }}
      >
        <Text variant="list-title">{rule.name}</Text>
        <Text variant="caption" tone="muted" numberOfLines={2}>
          {`${t.when} ${sentence.when}`}
        </Text>
        {!rule.enabled && rule.disabledReason ? (
          <Text variant="caption" tone="warning" numberOfLines={2}>
            {disabledReasonText(rule.disabledReason)}
          </Text>
        ) : null}
      </Pressable>
      <RuleSwitch rule={rule} disabled={disabled} onChange={onSwitch} />
    </View>
  );
}

function RunDetail({
  run,
}: {
  readonly run: WorkspaceAutomationRunDto;
}): React.ReactNode {
  const theme = useTheme();
  const result = runResult(run);
  const why = runExplanation(run);
  return (
    <>
      <View
        style={{
          flexDirection: "row",
          gap: theme.spacing[2],
          alignItems: "center",
        }}
      >
        <Pill label={result.label} tone={PILL_TONE[result.tone]} />
        <Text variant="body" tone="muted">
          {runTime(run.createdAt)}
        </Text>
      </View>
      {why ? <Text variant="body">{why}</Text> : null}
      {run.steps.length > 0 ? (
        <View style={{ gap: theme.spacing[3] }}>
          <Text variant="section-heading">{t.steps}</Text>
          {run.steps.map((step) => (
            <View key={step.index} style={{ gap: 2 }}>
              <Text variant="body">
                {fill(t.stepNumber, {
                  n: String(step.index + 1),
                  what: t.actions[step.type] ?? t.actionOther,
                })}
              </Text>
              <Text
                variant="caption"
                tone={
                  step.status === "failed"
                    ? "danger"
                    : step.status === "succeeded"
                      ? "success"
                      : "muted"
                }
              >
                {step.status === "succeeded"
                  ? t.stepOk
                  : step.status === "failed"
                    ? t.stepFailed
                    : t.stepNotRun}
              </Text>
            </View>
          ))}
        </View>
      ) : null}
      {run.attempts > 1 ? (
        <Text
          variant="caption"
          tone="muted"
        >{`${t.attempts}: ${run.attempts}`}</Text>
      ) : null}
    </>
  );
}
