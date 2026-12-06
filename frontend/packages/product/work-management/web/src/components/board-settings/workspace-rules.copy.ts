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
  thenJoin: ", then ",
  triggers: {
    ItemCreated: "an item is created",
    ItemAssigned: "a person is assigned to an item",
    ItemMovedToGroup: "an item is moved to a group",
  },
  triggerMovedTo: "an item is moved to {{group}}",
  conditionLabels: {
    group: "the item is in {{group}}",
    status: "its status is {{status}}",
    field: "{{field}} is {{value}}",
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
    name: "Rule name",
    namePlaceholder: "For example: Hand a done task to the reviewer",
    trigger: "When",
    triggerGroup: "Moved to the group",
    conditionsTitle: "Only if (all must hold)",
    conditionsNone: "No condition: the rule runs every time.",
    addCondition: "Add condition",
    conditionTypes: {
      group: "The item is in the group",
      status: "The status is",
      field: "A field equals",
    },
    actionsTitle: "Then, in this order",
    addAction: "Add action",
    actionLimit: "A rule runs at most 5 actions.",
    errors: {
      name: "The server did not accept the name. Give the rule a name of up to 160 characters.",
      trigger:
        "The server did not accept the trigger. Choose the trigger again.",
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
    },
  },
  feedback: {
    limit:
      "Your plan's limit of rules that are on is reached, so this rule was not turned on. Turn another rule off, or upgrade the plan.",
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
  thenJoin: ", rồi ",
  triggers: {
    ItemCreated: "một việc được tạo",
    ItemAssigned: "một người được giao việc",
    ItemMovedToGroup: "một việc được chuyển sang nhóm khác",
  },
  triggerMovedTo: "một việc được chuyển sang {{group}}",
  conditionLabels: {
    group: "việc đang ở {{group}}",
    status: "trạng thái là {{status}}",
    field: "{{field}} là {{value}}",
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
    name: "Tên quy tắc",
    namePlaceholder: "Ví dụ: Chuyển việc xong cho người duyệt",
    trigger: "Khi",
    triggerGroup: "Được chuyển sang nhóm",
    conditionsTitle: "Chỉ khi (tất cả đều đúng)",
    conditionsNone: "Không có điều kiện: quy tắc chạy mọi lần.",
    addCondition: "Thêm điều kiện",
    conditionTypes: {
      group: "Việc đang ở nhóm",
      status: "Trạng thái là",
      field: "Một trường bằng",
    },
    actionsTitle: "Thì, theo thứ tự này",
    addAction: "Thêm hành động",
    actionLimit: "Một quy tắc chạy tối đa 5 hành động.",
    errors: {
      name: "Máy chủ không nhận tên này. Hãy đặt tên quy tắc tối đa 160 ký tự.",
      trigger: "Máy chủ không nhận điều kiện kích hoạt. Hãy chọn lại.",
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
    },
  },
  feedback: {
    limit:
      "Gói của bạn đã hết số quy tắc được bật nên chưa bật quy tắc này. Hãy tắt một quy tắc khác hoặc nâng cấp gói.",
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
  },
};

type Widen<T> = T extends string
  ? string
  : T extends object
    ? { readonly [K in keyof T]: Widen<T[K]> }
    : T;

export type WorkspaceRulesCopy = Widen<typeof workspaceRulesEn>;
