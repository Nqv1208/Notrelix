/**
 * Copy of the workspace automation rules in the board settings, vi and en. It
 * is the `automations.rules` part of the board settings copy (one catalog,
 * `board-settings`). Placeholders use the catalog `{{name}}` form.
 */
export const workspaceRulesEn = {
  title: "Automations",
  intro:
    "A rule does steps for you when something happens on this board: one trigger, optional conditions and up to five actions that run in order on the item that triggered it. It runs with the permission of the person who last saved it.",
  scope: "Applies to this board",
  create: "New rule",
  loading: "Loading the rules",
  error: "The rules could not be loaded.",
  retry: "Try again",
  forbidden: {
    title: "Only board managers manage automations",
    body: "Ask a manager of this board or a workspace admin to create or change a rule.",
  },
  empty: "No rule yet.",
  running: "Running",
  off: "Off",
  toggle: "Turn on the rule {{name}}",
  line: "When {{trigger}}{{conditions}}, {{actions}}",
  ifPart: " and {{conditions}}",
  andJoin: " and ",
  orJoin: " or ",
  thenJoin: ", then ",
  triggers: {
    ItemCreated: "an item is created",
    ItemAssigned: "a person is assigned to an item",
    ItemMovedToGroup: "an item is moved to a group",
    ScheduleTrigger: "a schedule is due",
    Manual: "a person runs it on an item",
  },
  triggerMovedTo: "an item is moved to {{group}}",
  triggerScheduleDaily: "it is {{time}} every day ({{zone}})",
  triggerScheduleWeekly: "it is {{time}} on {{days}} ({{zone}})",
  nextRun: "Next run: {{when}}",
  conditionLabels: {
    group: "the item is in {{group}}",
    status: "its status is {{status}}",
    field: "{{field}} is {{value}}",
    actor: "{{person}} did it",
    team: "someone in {{team}} did it",
    elapsedCreated: "it was created at least {{days}} days ago",
    elapsedDue: "it is not done and was due at least {{days}} days ago",
  },
  actionLabels: {
    MoveItem: "move it to {{group}}",
    ChangeStatus: "set its status to {{status}}",
    AssignPerson: "assign {{person}}",
    UpdateField: "set {{field}} to {{value}}",
    NotifyMember: "notify {{person}}",
    SendEmail: "email {{person}}",
  },
  unknown: "something that no longer exists",
  version: "Version {{version}}",
  runsAs: "Runs as {{person}}",
  disabledBy: "Turned off by the system: {{reason}}",
  disabledReasons: {
    executorRemoved:
      "the person this rule runs as was removed from the workspace. Save the rule again to run it as yourself, then turn it on.",
    executorSuspended:
      "the person this rule runs as was suspended. Save the rule again to run it as yourself, then turn it on.",
    executorDemoted:
      "the person this rule runs as lost the role it needs. Save the rule again to run it as yourself, then turn it on.",
    executorForbidden:
      "the person this rule runs as can no longer do what an action needs. Save the rule again to run it as yourself, then turn it on.",
    targetGone:
      "something the rule points at no longer exists or can no longer be seen by the person it runs as.",
    noExecutor:
      "the rule has no person to run as and cannot run. Create it again.",
    boardArchived:
      "the board this rule belongs to was archived. It turns on again when the board is restored.",
    repeatedFailures:
      "its last {{count}} runs all failed. Fix the cause, then turn it on again.",
  },
  edit: "Edit",
  editName: "Edit the rule {{name}}",
  delete: "Delete",
  deleteName: "Delete the rule {{name}}",
  confirmOff: {
    title: "Turn this rule off?",
    body: "It stops now: no later event starts it. Runs already started finish, and its history stays readable.",
    confirm: "Turn off",
    cancel: "Keep it on",
  },
  confirmDelete: {
    title: "Delete this rule?",
    body: "It stops now and leaves the list. Runs already started finish, and its history stays readable for 90 days.",
    confirm: "Delete rule",
    cancel: "Keep it",
  },
  form: {
    title: "New rule",
    editTitle: "Edit rule",
    startFrom: "Start from",
    startBlank: "A blank rule",
    templates: {
      assignedNotify: {
        name: "Tell someone when a card is assigned",
        message: "A card was assigned.",
      },
      createdMove: { name: "Move new cards to a group" },
      createdAssign: { name: "Give new cards to a person" },
      movedStatus: {
        name: "Set the status when a card changes group",
      },
      movedEmail: {
        name: "Email someone when a card changes group",
      },
      overdueNotify: {
        name: "Remind about overdue cards every day",
        message: "A card is overdue.",
      },
    },
    name: "Rule name",
    namePlaceholder: "For example: Hand a done task to the reviewer",
    trigger: "When",
    triggerGroup: "Moved to the group",
    schedule: {
      group: "Schedule",
      time: "Time (24-hour)",
      timeInvalid: "Write the time as hours and minutes, for example 09:00.",
      zone: "Time zone",
      zoneNames: {
        "Asia/Ho_Chi_Minh": "(GMT+7) Hanoi",
        "Asia/Singapore": "(GMT+8) Singapore",
      } as Readonly<Record<string, string>>,
      seasons:
        "The time follows the zone's own clock, daylight saving included.",
      repeat: "Repeat",
      daily: "Every day",
      weekly: "Every week",
      days: "Days that run",
      daysNone: "Choose at least one day.",
      dayShort: {
        mon: "Mo",
        tue: "Tu",
        wed: "We",
        thu: "Th",
        fri: "Fr",
        sat: "Sa",
        sun: "Su",
      },
      dayLong: {
        mon: "Monday",
        tue: "Tuesday",
        wed: "Wednesday",
        thu: "Thursday",
        fri: "Friday",
        sat: "Saturday",
        sun: "Sunday",
      },
      missed: "If the hour is missed",
      catchUp: "Run once to catch up",
      catchUpHint:
        "Runs once when the system is back, never once per missed run.",
      skip: "Skip that run",
      skipHint: "Waits until the next scheduled time.",
      nextRun: "Next run: {{when}}",
      nextRunNone:
        "The next run shows here once the time and days are complete.",
    },
    conditionsTitle: "Only if",
    conditionsNone: "No condition: the rule runs every time.",
    addCondition: "Add condition",
    conditionTypes: {
      group: "The item is in the group",
      status: "The status is",
      field: "A field equals",
      actor: "The person who did it is",
      team: "The person who did it is in the team",
      elapsed: "Time has passed",
    },
    match: "Match",
    matchAll: "All conditions",
    matchAny: "Any condition",
    addGroup: "Group",
    noPersonOnSchedule:
      "A scheduled rule has no person who caused it. Remove this condition to save.",
    groupTitle: "Group {{index}}",
    team: "Team",
    since: "Since",
    sinceCreated: "the item was created",
    sinceDue: "the item was due (not done yet)",
    days: "Days",
    actionsTitle: "Then, in this order",
    addAction: "Add action",
    actionLimit: "A rule runs at most 5 actions.",
    errors: {
      name: "The server did not accept the name. Give the rule a name of up to 160 characters.",
      trigger:
        "The server did not accept the trigger. Choose the trigger again.",
      triggerUnavailable:
        "This trigger cannot run yet, so the rule was not saved. Choose another trigger.",
      schedule:
        "The server did not accept this schedule, so the rule was not saved. Check the time, the zone and the days, then save again.",
      actionUnavailable:
        "One of these actions cannot run yet, so the rule was not saved. Remove it or choose another action.",
      conditions:
        "The server did not accept the conditions. Each one must name something that exists on this board.",
      actions:
        "The server did not accept the actions. Each one must name something that exists on this board.",
      secret:
        "A rule cannot hold a password, token or key. Remove it from the actions: secrets belong in Integrations.",
    },
    action: "Action {{index}}",
    actionTypes: {
      MoveItem: "Move the item to a group",
      ChangeStatus: "Change its status",
      AssignPerson: "Assign a person",
      UpdateField: "Set a field",
      NotifyMember: "Notify a person in the app",
      SendEmail: "Send an email to a person",
    },
    group: "Group",
    status: "Status",
    person: "Person",
    field: "Field",
    value: "Value",
    checked: "Checked",
    unchecked: "Unchecked",
    conflict: {
      title: "This rule was changed by someone else.",
      body: "It is now at version {{version}} and your changes were not saved. Reload to start again from their version.",
      reload: "Reload the rule",
    },
    message: "Message (optional)",
    subject: "Subject",
    body: "Text (optional)",
    moveUp: "Move action {{index}} up",
    moveDown: "Move action {{index}} down",
    remove: "Remove action {{index}}",
    removeCondition: "Remove condition {{index}}",
    choose: "Choose",
    submit: "Create rule",
    save: "Save changes",
    cancel: "Cancel",
    hint: "A new rule is off until you turn it on. Saving an edit creates a new version: runs already started finish on the old one.",
  },
  history: {
    show: "Run history",
    hide: "Hide the run history",
    loading: "Loading the runs",
    error: "The runs could not be loaded.",
    empty: "This rule has not run yet.",
    note: "The run log shows what ran. It is not the audit log of who changed the rule.",
    attempts: "{{count}} attempts",
    retrying: "Retrying, attempt {{count}}",
    failureClass: {
      target_gone: "Failed: what the rule points at no longer exists.",
      permission_revoked:
        "Failed: the person the rule runs as lost the permission it needs. The rule was turned off.",
      invalid_configuration:
        "Failed: the rule or the event could not be run as written.",
      rule_inactive: "Failed: the rule was off when this run started.",
      target_rejected: "Failed: the target or the provider refused the action.",
      outcome_unknown:
        "Held: it is not known whether the provider received the action, so it was not sent again.",
      transient: "A temporary problem; it is tried again.",
    },
    version: "Version {{version}}",
    step: "Action {{index}}: {{type}}",
    stepStatus: { succeeded: "Done", failed: "Failed", "not-run": "Not run" },
    status: {
      queued: "Waiting",
      running: "Running",
      succeeded: "Succeeded",
      failed: "Failed",
      cancelled: "Cancelled",
      skipped: "Skipped",
    },
    skipReason: {
      conditions: "The conditions were not met.",
      "account.suspended": "The account is suspended, so nothing runs.",
      "automation.conditions-unevaluable":
        "The conditions could not be checked: the item is gone or the person the rule runs as can no longer see it.",
      "automation.chain-stopped":
        "A chain of rules stopped here so that rules cannot trigger each other without end.",
      "automation.rate-limited":
        "This rule started too many runs in a short time, so it paused new runs for a moment.",
      "automation.workspace-paused":
        "Automation of this workspace was paused, so this run did not start.",
    },
    rerun: "Rerun the failed step",
    rerunning: "Rerunning",
    rerunOf: "Rerun, starting at action {{step}}",
    rerunWhy: {
      "rule-off":
        "Turn the rule on again, once what failed is fixed, to rerun this step.",
      running: "A rerun of this step is already waiting or running.",
      limit: "This step was already rerun three times.",
    },
    cancel: "Cancel run",
    cancelName: "Cancel run from {{time}}",
    confirmCancel: {
      title: "Cancel this run?",
      body: "It has not started, so it ends now as cancelled and none of its actions run.",
      confirm: "Cancel run",
      cancel: "Keep it",
    },
  },
  deleted: {
    show: "Deleted rules",
    hide: "Hide the deleted rules",
    intro:
      "Rules deleted in the last 90 days. A restored rule comes back off, with its history, until you turn it on.",
    loading: "Loading the deleted rules",
    error: "The deleted rules could not be loaded.",
    empty: "No rule was deleted in the last 90 days.",
    deletedOn: "Deleted {{date}}",
    restore: "Restore",
    restoreName: "Restore the rule {{name}}",
  },
  invalid:
    "This rule cannot run: a trigger or action it uses is no longer supported. Edit it, or delete it.",
  runner: {
    change: "Change who it runs as",
    changeName: "Change who the rule {{name}} runs as",
    title: "Run this rule as",
    intro:
      "The rule acts with this person's permissions, so they must be able to edit the board and everything its actions touch.",
    label: "Person",
    choose: "Choose a person",
    save: "Change runner",
    cancel: "Cancel",
    refused:
      "That person cannot run this rule: they need permission to edit this board and what its actions touch. Choose someone else.",
    conflict:
      "This rule was changed by someone else, so nothing was saved. The list now shows the current rule; try again.",
    gone: "This rule no longer exists.",
    failed: "The change could not be saved. Try again.",
  },
  check: {
    run: "Check",
    runName: "Check the rule {{name}} before turning it on",
    loading: "Checking the rule",
    clear: "All clear: nothing would stop this rule from being turned on.",
    blocking: "These would stop the rule from being turned on:",
    warning: "Worth a look:",
    error: "The check could not be read. Try again.",
    forbidden: "You cannot check this rule.",
    gone: "This rule no longer exists.",
    retry: "Try again",
    close: "Close",
    items: {
      "invalid-configuration":
        "The rule is not valid as saved. Edit it and save it again.",
      "no-runner": "The rule has no person to run as. Choose who it runs as.",
      "runner-lost-access":
        "The person it runs as can no longer do what an action needs. Change who it runs as.",
    },
  },
  testRun: {
    open: "Test run",
    name: "Test run the rule {{name}} on a card",
    intro:
      "Pick a card to see which steps would run as if the rule's trigger fired for it. Nothing runs and nothing changes.",
    item: "Sample card",
    choose: "Choose a card",
    run: "Test",
    close: "Close",
    loading: "Testing the rule",
    outcomes: {
      "would-run": "These steps would run:",
      "conditions-not-met":
        "No step would run: this card does not meet the rule's conditions.",
      "conditions-unevaluable":
        "No step would run: the card cannot be read as the person the rule runs as.",
      blocked: "No step would run: something stops this rule.",
    },
    step: "{{type}}: {{outcome}}",
    stepOutcomes: { "would-run": "would run", "not-run": "would not run" },
    nothingChanged:
      "This was a test: no run was created and nothing was written.",
    errors: {
      forbidden: "You cannot test this rule.",
      "not-found": "This rule or card no longer exists.",
      "item-required": "Choose a card to test the rule on.",
      failed: "The test could not be read. Try again.",
    },
  },
  broken: {
    title:
      "The rule cannot be turned on: something it points at is archived or deleted.",
    item: "{{where}} points at an archived or deleted {{kind}}.",
    fix: "Edit the rule to choose another one, then turn it on again.",
    whereTrigger: "The trigger",
    whereStep: "Action {{n}}",
    whereCondition: "Condition {{n}}",
    kinds: {
      board: "board",
      group: "group",
      option: "status",
      field: "field",
      member: "person",
      person: "person",
      team: "team",
    },
  },
  page: {
    title: "Automations",
    intro:
      "Every rule of this workspace: the rules of its boards and the rules that belong to no board. A rule of the whole workspace reacts to items of any board and can call an n8n webhook or post a Slack message.",
    create: "New workspace rule",
    boardFilter: "Board",
    statusFilter: "Status",
    allBoards: "All boards",
    wholeWorkspace: "Whole workspace",
    anyStatus: "Any status",
    on: "On",
    off: "Off",
    scopeWorkspace: "Whole workspace",
    noMatch: "No rule matches these filters.",
    empty: "This workspace has no rule yet.",
    loading: "Loading the rules",
    error: "The rules could not be loaded.",
    retry: "Try again",
    overLimit: {
      title:
        "{{used}} rules are on in this account, and your plan allows {{limit}}",
      body: "All of them keep running and you can still edit them. The limit counts every workspace of the account. You can turn on another rule when fewer than {{limit}} are on.",
    },
    pause: {
      open: "Pause all automation",
      confirmTitle: "Pause all automation of this workspace?",
      confirmBody:
        "No rule starts a run until you resume. Runs that already started finish, and every rule keeps its own on or off state.",
      confirm: "Pause automation",
      cancel: "Cancel",
      pausing: "Pausing",
      bannerTitle: "Automation is paused",
      bannerBody:
        "No rule of this workspace starts a run. Runs that already started finish, and every rule keeps its own on or off state. Facts that arrive meanwhile are kept in the run history as skipped.",
      since: "Paused since {{since}}.",
      resume: "Resume automation",
      resuming: "Resuming",
      conflict:
        "Someone else paused or resumed automation first. The page was reloaded; check it and try again.",
      failed: "That did not work. Nothing changed.",
      forbidden: "Only workspace owners and admins can pause automation.",
    },
    forbidden: {
      title: "Only workspace owners and admins manage automations",
      body: "Ask an owner or an admin of this workspace to create or change a workspace rule.",
    },
    form: {
      title: "New rule for the whole workspace",
      name: "Name",
      trigger: "When",
      webhookPath: "n8n webhook path",
      webhookHint:
        "The path after the n8n webhook address, for example sales/new-item. A rule never holds a password, token or key.",
      submit: "Create rule",
      saving: "Creating",
      cancel: "Cancel",
      pathInvalid:
        "Use one or more parts of letters, digits, - or _ (up to 64 characters each), separated by /.",
      nameRequired: "Give the rule a name.",
      created: "The rule was created and is off. Turn it on when it is ready.",
      action: "Then",
      actionWebhook: "Call an n8n webhook",
      actionSlack: "Send a Slack message",
      slackConnection: "Slack connection",
      chooseConnection: "Choose a connection",
      connectionsLoading: "Loading the Slack connections",
      connectionsError: "The Slack connections could not be loaded.",
      noConnection:
        "No Slack connection can post right now. Connect Slack, or reconnect it, in Integrations.",
      openIntegrations: "Open Integrations",
      connectionRequired: "Choose the Slack connection to post with.",
      slackChannel: "Channel",
      slackChannelHint:
        "A channel name such as #general, or its ID. The connection's Slack app must be in the channel.",
      slackChannelInvalid:
        "Use a channel ID or a name of lowercase letters, digits, . - or _ (up to 80 characters), with an optional #.",
      slackText: "Message",
      slackTextHint:
        "Sent as written; @channel, @here, mentions and links in it are not active. A rule never holds a password, token or key.",
      slackTextRequired: "Write the message.",
      slackTextTooLong: "A message is at most {{max}} characters.",
      slackMessageRefused:
        "The server did not accept the channel or the message. Check both and try again.",
      slackNotFound:
        "That connection is not in this workspace any more. Choose another.",
      slackNotActive:
        "That connection is not active. Reconnect it in Integrations or choose another.",
      slackExpired:
        "That connection has expired. Reconnect it in Integrations or choose another.",
      slackNotGranted:
        "That connection was not granted permission to post messages. Reconnect it in Integrations to grant it.",
    },
    triggers: {
      ItemCreated: "An item is created on any board",
      ItemAssigned: "A person is assigned to an item on any board",
      ProviderEvent: "Something happens in a linked GitHub repository",
    },
    providerEvent: "GitHub {{repository}}: {{event}}",
    providerEvents: {
      "issue.opened": "an issue is opened",
      "issue.edited": "an issue is edited",
      "issue.closed": "an issue is closed",
      "issue.reopened": "an issue is reopened",
      "comment.created": "a comment is added to an issue",
    },
    actionWebhook: "call the n8n webhook “{{path}}”",
    actionSlack: "post a Slack message to {{channel}}",
    sentence: "{{trigger}}, {{action}}",
    otherTrigger: "A rule trigger",
  },
  feedback: {
    limit:
      "Your account has reached its plan's limit of rules that are on, so this rule was not turned on. Turn another rule off in any workspace, or upgrade the plan.",
    upgrade: "See plans",
    "too-many":
      "This workspace already has the most rules it can hold (200). Delete a rule you no longer need.",
    "restore-gone":
      "This rule can no longer be restored: it was deleted more than 90 days ago.",
    invalid:
      "The rule is not valid. Check the name, the actions and what they point at.",
    forbidden: "You cannot change this rule.",
    failed: "The change could not be saved. Try again.",
    "cancel-forbidden": "You cannot cancel this run.",
    "not-found": "This run no longer exists.",
    "not-queued":
      "This run has already started or finished, so it cannot be cancelled.",
    conflict:
      "This rule was changed by someone else, so nothing was switched. The list now shows the current rule; try again.",
    "runner-refused":
      "That person cannot run this rule: they need permission to edit this board and what its actions touch.",
    "rerun-not-rerunnable":
      "This step cannot be rerun: the run changed, or it was already rerun.",
    "rerun-rule-off": "The rule is off. Turn it on first, then rerun the step.",
    "rerun-rule-invalid":
      "The rule can no longer run: the person it runs as lost access, or what it points at is gone. Fix that first.",
    "rerun-limit": "A step can be rerun at most three times.",
    "rerun-in-progress": "A rerun of this step is already waiting or running.",
  },
} as const;

export const workspaceRulesVi: WorkspaceRulesCopy = {
  title: "Tự động hoá",
  intro:
    "Quy tắc làm thay bạn các bước khi có việc xảy ra trên board này: một điều kiện kích hoạt, các điều kiện phụ tuỳ chọn và tối đa năm hành động chạy lần lượt trên việc đã kích hoạt nó. Quy tắc chạy với quyền của người lưu nó gần nhất.",
  scope: "Áp dụng cho board này",
  create: "Quy tắc mới",
  loading: "Đang tải các quy tắc",
  error: "Không tải được các quy tắc.",
  retry: "Thử lại",
  forbidden: {
    title: "Chỉ quản lý board mới quản lý tự động hoá",
    body: "Hãy nhờ người quản lý board này hoặc quản trị viên workspace tạo hoặc đổi quy tắc.",
  },
  empty: "Chưa có quy tắc nào.",
  running: "Đang chạy",
  off: "Đang tắt",
  toggle: "Bật quy tắc {{name}}",
  line: "Khi {{trigger}}{{conditions}}, {{actions}}",
  ifPart: " và {{conditions}}",
  andJoin: " và ",
  orJoin: " hoặc ",
  thenJoin: ", rồi ",
  triggers: {
    ItemCreated: "một việc được tạo",
    ItemAssigned: "một người được giao việc",
    ItemMovedToGroup: "một việc được chuyển sang nhóm khác",
    ScheduleTrigger: "đến lịch chạy",
    Manual: "một người chạy nó trên một việc",
  },
  triggerMovedTo: "một việc được chuyển sang {{group}}",
  triggerScheduleDaily: "đến {{time}} hằng ngày ({{zone}})",
  triggerScheduleWeekly: "đến {{time}} vào {{days}} ({{zone}})",
  nextRun: "Lần chạy tới: {{when}}",
  conditionLabels: {
    group: "việc đang ở {{group}}",
    status: "trạng thái là {{status}}",
    field: "{{field}} là {{value}}",
    actor: "{{person}} thực hiện",
    team: "người thuộc {{team}} thực hiện",
    elapsedCreated: "việc đã tạo từ ít nhất {{days}} ngày",
    elapsedDue: "việc chưa xong và đã quá hạn ít nhất {{days}} ngày",
  },
  actionLabels: {
    MoveItem: "chuyển việc đó sang {{group}}",
    ChangeStatus: "đổi trạng thái sang {{status}}",
    AssignPerson: "giao cho {{person}}",
    UpdateField: "đặt {{field}} thành {{value}}",
    NotifyMember: "báo cho {{person}}",
    SendEmail: "gửi email cho {{person}}",
  },
  unknown: "một mục không còn tồn tại",
  version: "Phiên bản {{version}}",
  runsAs: "Chạy với quyền của {{person}}",
  disabledBy: "Hệ thống đã tắt: {{reason}}",
  disabledReasons: {
    executorRemoved:
      "người mà quy tắc chạy thay đã rời workspace. Lưu lại quy tắc để nó chạy với quyền của bạn, rồi bật lại.",
    executorSuspended:
      "người mà quy tắc chạy thay đang bị tạm khoá. Lưu lại quy tắc để nó chạy với quyền của bạn, rồi bật lại.",
    executorDemoted:
      "người mà quy tắc chạy thay không còn vai trò cần thiết. Lưu lại quy tắc để nó chạy với quyền của bạn, rồi bật lại.",
    executorForbidden:
      "người mà quy tắc chạy thay không còn quyền làm việc một hành động cần. Lưu lại quy tắc để nó chạy với quyền của bạn, rồi bật lại.",
    targetGone:
      "một mục mà quy tắc trỏ tới không còn tồn tại hoặc người chạy thay không còn thấy.",
    noExecutor:
      "quy tắc không có người chạy thay nên không chạy được. Hãy tạo lại.",
    boardArchived:
      "bảng mà quy tắc này thuộc về đã được lưu trữ. Quy tắc sẽ bật lại khi bảng được khôi phục.",
    repeatedFailures:
      "{{count}} lần chạy gần nhất đều thất bại. Sửa nguyên nhân rồi bật lại.",
  },
  edit: "Sửa",
  editName: "Sửa quy tắc {{name}}",
  delete: "Xoá",
  deleteName: "Xoá quy tắc {{name}}",
  confirmOff: {
    title: "Tắt quy tắc này?",
    body: "Quy tắc dừng ngay: không sự kiện nào sau đó kích hoạt nó. Các lần chạy đã bắt đầu vẫn chạy xong, lịch sử vẫn xem được.",
    confirm: "Tắt quy tắc",
    cancel: "Giữ đang bật",
  },
  confirmDelete: {
    title: "Xoá quy tắc này?",
    body: "Quy tắc dừng ngay và rời khỏi danh sách. Các lần chạy đã bắt đầu vẫn chạy xong, lịch sử còn xem được 90 ngày.",
    confirm: "Xoá quy tắc",
    cancel: "Giữ lại",
  },
  form: {
    title: "Quy tắc mới",
    editTitle: "Sửa quy tắc",
    startFrom: "Bắt đầu từ",
    startBlank: "Quy tắc trống",
    templates: {
      assignedNotify: {
        name: "Báo cho một người khi thẻ được giao",
        message: "Một thẻ vừa được giao.",
      },
      createdMove: { name: "Chuyển thẻ mới vào một nhóm" },
      createdAssign: { name: "Giao thẻ mới cho một người" },
      movedStatus: { name: "Đổi trạng thái khi thẻ đổi nhóm" },
      movedEmail: { name: "Gửi email khi thẻ đổi nhóm" },
      overdueNotify: {
        name: "Nhắc thẻ quá hạn mỗi ngày",
        message: "Có thẻ đã quá hạn.",
      },
    },
    name: "Tên quy tắc",
    namePlaceholder: "Ví dụ: Chuyển việc xong cho người duyệt",
    trigger: "Khi",
    triggerGroup: "Được chuyển sang nhóm",
    schedule: {
      group: "Lịch chạy",
      time: "Giờ (24 giờ)",
      timeInvalid: "Viết giờ và phút, ví dụ 09:00.",
      zone: "Múi giờ",
      zoneNames: {
        "Asia/Ho_Chi_Minh": "(GMT+7) Hà Nội",
        "Asia/Singapore": "(GMT+8) Singapore",
      },
      seasons: "Giờ chạy theo đồng hồ của múi giờ, kể cả khi đổi giờ mùa hè.",
      repeat: "Lặp lại",
      daily: "Hằng ngày",
      weekly: "Hằng tuần",
      days: "Các ngày chạy",
      daysNone: "Chọn ít nhất một ngày.",
      dayShort: {
        mon: "T2",
        tue: "T3",
        wed: "T4",
        thu: "T5",
        fri: "T6",
        sat: "T7",
        sun: "CN",
      },
      dayLong: {
        mon: "Thứ Hai",
        tue: "Thứ Ba",
        wed: "Thứ Tư",
        thu: "Thứ Năm",
        fri: "Thứ Sáu",
        sat: "Thứ Bảy",
        sun: "Chủ nhật",
      },
      missed: "Nếu lỡ giờ chạy",
      catchUp: "Chạy bù một lần",
      catchUpHint:
        "Chạy một lần khi hệ thống hoạt động lại, không chạy bù từng lần đã lỡ.",
      skip: "Bỏ qua lần đó",
      skipHint: "Đợi tới lần chạy theo lịch kế tiếp.",
      nextRun: "Lần chạy tới: {{when}}",
      nextRunNone: "Lần chạy tới hiện ở đây khi giờ và các ngày đã đủ.",
    },
    conditionsTitle: "Chỉ khi",
    conditionsNone: "Không có điều kiện: quy tắc chạy mọi lần.",
    addCondition: "Thêm điều kiện",
    conditionTypes: {
      group: "Việc đang ở nhóm",
      status: "Trạng thái là",
      field: "Một trường bằng",
      actor: "Người thực hiện là",
      team: "Người thực hiện thuộc nhóm người",
      elapsed: "Đã qua một khoảng thời gian",
    },
    match: "Khớp",
    matchAll: "Tất cả điều kiện",
    matchAny: "Bất kỳ điều kiện nào",
    addGroup: "Cụm điều kiện",
    noPersonOnSchedule:
      "Quy tắc theo lịch không có người gây ra. Hãy xoá điều kiện này để lưu.",
    groupTitle: "Cụm {{index}}",
    team: "Nhóm người",
    since: "Tính từ",
    sinceCreated: "lúc việc được tạo",
    sinceDue: "hạn của việc (việc chưa xong)",
    days: "Số ngày",
    actionsTitle: "Thì, theo thứ tự này",
    addAction: "Thêm hành động",
    actionLimit: "Một quy tắc chạy tối đa 5 hành động.",
    errors: {
      name: "Máy chủ không nhận tên này. Hãy đặt tên quy tắc tối đa 160 ký tự.",
      trigger: "Máy chủ không nhận điều kiện kích hoạt. Hãy chọn lại.",
      triggerUnavailable:
        "Điều kiện kích hoạt này chưa chạy được nên quy tắc chưa được lưu. Hãy chọn điều kiện khác.",
      schedule:
        "Máy chủ không nhận lịch chạy này nên quy tắc chưa được lưu. Hãy kiểm tra giờ, múi giờ và các ngày rồi lưu lại.",
      actionUnavailable:
        "Một trong các hành động này chưa chạy được nên quy tắc chưa được lưu. Hãy bỏ nó hoặc chọn hành động khác.",
      conditions:
        "Máy chủ không nhận các điều kiện. Mỗi điều kiện phải trỏ tới thứ có trên board này.",
      actions:
        "Máy chủ không nhận các hành động. Mỗi hành động phải trỏ tới thứ có trên board này.",
      secret:
        "Quy tắc không được chứa mật khẩu, token hay khoá. Hãy bỏ nó khỏi các hành động: bí mật thuộc về Tích hợp.",
    },
    action: "Hành động {{index}}",
    actionTypes: {
      MoveItem: "Chuyển việc sang một nhóm",
      ChangeStatus: "Đổi trạng thái",
      AssignPerson: "Giao cho một người",
      UpdateField: "Đặt giá trị một trường",
      NotifyMember: "Báo cho một người trong ứng dụng",
      SendEmail: "Gửi email cho một người",
    },
    group: "Nhóm",
    status: "Trạng thái",
    person: "Người",
    field: "Trường",
    value: "Giá trị",
    checked: "Đã chọn",
    unchecked: "Chưa chọn",
    conflict: {
      title: "Quy tắc này vừa được người khác sửa.",
      body: "Nó đang ở phiên bản {{version}} và thay đổi của bạn chưa được lưu. Hãy tải lại để bắt đầu từ phiên bản của họ.",
      reload: "Tải lại quy tắc",
    },
    message: "Nội dung (tuỳ chọn)",
    subject: "Tiêu đề",
    body: "Nội dung (tuỳ chọn)",
    moveUp: "Đưa hành động {{index}} lên",
    moveDown: "Đưa hành động {{index}} xuống",
    remove: "Bỏ hành động {{index}}",
    removeCondition: "Bỏ điều kiện {{index}}",
    choose: "Chọn",
    submit: "Tạo quy tắc",
    save: "Lưu thay đổi",
    cancel: "Huỷ",
    hint: "Quy tắc mới đang tắt cho đến khi bạn bật. Lưu một chỉnh sửa tạo phiên bản mới: các lần chạy đã bắt đầu vẫn chạy xong theo phiên bản cũ.",
  },
  history: {
    show: "Lịch sử chạy",
    hide: "Ẩn lịch sử chạy",
    loading: "Đang tải các lần chạy",
    error: "Không tải được các lần chạy.",
    empty: "Quy tắc này chưa chạy lần nào.",
    note: "Nhật ký chạy cho biết những gì đã chạy. Đây không phải nhật ký kiểm toán về người đã sửa quy tắc.",
    attempts: "{{count}} lần thử",
    retrying: "Đang thử lại, lần {{count}}",
    failureClass: {
      target_gone: "Thất bại: mục mà quy tắc trỏ tới không còn tồn tại.",
      permission_revoked:
        "Thất bại: người mà quy tắc chạy thay không còn quyền cần thiết. Quy tắc đã bị tắt.",
      invalid_configuration:
        "Thất bại: quy tắc hoặc sự kiện không chạy được như đã viết.",
      rule_inactive: "Thất bại: quy tắc đang tắt khi lần chạy này bắt đầu.",
      target_rejected: "Thất bại: đích hoặc nhà cung cấp từ chối hành động.",
      outcome_unknown:
        "Đang giữ: chưa rõ nhà cung cấp đã nhận hành động hay chưa nên không gửi lại.",
      transient: "Sự cố tạm thời; hệ thống sẽ thử lại.",
    },
    version: "Phiên bản {{version}}",
    step: "Hành động {{index}}: {{type}}",
    stepStatus: { succeeded: "Xong", failed: "Lỗi", "not-run": "Chưa chạy" },
    status: {
      queued: "Đang chờ",
      running: "Đang chạy",
      succeeded: "Thành công",
      failed: "Thất bại",
      cancelled: "Đã huỷ",
      skipped: "Bỏ qua",
    },
    skipReason: {
      conditions: "Điều kiện không đạt.",
      "account.suspended": "Tài khoản đang bị tạm ngưng nên không có gì chạy.",
      "automation.conditions-unevaluable":
        "Không kiểm tra được điều kiện: việc đã mất hoặc người mà quy tắc chạy thay không còn thấy việc đó.",
      "automation.chain-stopped":
        "Chuỗi quy tắc dừng ở đây để các quy tắc không kích hoạt nhau mãi.",
      "automation.rate-limited":
        "Quy tắc này bắt đầu quá nhiều lần chạy trong thời gian ngắn nên tạm dừng các lần chạy mới.",
      "automation.workspace-paused":
        "Tự động hoá của workspace đang tạm dừng nên lần chạy này không bắt đầu.",
    },
    rerun: "Chạy lại bước lỗi",
    rerunning: "Đang chạy lại",
    rerunOf: "Chạy lại, bắt đầu từ hành động {{step}}",
    rerunWhy: {
      "rule-off":
        "Hãy bật lại quy tắc, sau khi đã sửa nguyên nhân, để chạy lại bước này.",
      running: "Một lần chạy lại của bước này đang chờ hoặc đang chạy.",
      limit: "Bước này đã được chạy lại ba lần.",
    },
    cancel: "Huỷ lần chạy",
    cancelName: "Huỷ lần chạy từ {{time}}",
    confirmCancel: {
      title: "Huỷ lần chạy này?",
      body: "Lần chạy chưa bắt đầu nên sẽ kết thúc ngay ở trạng thái đã huỷ, và không hành động nào trong đó chạy.",
      confirm: "Huỷ lần chạy",
      cancel: "Giữ lại",
    },
  },
  deleted: {
    show: "Quy tắc đã xoá",
    hide: "Ẩn các quy tắc đã xoá",
    intro:
      "Các quy tắc đã xoá trong 90 ngày qua. Quy tắc được khôi phục sẽ ở trạng thái tắt, kèm lịch sử, cho đến khi bạn bật lại.",
    loading: "Đang tải các quy tắc đã xoá",
    error: "Không tải được các quy tắc đã xoá.",
    empty: "Không có quy tắc nào bị xoá trong 90 ngày qua.",
    deletedOn: "Đã xoá {{date}}",
    restore: "Khôi phục",
    restoreName: "Khôi phục quy tắc {{name}}",
  },
  invalid:
    "Quy tắc này không chạy được: loại sự kiện hoặc hành động nó dùng không còn được hỗ trợ. Hãy sửa hoặc xoá quy tắc.",
  runner: {
    change: "Đổi người chạy",
    changeName: "Đổi người chạy quy tắc {{name}}",
    title: "Chạy quy tắc này với quyền của",
    intro:
      "Quy tắc hành động bằng quyền của người này, nên họ phải sửa được bảng và mọi thứ các hành động chạm tới.",
    label: "Người chạy",
    choose: "Chọn một người",
    save: "Đổi người chạy",
    cancel: "Huỷ",
    refused:
      "Người này không chạy được quy tắc: họ cần quyền sửa bảng này và những gì hành động chạm tới. Hãy chọn người khác.",
    conflict:
      "Quy tắc vừa được người khác thay đổi nên chưa lưu gì. Danh sách đang hiện quy tắc hiện tại; hãy thử lại.",
    gone: "Quy tắc này không còn nữa.",
    failed: "Chưa lưu được thay đổi. Hãy thử lại.",
  },
  check: {
    run: "Kiểm tra",
    runName: "Kiểm tra quy tắc {{name}} trước khi bật",
    loading: "Đang kiểm tra quy tắc",
    clear: "Ổn cả: không có gì cản việc bật quy tắc này.",
    blocking: "Những điều này sẽ cản việc bật quy tắc:",
    warning: "Cần xem lại:",
    error: "Chưa đọc được kết quả kiểm tra. Hãy thử lại.",
    forbidden: "Bạn không kiểm tra được quy tắc này.",
    gone: "Quy tắc này không còn nữa.",
    retry: "Thử lại",
    close: "Đóng",
    items: {
      "invalid-configuration":
        "Quy tắc đã lưu chưa hợp lệ. Hãy sửa rồi lưu lại.",
      "no-runner": "Quy tắc chưa có người chạy. Hãy chọn người chạy.",
      "runner-lost-access":
        "Người chạy quy tắc không còn làm được việc một hành động cần. Hãy đổi người chạy.",
    },
  },
  testRun: {
    open: "Chạy thử",
    name: "Chạy thử quy tắc {{name}} trên một thẻ",
    intro:
      "Chọn một thẻ để xem những bước nào sẽ chạy như thể điều kiện kích hoạt xảy ra với thẻ đó. Không có gì chạy và không có gì thay đổi.",
    item: "Thẻ mẫu",
    choose: "Chọn một thẻ",
    run: "Chạy thử",
    close: "Đóng",
    loading: "Đang chạy thử quy tắc",
    outcomes: {
      "would-run": "Những bước này sẽ chạy:",
      "conditions-not-met":
        "Không bước nào chạy: thẻ này chưa đáp ứng điều kiện của quy tắc.",
      "conditions-unevaluable":
        "Không bước nào chạy: không đọc được thẻ dưới tư cách người chạy quy tắc.",
      blocked: "Không bước nào chạy: có thứ đang cản quy tắc này.",
    },
    step: "{{type}}: {{outcome}}",
    stepOutcomes: { "would-run": "sẽ chạy", "not-run": "sẽ không chạy" },
    nothingChanged:
      "Đây chỉ là chạy thử: không có lượt chạy nào được tạo và không có gì được ghi.",
    errors: {
      forbidden: "Bạn không chạy thử được quy tắc này.",
      "not-found": "Quy tắc hoặc thẻ này không còn nữa.",
      "item-required": "Hãy chọn một thẻ để chạy thử quy tắc.",
      failed: "Chưa đọc được kết quả chạy thử. Hãy thử lại.",
    },
  },
  broken: {
    title: "Chưa bật được quy tắc: có thứ nó trỏ tới đã bị lưu trữ hoặc xoá.",
    item: "{{where}} trỏ tới {{kind}} đã bị lưu trữ hoặc xoá.",
    fix: "Sửa quy tắc để chọn thứ khác, rồi bật lại.",
    whereTrigger: "Điều kiện kích hoạt",
    whereStep: "Hành động {{n}}",
    whereCondition: "Điều kiện {{n}}",
    kinds: {
      board: "board",
      group: "nhóm",
      option: "trạng thái",
      field: "trường",
      member: "người",
      person: "người",
      team: "nhóm người",
    },
  },
  page: {
    title: "Tự động hoá",
    intro:
      "Mọi quy tắc của workspace: quy tắc của các bảng và quy tắc không thuộc bảng nào. Quy tắc của cả workspace phản ứng với việc ở bất kỳ bảng nào và có thể gọi một webhook n8n hoặc gửi một tin nhắn Slack.",
    create: "Quy tắc mới cho workspace",
    boardFilter: "Bảng",
    statusFilter: "Trạng thái",
    allBoards: "Tất cả bảng",
    wholeWorkspace: "Cả workspace",
    anyStatus: "Mọi trạng thái",
    on: "Bật",
    off: "Tắt",
    scopeWorkspace: "Cả workspace",
    noMatch: "Không có quy tắc nào khớp bộ lọc này.",
    empty: "Workspace này chưa có quy tắc nào.",
    loading: "Đang tải các quy tắc",
    error: "Không tải được các quy tắc.",
    retry: "Thử lại",
    overLimit: {
      title:
        "Cả tài khoản đang bật {{used}} quy tắc, gói của bạn cho phép {{limit}}",
      body: "Tất cả vẫn chạy và bạn vẫn sửa được. Giới hạn tính chung mọi workspace của tài khoản. Bạn có thể bật thêm quy tắc khi số quy tắc đang bật ít hơn {{limit}}.",
    },
    pause: {
      open: "Tạm dừng toàn bộ tự động hoá",
      confirmTitle: "Tạm dừng toàn bộ tự động hoá của workspace này?",
      confirmBody:
        "Không quy tắc nào bắt đầu lần chạy mới cho đến khi bạn tiếp tục. Các lần chạy đã bắt đầu vẫn chạy xong, và mỗi quy tắc giữ nguyên trạng thái bật hoặc tắt của nó.",
      confirm: "Tạm dừng tự động hoá",
      cancel: "Huỷ",
      pausing: "Đang tạm dừng",
      bannerTitle: "Tự động hoá đang tạm dừng",
      bannerBody:
        "Không quy tắc nào của workspace bắt đầu lần chạy mới. Các lần chạy đã bắt đầu vẫn chạy xong, và mỗi quy tắc giữ nguyên trạng thái bật hoặc tắt. Sự kiện đến trong lúc này được ghi vào lịch sử chạy là đã bỏ qua.",
      since: "Tạm dừng từ {{since}}.",
      resume: "Tiếp tục tự động hoá",
      resuming: "Đang tiếp tục",
      conflict:
        "Người khác đã tạm dừng hoặc tiếp tục tự động hoá trước bạn. Trang đã được tải lại; hãy kiểm tra rồi thử lại.",
      failed: "Chưa làm được. Chưa có gì thay đổi.",
      forbidden:
        "Chỉ chủ sở hữu và quản trị workspace mới tạm dừng được tự động hoá.",
    },
    forbidden: {
      title: "Chỉ chủ và quản trị workspace quản lý tự động hoá",
      body: "Hãy nhờ chủ hoặc quản trị viên của workspace tạo hoặc sửa quy tắc cấp workspace.",
    },
    form: {
      title: "Quy tắc mới cho cả workspace",
      name: "Tên",
      trigger: "Khi",
      webhookPath: "Đường dẫn webhook n8n",
      webhookHint:
        "Phần đường dẫn sau địa chỉ webhook của n8n, ví dụ sales/new-item. Quy tắc không bao giờ chứa mật khẩu, token hay khoá.",
      submit: "Tạo quy tắc",
      saving: "Đang tạo",
      cancel: "Huỷ",
      pathInvalid:
        "Dùng một hoặc nhiều phần gồm chữ, số, - hoặc _ (tối đa 64 ký tự mỗi phần), ngăn cách bằng /.",
      nameRequired: "Hãy đặt tên cho quy tắc.",
      created: "Đã tạo quy tắc và đang tắt. Hãy bật khi đã sẵn sàng.",
      action: "Thì",
      actionWebhook: "Gọi một webhook n8n",
      actionSlack: "Gửi một tin nhắn Slack",
      slackConnection: "Kết nối Slack",
      chooseConnection: "Chọn một kết nối",
      connectionsLoading: "Đang tải các kết nối Slack",
      connectionsError: "Không tải được các kết nối Slack.",
      noConnection:
        "Hiện chưa có kết nối Slack nào gửi được tin. Hãy kết nối Slack, hoặc kết nối lại, trong Tích hợp.",
      openIntegrations: "Mở Tích hợp",
      connectionRequired: "Hãy chọn kết nối Slack để gửi tin.",
      slackChannel: "Kênh",
      slackChannelHint:
        "Tên kênh như #general, hoặc ID của kênh. Ứng dụng Slack của kết nối phải có trong kênh.",
      slackChannelInvalid:
        "Dùng ID kênh hoặc tên gồm chữ thường, số, . - hoặc _ (tối đa 80 ký tự), có thể có # ở đầu.",
      slackText: "Tin nhắn",
      slackTextHint:
        "Gửi đúng như đã viết; @channel, @here, nhắc tên và liên kết trong đó không có tác dụng. Quy tắc không bao giờ chứa mật khẩu, token hay khoá.",
      slackTextRequired: "Hãy viết tin nhắn.",
      slackTextTooLong: "Một tin nhắn dài tối đa {{max}} ký tự.",
      slackMessageRefused:
        "Máy chủ không nhận kênh hoặc tin nhắn. Hãy kiểm tra cả hai rồi thử lại.",
      slackNotFound:
        "Kết nối này không còn trong workspace. Hãy chọn kết nối khác.",
      slackNotActive:
        "Kết nối này không hoạt động. Hãy kết nối lại trong Tích hợp hoặc chọn kết nối khác.",
      slackExpired:
        "Kết nối này đã hết hạn. Hãy kết nối lại trong Tích hợp hoặc chọn kết nối khác.",
      slackNotGranted:
        "Kết nối này chưa được cấp quyền gửi tin. Hãy kết nối lại trong Tích hợp để cấp quyền.",
    },
    triggers: {
      ItemCreated: "Một việc được tạo ở bất kỳ bảng nào",
      ItemAssigned: "Một người được giao một việc ở bất kỳ bảng nào",
      ProviderEvent: "Có sự kiện ở một kho GitHub đã liên kết",
    },
    providerEvent: "GitHub {{repository}}: {{event}}",
    providerEvents: {
      "issue.opened": "một issue được mở",
      "issue.edited": "một issue được sửa",
      "issue.closed": "một issue được đóng",
      "issue.reopened": "một issue được mở lại",
      "comment.created": "một bình luận được thêm vào issue",
    },
    actionWebhook: "gọi webhook n8n “{{path}}”",
    actionSlack: "gửi tin nhắn Slack tới {{channel}}",
    sentence: "{{trigger}}, {{action}}",
    otherTrigger: "Một điều kiện kích hoạt",
  },
  feedback: {
    limit:
      "Tài khoản đã hết số quy tắc được bật theo gói nên chưa bật quy tắc này. Hãy tắt một quy tắc khác ở bất kỳ workspace nào hoặc nâng cấp gói.",
    upgrade: "Xem các gói",
    "too-many":
      "Workspace đã có số quy tắc tối đa (200). Hãy xoá quy tắc không còn dùng.",
    "restore-gone":
      "Không khôi phục được quy tắc này nữa: nó đã bị xoá hơn 90 ngày.",
    invalid:
      "Quy tắc chưa hợp lệ. Kiểm tra tên, các hành động và những gì chúng trỏ tới.",
    forbidden: "Bạn không đổi được quy tắc này.",
    failed: "Chưa lưu được thay đổi. Hãy thử lại.",
    "cancel-forbidden": "Bạn không huỷ được lần chạy này.",
    "not-found": "Lần chạy này không còn tồn tại.",
    "not-queued": "Lần chạy này đã bắt đầu hoặc đã xong nên không huỷ được.",
    conflict:
      "Quy tắc này vừa được người khác thay đổi nên chưa bật hay tắt. Danh sách đã cập nhật, hãy thử lại.",
    "runner-refused":
      "Người này không chạy được quy tắc: họ cần quyền sửa bảng này và những gì hành động chạm tới.",
    "rerun-not-rerunnable":
      "Không chạy lại được bước này: lần chạy đã đổi, hoặc bước đã được chạy lại rồi.",
    "rerun-rule-off":
      "Quy tắc đang tắt. Hãy bật quy tắc trước rồi chạy lại bước.",
    "rerun-rule-invalid":
      "Quy tắc không còn chạy được: người mà quy tắc chạy thay mất quyền, hoặc mục nó trỏ tới đã mất. Hãy sửa trước.",
    "rerun-limit": "Mỗi bước chỉ được chạy lại tối đa ba lần.",
    "rerun-in-progress":
      "Một lần chạy lại của bước này đang chờ hoặc đang chạy.",
  },
};

type Widen<T> = T extends string
  ? string
  : T extends object
    ? { readonly [K in keyof T]: Widen<T[K]> }
    : T;

export type WorkspaceRulesCopy = Widen<typeof workspaceRulesEn>;
