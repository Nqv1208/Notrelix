/**
 * Members and invitations copy (WX-MEM-001, WX-DEC-008), vi and en.
 * Registered as the `workspace-members` catalog.
 */
export const en = {
  title: "Members",
  description: "People who can open {{workspace}} and what they can do.",
  descriptionLoading:
    "People who can open this workspace and what they can do.",
  invite: "Invite people",
  tabs: {
    label: "Members and invitations",
    members: "Members",
    invitations: "Invitations",
  },
  roles: {
    owner: "Owner",
    admin: "Admin",
    member: "Member",
    guest: "Guest",
  },
  customRoles: {
    group: "Custom roles",
    groupFrozen: "Custom roles · frozen, can't be given",
    based: "Based on {{base}} · {{here}}",
    here_one: "{{count}} person here",
    here_other: "{{count}} people here",
    frozen: "Frozen · can't be given · {{here}}",
    heldBase: "based on {{base}}",
    manage: "Manage roles in Account administration…",
    whyFrozen: "Why frozen? See the plan in Account administration…",
    changeTitle: "Change {{name}}'s role?",
    changeBody:
      "Changes {{name}}'s workspace role. The new permissions apply from their next request.",
    changeAction: "Change role",
    removeTitle: "Remove {{name}}'s custom role?",
    removeBody:
      "{{name}} returns to {{base}}, the base role of “{{role}}”. This doesn't delete the role, it only takes it off them.",
    removeAction: "Remove custom role",
    gained: "Gains {{count}}:",
    lost: "Loses {{count}}:",
    more: " and {{count}} more",
    noChange: "Their permissions stay the same.",
    cancel: "Cancel",
    working: "Saving…",
    access: {
      title: "Access check",
      intro:
        "Find out why a person can or cannot do something in {{workspace}}, and where that permission comes from. Only the workspace Owner and Admins can open this.",
      person: "Person",
      personPlaceholder: "Choose a person",
      action: "Action",
      actionPlaceholder: "Choose an action",
      object: "Object",
      wholeWorkspace: "The whole workspace",
      boards: "Boards",
      check: "Check",
      checking: "Checking…",
      readOnly:
        "Read only: nobody's permissions change. Every check is written to the audit trail, because the result shows one person's permissions.",
      emptyTitle: "Choose a person, an action and an object",
      emptyBody:
        "The result shows here with the steps that led to it. You can also open it from a member's row: ⋯ › Why can this person…",
      allowed: "Allowed",
      denied: "Not allowed",
      headlineAllowed: "{{name}} can “{{action}}” in {{object}}",
      headlineDenied: "{{name}} cannot “{{action}}” in {{object}}",
      sourcesLabel: "Where it comes from",
      stepsLabel: "Steps, in the order they decide",
      decisive: "Decides",
      allows: "Allows",
      denies: "Denies",
      applies: "Considered",
      failed: "The check did not run. Try again.",
      forbidden:
        "Only the workspace Owner and Admins can use the access check.",
      gone: "This person is no longer in the workspace.",
      why: "Why can this person…",
      source: {
        "workspace-owner": "Workspace Owner",
        "custom-role": "Custom role: {{role}}",
        "deny-rule": "Deny rule",
        "allow-rule": "Allow rule",
        "role-baseline": "Role {{role}}",
        "resource-grant": "Own grant",
        "board-membership": "Board member",
        space: "Space role",
        "workspace-default": "Open to the workspace",
      },
      step: {
        membership: "Workspace member",
        owner: "Workspace Owner",
        "custom-role": "Custom role",
        rule: "Explicit rules",
        baseline: "Role in this workspace",
        "role-removes": "Removed by the custom role",
        "role-adds": "Added by the custom role",
        "resource-grant": "Own grant",
        "board-membership": "Board membership",
        space: "Space",
        "workspace-default": "Open to the workspace",
        private: "Private",
      },
      stepBody: {
        membership: "Active, with the built-in role {{stored}}.",
        owner: "An Owner passes every check except a resource out of reach.",
        "custom-role":
          "“{{custom}}” replaces the built-in role and is based on {{base}}.",
        ruleAllows: "An explicit Allow rule applies.",
        ruleDenies:
          "An explicit Deny rule applies; it wins over every other source.",
        baselineAllows: "{{base}} holds this action.",
        baselineDenies: "{{base}} does not hold this action.",
        "role-removes":
          "The custom role removes this action; only an own grant on the object still counts.",
        "role-adds": "The custom role adds this action.",
        "resource-grant": "Has an own grant on this object.",
        "board-membership": "Is a member of the board.",
        space: "Has a role in the space that holds the object.",
        "workspace-default":
          "The object is open to the workspace, so the role gives the default level.",
        private:
          "The object is Private: a role never reaches it by itself, only membership or an own grant.",
      },
      hint: {
        "deny-rule":
          "To change this, edit or remove the rule; changing the role will not help.",
        "role-removes":
          "To change this, choose another role or give an own grant on the object.",
        private:
          "To open it, give an own grant on the board (Share › Add people).",
        baseline:
          "To change this, change this person's role or give an own grant on the object.",
      },
    },
    profile: {
      open: "Roles and profile",
      rolesIn: "Roles in {{workspace}}",
      builtInEyebrow: "Built-in role · base role",
      builtInTag: "Built-in",
      builtInMember:
        "Decides the kind of person (member, takes 1 seat) and the starting permissions.",
      builtInGuest:
        "Decides the kind of person (guest, takes no seat) and the starting permissions.",
      builtInOwner:
        "The Owner keeps full control; no custom role replaces it. Billing is not part of it.",
      ownerBilling: "Adds billing rights. Everything else stays as Owner.",
      customEyebrow: "Custom role · replaces the base role",
      customTag: "Custom",
      customBody: "Based on {{base}} · defined in Account administration.",
      noneEyebrow: "Custom role",
      none: "None",
      noneBody:
        "This person's permissions are exactly their built-in role. Choose a custom role to replace it.",
      change: "Change role",
      note: "One person, one role: a custom role replaces the built-in one; taking it off returns them to their built-in role.",
    },
    seat: {
      checked:
        "Seats checked: {{left}} free, {{after}} after this. {{name}} is a guest and takes no seat yet; a role based on Member takes 1 seat of {{workspace}}.",
      unlimited:
        "The plan has no seat limit. {{name}} is a guest and takes no seat yet; a role based on Member makes them a member.",
      giveAndSeat: "Give and use 1 seat",
      give: "Give",
      fullTitle: "Can't give: no seats left",
      full: "No seats left: {{used}} of {{limit}} seats of the plan are used. A role based on Member can't be given to a guest.",
      wayOut:
        "Choose a role based on Guest to use no seat, or ask a billing manager to add seats: {{managers}}.",
      ownerFallback: "the workspace Owner",
      viewPlan: "See plan and seats",
      raced:
        "Not given: the last seat went while you confirmed. Someone else just used it. Nothing changed; {{name}} is still a Guest.",
      recheckResult:
        "Checked again: {{used}} of {{limit}} seats used. The confirmation was unticked; confirm again if a seat is free.",
      recheck: "Check seats again",
      staysGuest:
        "Still a guest, so no seat is used and nothing more to confirm.",
    },
    bulk: {
      open: "Give a role to several people",
      roleLabel: "Role",
      title: "Give “{{role}}” in {{workspace}}",
      pickPeople: "Choose people",
      search: "Find people",
      note: "A person has one role. This role replaces their current one.",
      ownerKeeps: "The Owner keeps the Owner role and takes no other.",
      alreadyHeld: "Already has this role.",
      selected_one: "{{count}} person chosen",
      selected_other: "{{count}} people chosen",
      review: "Review changes",
      confirmTitle_one: "Give “{{role}}” in {{workspace}} to {{count}} person?",
      confirmTitle_other:
        "Give “{{role}}” in {{workspace}} to {{count}} people?",
      confirmHeading: "What they gain and lose",
      confirmBody:
        "New permissions apply from each person's next request. Check what they lose, especially for Admins.",
      demoted: "Down from Admin",
      guestSeat: "Guest to member · needs 1 seat",
      guestSeatBody:
        "A role based on Member takes 1 seat of the plan; the server checks a seat is free when you give it.",
      guestConfirm:
        "I confirm moving {{name}} from Guest to member of {{workspace}}, taking 1 seat of the plan.",
      tickFirst: "Tick the confirmation for {{names}} to give the role.",
      back: "Back",
      give_one: "Give to {{count}} person",
      give_other: "Give to {{count}} people",
      resultsTitle: "Results of giving “{{role}}”",
      resultsSummary: "{{done}} given · {{failed}} not given",
      resultsBody:
        "Given to {{done}} of {{total}}. Each person is handled on their own.",
      done: "Given. New permissions apply from their next request.",
      doneDemoted: "Given. Down from Admin to {{base}}.",
      notDone: "Not given: {{reason}} Nothing changed for them.",
      doneBadge: "Given",
      failedBadge: "Not given",
      reasons: {
        gone: "this person is no longer in the workspace.",
        frozen: "custom roles are frozen on this plan.",
        archived: "the role was just archived.",
        "no-seat": "no member seat is free.",
        "seats-on-hold":
          "new members are on hold until an overdue payment is settled.",
        "billing-owner-only":
          "only an account Owner changes who sees or manages billing.",
        forbidden: "you can't give this role.",
        failed: "it couldn't be saved; try again later.",
      },
      close: "Close",
    },
    failed: {
      frozen: "Custom roles are frozen on this plan. Nothing changed.",
      archived: "That role was just archived. Nothing changed.",
      gone: "This person is no longer in the workspace. Nothing changed.",
      "no-seat":
        "No seat of this plan is free for this role. An account owner can upgrade the plan, or you can free a seat by removing someone. Nothing changed.",
      "seats-on-hold":
        "New members and guests are on hold because a payment of this account is overdue. An account owner can settle it in Plans and billing. Nothing changed.",
      "custom-kept":
        "“{{role}}” still applies, so {{name}}'s permissions are the same as before. The new role is saved and takes over once “{{role}}” is taken off. Try again.",
      "billing-owner-only":
        "Only an account Owner can give or take away a role that sees or manages billing. Nothing changed.",
      "custom-kept-billing":
        "“{{role}}” still applies, so {{name}}'s permissions are the same as before. The new role is saved and takes over once an account Owner takes “{{role}}” off, because it includes billing.",
      forbidden: "Only the workspace Owner can give custom roles.",
      failed: "The role couldn't be changed. Nothing changed; try again.",
    },
  },
  roleHelp: {
    owner: "Full control, including billing and deleting the workspace.",
    admin: "Manages members, invitations and settings.",
    member: "Creates and edits Boards and Docs.",
    guest: "Works only in what is shared with them.",
  },
  readOnly:
    "Only workspace admins and owners can change roles, suspend or remove members.",
  guestOwnRowOnly:
    "The member list is closed to guests. You see your own membership only.",
  onlyYou: "You're the only member so far.",
  onlyYouAdmin: "You're the only member so far. Invite people to work with.",
  filter: {
    label: "Filter members by name",
    placeholder: "Filter members…",
    noResults: "No member matches “{{query}}”.",
  },
  columns: {
    member: "Member",
    role: "Role",
    joined: "Joined",
    status: "Access",
    actions: "Actions",
  },
  status: {
    active: "Active",
    suspended: "Suspended",
    unknown: "—",
    unknownHint: "Access status wasn't reported for this member.",
  },
  you: "You",
  roleSelect: "Role for {{name}}",
  roleUpdating: "Updating role for {{name}}…",
  blocked: {
    "last-owner":
      "The only owner. Transfer ownership before changing this role.",
    "owner-by-transfer": "Only an owner can change another owner.",
    "admin-by-owner": "Only an owner can change an admin.",
    "owner-only": "Only an owner can change roles.",
    self: "You can't change your own membership here.",
    "not-admin": "Only admins and owners can change this.",
    suspended: "Reactivate this member to change the role.",
  },
  rowMenu: "Actions for {{name}}",
  actions: {
    suspend: "Suspend access",
    activate: "Reactivate access",
    remove: "Remove from workspace",
    editJobTitle: "Edit job title",
  },
  jobTitle: {
    title: "Job title of {{name}}",
    description:
      "The title shows on their profile and in the member list. It changes no role or permission. At most {{max}} characters.",
    label: "Job title",
    placeholder: "For example, Engineering lead",
    save: "Save",
    saving: "Saving…",
    cancel: "Cancel",
    tooLong:
      "A job title is at most {{max}} characters. Shorten it and save again.",
    invalid: "That job title isn't valid. Remove line breaks and try again.",
    conflict:
      "This profile just changed. Reload to see the latest, then edit the title again.",
    reload: "Reload",
    denied:
      "You don't have permission to edit this person's job title. Only owners and admins can.",
    failed: "The job title wasn't saved. Nothing changed; try again.",
  },
  confirm: {
    removeTitle: "Remove {{name}}?",
    removeDescription:
      "{{name}} loses access to every Board and Doc in {{workspace}}. Their work stays. You can invite them again later.",
    removeAction: "Remove member",
    demoteTitle: "Change {{name}} to {{role}}?",
    demoteDescription:
      "{{name}} will have fewer permissions in {{workspace}}. You can change the role back later.",
    demoteAction: "Change role",
    suspendTitle: "Suspend {{name}}?",
    suspendDescription:
      "{{name}} can't open {{workspace}} until an admin reactivates access. Nothing is deleted.",
    suspendAction: "Suspend access",
    revokeTitle: "Revoke the invitation to {{email}}?",
    revokeDescription:
      "The invitation link to {{workspace}} stops working. You can send a new invitation later.",
    revokeAction: "Revoke invitation",
    cancel: "Cancel",
  },
  invitations: {
    entries: {
      label: "Add on joining",
      hint: "Optional. They join these Teams and Spaces when they accept.",
      add: "Add a Team or Space",
      addLabel: "Choose a Team or Space to add",
      team: "Team",
      space: "Space",
      remove: "Remove {{name}}",
      roleLabel: "Role in {{name}}",
      teamRoles: { member: "Member", lead: "Lead" },
      spaceRoles: { viewer: "Viewer", member: "Member", admin: "Admin" },
      teamsDenied: "You can't add people to Teams, so none are offered.",
      spacesDenied: "You can't add people to Spaces, so none are offered.",
      guestNote: "A Guest can't join a Team or be a Space admin.",
      refused:
        "A Team or Space you chose can't take this person. Remove it or ask an owner.",
      notActive:
        "{{name}} isn't active any more, so it can't take this person. Remove it or choose another.",
      guestTooPrivileged:
        "A Guest can't have this role in {{name}}. Choose a lower role or remove it.",
      guestCannotJoinTeam:
        "A Guest can't join a Team, so {{name}} can't take this person. Remove it.",
    },
    formTitle: "Invite by e-mail",
    invitePeople: "Invite people",
    cancel: "Cancel",
    dialogDescription:
      "They get an e-mail with a link to join. Paste up to 50 addresses, separated by commas or new lines.",
    emailLabel: "E-mail address",
    emailPlaceholder: "name@company.com",
    emailInvalid: "Enter an e-mail address like name@company.com.",
    alreadyPending:
      "An invitation to {{email}} is already waiting for an answer. Revoke it to send a new one.",
    alreadyMember:
      "{{email}} is already a member of this workspace, so no invitation was sent.",
    guestInvitesOff:
      "Guest invites are off in this workspace. Ask the Owner to turn them on.",
    roleLabel: "Role",
    seats: {
      free: {
        member: "{{left}} of {{limit}} member seats are free.",
        guest: "{{left}} of {{limit}} guest seats are free.",
      },
      one: {
        member: "1 of {{limit}} member seats is free.",
        guest: "1 of {{limit}} guest seats is free.",
      },
      short: {
        member:
          "Only {{left}} of {{limit}} member seats are free. Other new people can join once more seats are free.",
        guest:
          "Only {{left}} of {{limit}} guest seats are free. Other new guests can join once more seats are free.",
      },
      none: {
        member:
          "No member seat is free: all {{limit}} are taken. You can send the invitation, but a new person can join only once a seat is free.",
        guest:
          "No guest seat is free: all {{limit}} are taken. You can send the invitation, but a new guest can join only once a seat is free.",
      },
      onHold:
        "A payment is overdue, so nobody new can join until it is paid. You can still send the invitation.",
      openPlans: "See plans",
      openBilling: "Open billing",
    },
    send: "Send invitation",
    sending: "Sending…",
    pendingTitle: "Pending invitations",
    empty: "No invitations are waiting for an answer.",
    columns: {
      email: "E-mail",
      role: "Role",
      sent: "Sent",
      expires: "Expires",
      actions: "Actions",
    },
    expired: "Expired",
    revoke: "Revoke invitation to {{email}}",
    revoking: "Revoking invitation to {{email}}…",
    roleOfInvitation: "Role offered in the invitation to {{email}}",
    resend: "Resend invitation to {{email}}",
    resending: "Resending invitation to {{email}}…",
    emailHint:
      "Invite several people at once: separate the addresses with commas, spaces or new lines.",
    emailInvalidMany: "Check these addresses: {{emails}}",
    results: {
      title: "Invitation results",
      summary:
        "{{sent}} of {{total}} invitations sent. Each address is handled on its own.",
      sent: "Sent",
      alreadyMember: "Already a member",
      alreadyPending: "Already has a pending invitation",
      invalid: "Not a valid address or role",
      guestInvitesOff: "Guest invitations are off",
      entryRefused:
        "A Team or Space chosen for this address can't take them. Invite them on their own.",
      refused: "Refused",
      done: "Done",
    },
    tooMany: "Invite up to {{max}} people at a time.",
    adminOnly: "Only workspace admins and owners can invite people.",
  },
  error: {
    members: "Members couldn't load. Your access is unchanged.",
    membersForbidden:
      "You can no longer see the member list. Ask a workspace admin if you need it.",
    membersOffline:
      "You're offline, so members couldn't load. Reconnect and try again.",
    invitations: "Invitations couldn't load.",
    retry: "Try again",
  },
  toasts: {
    roleChanged: "{{name}} is now {{role}}.",
    roleFailed: "{{name}}'s role wasn't changed.",
    jobTitleSaved: "{{name}}'s job title was saved.",
    removed: "{{name}} was removed from the workspace.",
    removeFailed: "{{name}} wasn't removed.",
    suspended: "{{name}}'s access is suspended.",
    suspendFailed: "{{name}}'s access wasn't suspended.",
    activated: "{{name}}'s access is active again.",
    activateFailed: "{{name}}'s access wasn't reactivated.",
    seatUnavailable:
      "No seat of this plan is free for this role. An account owner can upgrade the plan, or you can free a seat by removing someone.",
    seatsOnHold:
      "New members and guests are on hold because a payment of this account is overdue. An account owner can settle it in Plans and billing.",
    invited: "Invitation sent to {{email}}.",
    inviteFailed: "The invitation to {{email}} wasn't sent.",
    revoked: "The invitation to {{email}} was revoked.",
    revokeFailed: "The invitation to {{email}} wasn't revoked.",
    invitationRoleChanged: "The invitation to {{email}} now offers {{role}}.",
    invitationRoleFailed:
      "The role in the invitation to {{email}} wasn't changed.",
    resent: "Invitation sent again to {{email}}.",
    resendFailed: "The invitation to {{email}} wasn't sent again.",
    forbidden: "You don't have permission to do this. Ask a workspace owner.",
    conflict:
      "Someone else changed this just now. The list was refreshed; review it and try again.",
    notFound: "It no longer exists. The list was refreshed.",
    network: "The server couldn't be reached. Nothing was changed; try again.",
    unknown:
      "Something went wrong on the server. Nothing was changed; try again.",
  },
};

export type WorkspaceMembersCopy = typeof en;

export const vi: WorkspaceMembersCopy = {
  title: "Thành viên",
  description: "Những người mở được {{workspace}} và quyền của họ.",
  descriptionLoading:
    "Những người mở được không gian làm việc này và quyền của họ.",
  invite: "Mời mọi người",
  tabs: {
    label: "Thành viên và lời mời",
    members: "Thành viên",
    invitations: "Lời mời",
  },
  roles: {
    owner: "Chủ sở hữu",
    admin: "Quản trị viên",
    member: "Thành viên",
    guest: "Khách",
  },
  customRoles: {
    group: "Vai trò tuỳ chỉnh",
    groupFrozen: "Vai trò tuỳ chỉnh · đóng băng, không gán được",
    based: "Dựa trên {{base}} · {{here}}",
    here_one: "{{count}} người ở đây",
    here_other: "{{count}} người ở đây",
    frozen: "Đóng băng · không gán được · {{here}}",
    heldBase: "dựa trên {{base}}",
    manage: "Quản lý vai trò ở Quản trị tài khoản…",
    whyFrozen: "Vì sao đóng băng? Xem gói ở Quản trị tài khoản…",
    changeTitle: "Đổi vai trò của {{name}}?",
    changeBody:
      "Đổi vai trò cấp workspace của {{name}}. Quyền mới áp dụng từ yêu cầu tiếp theo của họ.",
    changeAction: "Đổi vai trò",
    removeTitle: "Bỏ vai trò tuỳ chỉnh của {{name}}?",
    removeBody:
      "{{name}} về {{base}}, vai trò gốc của “{{role}}”. Việc này không xoá vai trò, chỉ bỏ nó khỏi họ.",
    removeAction: "Bỏ vai trò tuỳ chỉnh",
    gained: "Được thêm {{count}}:",
    lost: "Mất {{count}}:",
    more: " và {{count}} hành động khác",
    noChange: "Quyền của họ giữ nguyên.",
    cancel: "Huỷ",
    working: "Đang lưu…",
    access: {
      title: "Kiểm tra quyền",
      intro:
        "Biết vì sao một người làm được hoặc không làm được một việc ở {{workspace}}, và quyền đó đến từ đâu. Chỉ Chủ sở hữu và Quản trị của workspace mở được.",
      person: "Người",
      personPlaceholder: "Chọn người",
      action: "Hành động",
      actionPlaceholder: "Chọn hành động",
      object: "Đối tượng",
      wholeWorkspace: "Cả workspace",
      boards: "Board",
      check: "Kiểm tra",
      checking: "Đang kiểm tra…",
      readOnly:
        "Chỉ đọc: không đổi quyền của ai. Mỗi lần kiểm tra được ghi vào nhật ký kiểm toán, vì kết quả cho thấy quyền của một người cụ thể.",
      emptyTitle: "Chọn người, hành động và đối tượng",
      emptyBody:
        "Kết quả hiện ra ở đây cùng các bước dẫn tới nó. Cũng mở được từ dòng thành viên: menu ⋯ › Vì sao người này làm được…",
      allowed: "Được phép",
      denied: "Không được phép",
      headlineAllowed: "{{name}} được “{{action}}” ở {{object}}",
      headlineDenied: "{{name}} không được “{{action}}” ở {{object}}",
      sourcesLabel: "Quyền đến từ",
      stepsLabel: "Các bước, theo thứ tự quyết định",
      decisive: "Quyết định",
      allows: "Cho phép",
      denies: "Từ chối",
      applies: "Đã xét",
      failed: "Chưa kiểm tra được. Thử lại.",
      forbidden:
        "Chỉ Chủ sở hữu và Quản trị của workspace dùng được mục kiểm tra quyền.",
      gone: "Người này không còn ở workspace.",
      why: "Vì sao người này làm được…",
      source: {
        "workspace-owner": "Chủ sở hữu workspace",
        "custom-role": "Vai trò tuỳ chỉnh: {{role}}",
        "deny-rule": "Quy tắc Từ chối",
        "allow-rule": "Quy tắc Cho phép",
        "role-baseline": "Vai trò {{role}}",
        "resource-grant": "Quyền cấp riêng",
        "board-membership": "Thành viên board",
        space: "Vai trò ở không gian",
        "workspace-default": "Mở cho cả workspace",
      },
      step: {
        membership: "Thành viên workspace",
        owner: "Chủ sở hữu workspace",
        "custom-role": "Vai trò tuỳ chỉnh",
        rule: "Quy tắc rõ ràng",
        baseline: "Vai trò ở workspace này",
        "role-removes": "Vai trò tuỳ chỉnh gỡ",
        "role-adds": "Vai trò tuỳ chỉnh thêm",
        "resource-grant": "Quyền cấp riêng",
        "board-membership": "Thành viên board",
        space: "Cấp không gian",
        "workspace-default": "Mở cho cả workspace",
        private: "Riêng tư",
      },
      stepBody: {
        membership: "Đang hoạt động, vai trò có sẵn {{stored}}.",
        owner: "Chủ sở hữu qua mọi kiểm tra, trừ tài nguyên không với tới.",
        "custom-role": "“{{custom}}” thay vai trò có sẵn, dựa trên {{base}}.",
        ruleAllows: "Một quy tắc Cho phép rõ ràng áp dụng.",
        ruleDenies:
          "Một quy tắc Từ chối rõ ràng áp dụng; nó thắng mọi nguồn khác.",
        baselineAllows: "{{base}} giữ hành động này.",
        baselineDenies: "{{base}} không giữ hành động này.",
        "role-removes":
          "Vai trò tuỳ chỉnh gỡ hành động này; chỉ quyền cấp riêng trên đối tượng còn tác dụng.",
        "role-adds": "Vai trò tuỳ chỉnh thêm hành động này.",
        "resource-grant": "Có quyền cấp riêng trên đối tượng này.",
        "board-membership": "Là thành viên của board.",
        space: "Có vai trò ở không gian chứa đối tượng.",
        "workspace-default":
          "Đối tượng mở cho cả workspace nên vai trò cho mức mặc định.",
        private:
          "Đối tượng Riêng tư: vai trò không tự tới, chỉ thành viên hoặc quyền cấp riêng.",
      },
      hint: {
        "deny-rule":
          "Muốn đổi kết quả thì sửa hoặc gỡ quy tắc, không phải đổi vai trò.",
        "role-removes":
          "Muốn đổi kết quả: chọn vai trò khác hoặc cấp quyền riêng trên đối tượng.",
        private:
          "Muốn mở quyền: cấp quyền riêng trên board (Chia sẻ › Thêm người).",
        baseline:
          "Muốn đổi kết quả: đổi vai trò của người này hoặc cấp quyền riêng trên đối tượng.",
      },
    },
    profile: {
      open: "Hồ sơ và vai trò",
      rolesIn: "Vai trò ở {{workspace}}",
      builtInEyebrow: "Vai trò có sẵn · vai trò gốc",
      builtInTag: "Có sẵn",
      builtInMember:
        "Quyết định kiểu người (thành viên, dùng 1 chỗ) và quyền ban đầu.",
      builtInGuest:
        "Quyết định kiểu người (khách, không dùng chỗ) và quyền ban đầu.",
      builtInOwner:
        "Chủ sở hữu giữ toàn quyền; không vai trò tuỳ chỉnh nào thay thế. Thanh toán không nằm trong đó.",
      ownerBilling: "Thêm quyền thanh toán. Mọi quyền khác giữ như Chủ sở hữu.",
      customEyebrow: "Vai trò tuỳ chỉnh · đang thay vai trò gốc",
      customTag: "Tuỳ chỉnh",
      customBody: "Dựa trên {{base}} · định nghĩa ở Quản trị tài khoản.",
      noneEyebrow: "Vai trò tuỳ chỉnh",
      none: "Chưa có",
      noneBody:
        "Quyền của người này đang đúng vai trò có sẵn. Chọn một vai trò tuỳ chỉnh để thay.",
      change: "Đổi vai trò",
      note: "Một người một vai trò: vai trò tuỳ chỉnh thay vai trò có sẵn; bỏ ra thì về vai trò có sẵn gốc.",
    },
    seat: {
      checked:
        "Đã kiểm tra chỗ: còn {{left}}, sau khi gán còn {{after}}. {{name}} là khách nên chưa chiếm chỗ; vai trò dựa trên Thành viên sẽ chiếm 1 chỗ của {{workspace}}.",
      unlimited:
        "Gói không giới hạn chỗ. {{name}} là khách nên chưa chiếm chỗ; vai trò dựa trên Thành viên đưa họ thành thành viên.",
      giveAndSeat: "Gán và dùng 1 chỗ",
      give: "Gán",
      fullTitle: "Không gán được: hết chỗ",
      full: "Hết chỗ: {{used}} trên {{limit}} phần chỗ của gói đã dùng. Không thể gán vai trò dựa trên Thành viên cho một khách.",
      wayOut:
        "Chọn vai trò dựa trên Khách để không dùng chỗ, hoặc nhờ người quản lý thanh toán thêm chỗ: {{managers}}.",
      ownerFallback: "Chủ sở hữu workspace",
      viewPlan: "Xem gói và chỗ",
      raced:
        "Chưa gán được: chỗ vừa hết lúc bạn xác nhận. Một người khác vừa dùng chỗ cuối cùng. Chưa có gì đổi, {{name}} vẫn là Khách.",
      recheckResult:
        "Kiểm tra lại: {{used}} trên {{limit}} phần chỗ đã dùng. Ô xác nhận được bỏ tích, phải xác nhận lại nếu có chỗ.",
      recheck: "Kiểm tra lại chỗ",
      staysGuest: "Vẫn là khách nên không dùng chỗ và không cần xác nhận thêm.",
    },
    bulk: {
      open: "Gán vai trò cho nhiều người",
      roleLabel: "Vai trò",
      title: "Gán “{{role}}” ở {{workspace}}",
      pickPeople: "Chọn người",
      search: "Tìm người",
      note: "Một người có một vai trò. Gán vai trò này thay vai trò hiện tại của họ.",
      ownerKeeps: "Chủ sở hữu giữ vai trò Chủ sở hữu, không gán vai trò khác.",
      alreadyHeld: "Đã có vai trò này.",
      selected_one: "Đã chọn {{count}} người",
      selected_other: "Đã chọn {{count}} người",
      review: "Xem thay đổi",
      confirmTitle_one: "Gán “{{role}}” ở {{workspace}} cho {{count}} người?",
      confirmTitle_other: "Gán “{{role}}” ở {{workspace}} cho {{count}} người?",
      confirmHeading: "Họ được gì và mất gì",
      confirmBody:
        "Quyền mới áp dụng từ yêu cầu tiếp theo của từng người. Xem kỹ phần Mất, nhất là với Quản trị.",
      demoted: "Hạ từ Quản trị",
      guestSeat: "Khách thành thành viên · cần 1 chỗ",
      guestSeatBody:
        "Vai trò dựa trên Thành viên chiếm 1 chỗ của gói; máy chủ kiểm tra còn chỗ khi gán.",
      guestConfirm:
        "Tôi xác nhận chuyển {{name}} từ Khách thành thành viên của {{workspace}}, chiếm 1 chỗ của gói.",
      tickFirst: "Tích xác nhận cho {{names}} để gán.",
      back: "Quay lại",
      give_one: "Gán cho {{count}} người",
      give_other: "Gán cho {{count}} người",
      resultsTitle: "Kết quả gán “{{role}}”",
      resultsSummary: "{{done}} đã gán · {{failed}} không gán được",
      resultsBody:
        "Gán được {{done}} trên {{total}} người. Mỗi người được xử lý riêng.",
      done: "Đã gán. Quyền mới có hiệu lực từ yêu cầu tiếp theo.",
      doneDemoted: "Đã gán. Hạ từ Quản trị xuống {{base}}.",
      notDone: "Chưa gán: {{reason}} Chưa có gì đổi với họ.",
      doneBadge: "Đã gán",
      failedBadge: "Không gán được",
      reasons: {
        gone: "người này không còn ở workspace.",
        frozen: "vai trò tuỳ chỉnh đang đóng băng ở gói này.",
        archived: "vai trò vừa được lưu trữ.",
        "no-seat": "không còn chỗ thành viên trong gói.",
        "seats-on-hold":
          "chưa thêm được thành viên mới cho tới khi thanh toán xong khoản quá hạn.",
        "billing-owner-only":
          "chỉ Chủ sở hữu tài khoản đổi được người xem hoặc quản lý thanh toán.",
        forbidden: "bạn không gán được vai trò này.",
        failed: "chưa lưu được, thử lại sau.",
      },
      close: "Đóng",
    },
    failed: {
      frozen:
        "Vai trò tuỳ chỉnh đang đóng băng ở gói này. Chưa có gì thay đổi.",
      archived: "Vai trò đó vừa được lưu trữ. Chưa có gì thay đổi.",
      gone: "Người này không còn ở workspace. Chưa có gì thay đổi.",
      "no-seat":
        "Gói này không còn chỗ trống cho vai trò đó. Chủ tài khoản có thể nâng cấp gói, hoặc bạn lấy lại chỗ bằng cách xóa bớt một người. Chưa có gì thay đổi.",
      "seats-on-hold":
        "Chưa thêm được thành viên hoặc khách mới vì tài khoản có khoản thanh toán quá hạn. Chủ tài khoản thanh toán ở Gói và thanh toán. Chưa có gì thay đổi.",
      "custom-kept":
        "“{{role}}” vẫn đang áp dụng nên quyền của {{name}} vẫn như cũ. Vai trò mới đã lưu và có hiệu lực khi gỡ xong “{{role}}”. Thử lại nhé.",
      "billing-owner-only":
        "Chỉ Chủ sở hữu tài khoản gán hoặc gỡ được vai trò xem hay quản lý thanh toán. Chưa có gì thay đổi.",
      "custom-kept-billing":
        "“{{role}}” vẫn đang áp dụng nên quyền của {{name}} vẫn như cũ. Vai trò mới đã lưu và có hiệu lực khi Chủ sở hữu tài khoản gỡ “{{role}}”, vì vai trò này có quyền thanh toán.",
      forbidden: "Chỉ Chủ sở hữu workspace gán được vai trò tuỳ chỉnh.",
      failed: "Không đổi được vai trò. Chưa có gì thay đổi; thử lại nhé.",
    },
  },
  roleHelp: {
    owner: "Toàn quyền, gồm cả thanh toán và xóa không gian làm việc.",
    admin: "Quản lý thành viên, lời mời và cài đặt.",
    member: "Tạo và chỉnh sửa Bảng, Tài liệu.",
    guest: "Chỉ làm việc trong những gì được chia sẻ.",
  },
  readOnly:
    "Chỉ quản trị viên và chủ sở hữu mới đổi vai trò, tạm ngưng hoặc xóa thành viên được.",
  guestOwnRowOnly:
    "Danh sách thành viên không mở cho khách. Bạn chỉ thấy tư cách thành viên của mình.",
  onlyYou: "Hiện chỉ có mình bạn.",
  onlyYouAdmin: "Hiện chỉ có mình bạn. Hãy mời thêm người cùng làm việc.",
  filter: {
    label: "Lọc thành viên theo tên",
    placeholder: "Lọc thành viên…",
    noResults: "Không có thành viên nào khớp “{{query}}”.",
  },
  columns: {
    member: "Thành viên",
    role: "Vai trò",
    joined: "Tham gia",
    status: "Quyền truy cập",
    actions: "Thao tác",
  },
  status: {
    active: "Đang hoạt động",
    suspended: "Đã tạm ngưng",
    unknown: "—",
    unknownHint: "Không có thông tin trạng thái truy cập của thành viên này.",
  },
  you: "Bạn",
  roleSelect: "Vai trò của {{name}}",
  roleUpdating: "Đang cập nhật vai trò của {{name}}…",
  blocked: {
    "last-owner":
      "Chủ sở hữu duy nhất. Hãy chuyển quyền sở hữu trước khi đổi vai trò này.",
    "owner-by-transfer":
      "Chỉ chủ sở hữu mới đổi được vai trò của chủ sở hữu khác.",
    "admin-by-owner": "Chỉ chủ sở hữu mới thay đổi được quản trị viên.",
    "owner-only": "Chỉ chủ sở hữu đổi được vai trò.",
    self: "Bạn không thể tự thay đổi tư cách thành viên của mình ở đây.",
    "not-admin": "Chỉ quản trị viên và chủ sở hữu mới thay đổi được mục này.",
    suspended: "Hãy kích hoạt lại thành viên này để đổi vai trò.",
  },
  rowMenu: "Thao tác cho {{name}}",
  actions: {
    suspend: "Tạm ngưng truy cập",
    activate: "Kích hoạt lại truy cập",
    remove: "Xóa khỏi không gian làm việc",
    editJobTitle: "Sửa chức danh",
  },
  jobTitle: {
    title: "Chức danh của {{name}}",
    description:
      "Chức danh hiện ở hồ sơ và danh sách thành viên. Nó không đổi vai trò hay quyền. Tối đa {{max}} ký tự.",
    label: "Chức danh",
    placeholder: "Ví dụ: Kỹ sư trưởng",
    save: "Lưu",
    saving: "Đang lưu…",
    cancel: "Huỷ",
    tooLong: "Chức danh tối đa {{max}} ký tự. Rút gọn rồi lưu lại.",
    invalid: "Chức danh không hợp lệ. Bỏ các dấu xuống dòng rồi thử lại.",
    conflict:
      "Hồ sơ vừa được người khác sửa. Tải lại để xem bản mới, rồi sửa lại chức danh.",
    reload: "Tải lại",
    denied:
      "Bạn không có quyền sửa chức danh của người này. Chỉ chủ sở hữu và quản trị viên sửa được.",
    failed: "Chưa lưu được chức danh. Chưa có gì thay đổi; hãy thử lại.",
  },
  confirm: {
    removeTitle: "Xóa {{name}}?",
    removeDescription:
      "{{name}} sẽ mất quyền truy cập mọi Bảng và Tài liệu trong {{workspace}}. Công việc của họ vẫn được giữ. Bạn có thể mời lại sau.",
    removeAction: "Xóa thành viên",
    demoteTitle: "Đổi {{name}} thành {{role}}?",
    demoteDescription:
      "{{name}} sẽ có ít quyền hơn trong {{workspace}}. Bạn có thể đổi lại vai trò sau.",
    demoteAction: "Đổi vai trò",
    suspendTitle: "Tạm ngưng {{name}}?",
    suspendDescription:
      "{{name}} sẽ không mở được {{workspace}} cho đến khi quản trị viên kích hoạt lại. Không có gì bị xóa.",
    suspendAction: "Tạm ngưng truy cập",
    revokeTitle: "Thu hồi lời mời gửi {{email}}?",
    revokeDescription:
      "Liên kết mời vào {{workspace}} sẽ ngừng hoạt động. Bạn có thể gửi lời mời mới sau.",
    revokeAction: "Thu hồi lời mời",
    cancel: "Hủy",
  },
  invitations: {
    entries: {
      label: "Vào cùng",
      hint: "Tuỳ chọn. Họ vào các nhóm và không gian này khi nhận lời mời.",
      add: "Thêm nhóm hoặc không gian",
      addLabel: "Chọn nhóm hoặc không gian để thêm",
      team: "Nhóm",
      space: "Không gian",
      remove: "Bỏ {{name}}",
      roleLabel: "Vai trò trong {{name}}",
      teamRoles: { member: "Thành viên", lead: "Trưởng nhóm" },
      spaceRoles: {
        viewer: "Người xem",
        member: "Thành viên",
        admin: "Quản trị",
      },
      teamsDenied:
        "Bạn không thêm người vào nhóm được nên không có nhóm nào để chọn.",
      spacesDenied:
        "Bạn không thêm người vào không gian được nên không có không gian nào để chọn.",
      guestNote: "Khách không tham gia được nhóm hay làm quản trị không gian.",
      refused:
        "Nhóm hoặc không gian bạn chọn không nhận được người này. Bỏ mục đó hoặc nhờ chủ sở hữu.",
      notActive:
        "{{name}} không còn hoạt động nên không nhận được người này. Bỏ mục đó hoặc chọn mục khác.",
      guestTooPrivileged:
        "Khách không giữ được vai trò này trong {{name}}. Chọn vai trò thấp hơn hoặc bỏ mục đó.",
      guestCannotJoinTeam:
        "Khách không tham gia được nhóm nên {{name}} không nhận được người này. Bỏ mục đó.",
    },
    formTitle: "Mời qua e-mail",
    invitePeople: "Mời người",
    cancel: "Hủy",
    dialogDescription:
      "Người nhận được e-mail có liên kết tham gia. Dán tối đa 50 địa chỉ, cách nhau bằng dấu phẩy hoặc xuống dòng.",
    emailLabel: "Địa chỉ e-mail",
    emailPlaceholder: "ten@congty.com",
    emailInvalid: "Nhập địa chỉ e-mail dạng ten@congty.com.",
    alreadyPending:
      "Đã có một lời mời tới {{email}} đang chờ trả lời. Thu hồi lời mời đó để gửi lời mời mới.",
    alreadyMember:
      "{{email}} đã là thành viên của không gian làm việc này nên chưa gửi lời mời.",
    guestInvitesOff:
      "Không gian làm việc này đang tắt lời mời khách. Hãy nhờ Chủ sở hữu bật lên.",
    roleLabel: "Vai trò",
    seats: {
      free: {
        member: "Còn {{left}} trên {{limit}} chỗ thành viên.",
        guest: "Còn {{left}} trên {{limit}} chỗ khách.",
      },
      one: {
        member: "Còn 1 trên {{limit}} chỗ thành viên.",
        guest: "Còn 1 trên {{limit}} chỗ khách.",
      },
      short: {
        member:
          "Chỉ còn {{left}} trên {{limit}} chỗ thành viên. Những người mới còn lại vào được khi có thêm chỗ trống.",
        guest:
          "Chỉ còn {{left}} trên {{limit}} chỗ khách. Những khách mới còn lại vào được khi có thêm chỗ trống.",
      },
      none: {
        member:
          "Đã hết chỗ thành viên: cả {{limit}} chỗ đều có người. Bạn vẫn gửi được lời mời, nhưng người mới chỉ vào được khi có chỗ trống.",
        guest:
          "Đã hết chỗ khách: cả {{limit}} chỗ đều có người. Bạn vẫn gửi được lời mời, nhưng khách mới chỉ vào được khi có chỗ trống.",
      },
      onHold:
        "Có khoản thanh toán quá hạn nên chưa ai mới vào được cho đến khi thanh toán xong. Bạn vẫn gửi được lời mời.",
      openPlans: "Xem các gói",
      openBilling: "Mở trang thanh toán",
    },
    send: "Gửi lời mời",
    sending: "Đang gửi…",
    pendingTitle: "Lời mời đang chờ",
    empty: "Không có lời mời nào đang chờ trả lời.",
    columns: {
      email: "E-mail",
      role: "Vai trò",
      sent: "Đã gửi",
      expires: "Hết hạn",
      actions: "Thao tác",
    },
    expired: "Đã hết hạn",
    revoke: "Thu hồi lời mời gửi {{email}}",
    revoking: "Đang thu hồi lời mời gửi {{email}}…",
    roleOfInvitation: "Vai trò trong lời mời gửi {{email}}",
    resend: "Gửi lại lời mời tới {{email}}",
    resending: "Đang gửi lại lời mời tới {{email}}…",
    emailHint:
      "Mời nhiều người một lần: ngăn cách các địa chỉ bằng dấu phẩy, dấu cách hoặc xuống dòng.",
    emailInvalidMany: "Kiểm tra lại các địa chỉ này: {{emails}}",
    results: {
      title: "Kết quả gửi lời mời",
      summary:
        "Đã gửi {{sent}} trên {{total}} lời mời. Mỗi địa chỉ được xử lý riêng.",
      sent: "Đã gửi",
      alreadyMember: "Đã là thành viên",
      alreadyPending: "Đã có lời mời đang chờ",
      invalid: "Địa chỉ hoặc vai trò không hợp lệ",
      guestInvitesOff: "Lời mời khách đang tắt",
      entryRefused:
        "Nhóm hoặc không gian chọn cho địa chỉ này không nhận được họ. Hãy mời riêng.",
      refused: "Bị từ chối",
      done: "Xong",
    },
    tooMany: "Mỗi lần mời tối đa {{max}} người.",
    adminOnly: "Chỉ quản trị viên và chủ sở hữu mới mời được người khác.",
  },
  error: {
    members:
      "Không tải được danh sách thành viên. Quyền truy cập của bạn không đổi.",
    membersForbidden:
      "Bạn không còn xem được danh sách thành viên. Hãy hỏi quản trị viên nếu bạn cần.",
    membersOffline:
      "Bạn đang ngoại tuyến nên chưa tải được thành viên. Hãy kết nối lại rồi thử lại.",
    invitations: "Không tải được lời mời.",
    retry: "Thử lại",
  },
  toasts: {
    roleChanged: "{{name}} giờ là {{role}}.",
    roleFailed: "Chưa đổi được vai trò của {{name}}.",
    jobTitleSaved: "Đã lưu chức danh của {{name}}.",
    removed: "Đã xóa {{name}} khỏi không gian làm việc.",
    removeFailed: "Chưa xóa được {{name}}.",
    suspended: "Đã tạm ngưng truy cập của {{name}}.",
    suspendFailed: "Chưa tạm ngưng được truy cập của {{name}}.",
    activated: "Đã kích hoạt lại truy cập của {{name}}.",
    activateFailed: "Chưa kích hoạt lại được truy cập của {{name}}.",
    seatUnavailable:
      "Gói này không còn chỗ trống cho vai trò đó. Chủ tài khoản có thể nâng cấp gói, hoặc bạn lấy lại chỗ bằng cách xóa bớt một người.",
    seatsOnHold:
      "Chưa thêm được thành viên hoặc khách mới vì tài khoản có khoản thanh toán quá hạn. Chủ tài khoản thanh toán ở Gói và thanh toán.",
    invited: "Đã gửi lời mời tới {{email}}.",
    inviteFailed: "Chưa gửi được lời mời tới {{email}}.",
    revoked: "Đã thu hồi lời mời gửi {{email}}.",
    revokeFailed: "Chưa thu hồi được lời mời gửi {{email}}.",
    invitationRoleChanged:
      "Lời mời gửi {{email}} giờ mời với vai trò {{role}}.",
    invitationRoleFailed: "Chưa đổi được vai trò trong lời mời gửi {{email}}.",
    resent: "Đã gửi lại lời mời tới {{email}}.",
    resendFailed: "Chưa gửi lại được lời mời tới {{email}}.",
    forbidden:
      "Bạn không có quyền làm việc này. Hãy nhờ chủ sở hữu không gian làm việc.",
    conflict:
      "Ai đó vừa thay đổi mục này. Danh sách đã được làm mới; hãy xem lại rồi thử lại.",
    notFound: "Mục này không còn tồn tại. Danh sách đã được làm mới.",
    network: "Không kết nối được máy chủ. Chưa có gì thay đổi; hãy thử lại.",
    unknown: "Máy chủ gặp sự cố. Chưa có gì thay đổi; hãy thử lại.",
  },
};

export function workspaceMembersCopy(
  locale: "vi" | "en",
): WorkspaceMembersCopy {
  return locale === "en" ? en : vi;
}
