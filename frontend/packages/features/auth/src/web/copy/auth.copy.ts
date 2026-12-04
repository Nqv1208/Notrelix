/**
 * Sign-in pages copy, vi and en, registered as the `auth` catalog
 * (`auth.catalog.ts`). Pure surfaces take a `copy` prop; `useAuthCopy`
 * resolves it for the active locale in the containers. Placeholders use the
 * catalog `{{name}}` form; counted messages carry `_one` / `_other` forms.
 */
export const en = {
  shell: {
    brand: "Notrelix",
    promise:
      "Every space, every board, one place to see what is waiting on whom.",
    terms: "Terms",
    privacy: "Privacy",
    help: "Help",
    language: "Language",
    vi: "Tiếng Việt",
    en: "English",
    footerLabel: "About Notrelix",
  },
  email: {
    title: "Sign in to Notrelix",
    lead: "Enter your work email. We take you to your company's way of signing in.",
    label: "Email",
    placeholder: "name@company.com",
    continue: "Continue",
    checking: "Checking…",
    or: "or",
    github: "Continue with GitHub",
    google: "Continue with Google",
    microsoft: "Continue with Microsoft",
    noAccount: "No account yet?",
    createWorkspace: "Create a workspace",
    invalid: "Enter an email like name@company.com.",
    unreachable:
      "Could not reach Notrelix. Check the connection and try again.",
    mfaRequired:
      "This account uses a second step, so it signs in with its email and password and then the authenticator code.",
    providerFailed:
      "Signing in with the provider did not work. Try again, or use your email and password.",
    providerUnavailable:
      "Signing in with that provider isn't available right now. Use your email and password.",
    providerExpired:
      "That sign-in took too long or was already used. Start again, or use your email and password.",
    providerDenied:
      "You stopped signing in at the provider. Start again, or use your email and password.",
    providerEmailInUse:
      "An account with that email already exists. Sign in with your email and password, then link the provider from your account's Security page.",
    providerEmailUnverified:
      "The provider hasn't verified that email yet, so it can't create an account. Verify it there, or use your email and password.",
    providerNotLinked:
      "That Microsoft account isn't linked to a Notrelix account yet. Sign in another way, then link it from your account's Security page.",
    sessionEnded:
      "Your session ended, so you were signed out. Sign in again to pick up where you left off.",
    redirecting: "Taking you to {{provider}}…",
    passwordReset:
      "Your password was changed and every device was signed out. Sign in with the new password.",
    mfaEnrollmentRequired:
      "Your account now requires two-step verification. Sign in to set it up.",
    ssoState:
      "That company sign-in took too long or was already used. Start again.",
    ssoDenied:
      "You stopped signing in at your company's provider. Start again when you are ready.",
    ssoFailed:
      "Signing in through your company did not work. Try again, or ask your administrator.",
    ssoEmailUnverified:
      "Your company's provider has not verified your email, so Notrelix cannot sign you in. Ask your administrator.",
    ssoDomainMismatch:
      "The email your company's provider returned is not on a domain your company has verified in Notrelix. Ask your administrator.",
    ssoIdentityConflict:
      "This company sign-in cannot be used for this account. Ask your administrator.",
    ssoNotProvisioned:
      "Your company has not set up access for you in Notrelix yet. Ask your administrator to add you.",
    ssoUnavailable:
      "Single sign-on is not available for that address right now. Try again, or ask your administrator.",
    ssoRequiredSocial:
      "Your company requires single sign-on, so social sign-in cannot be used. Enter your work email and continue with your company.",
  },
  password: {
    title: "Enter your password",
    lead: "A personal Notrelix account, signed in with a password.",
    change: "Change",
    changeLabel: "Use another email",
    label: "Password",
    forgot: "Forgot your password?",
    show: "Show password",
    hide: "Hide password",
    wrong: "Email or password is not right.",
    lockTitle: "Try again in {{seconds}} seconds",
    lockBody:
      "To protect the account, signing in pauses after several wrong tries. You can reset the password now.",
    signIn: "Sign in",
    signingIn: "Signing in…",
    lockedButton: "Sign in",
    lockedLabel: ", opens again in {{seconds}} seconds",
    other: "Sign in another way",
    unreachable:
      "Could not reach Notrelix. Check the connection and try again.",
  },
  sso: {
    orgLine: "Single sign-on for @{{domain}} email",
    title: "{{org}} signs in with {{provider}}",
    lead: "You go to your company's sign-in page, then come back to Notrelix.",
    continue: "Continue with {{org}}",
    redirecting: "Going to {{provider}}…",
    optionalTitle: "You can also use a password.",
    optionalBody:
      " Single sign-on is the way your company set up; a Notrelix password still works.",
    enforcedTitle: "Your company requires single sign-on.",
    enforcedBody:
      " Only the account owner can still use a password. If that is you, choose the password option below.",
    usePassword: "Use a password instead",
    unreachable:
      "Could not reach Notrelix. Check the connection and try again.",
    refused:
      "{{org}} requires single sign-on, so a password does not open this account. Continue with {{org}}.",
    other: "Use another email",
  },
  otp: {
    title: "Two-step verification",
    lead: "Open the authenticator app on your phone and enter the 6-digit code for {{email}}.",
    leadNoEmail:
      "Open the authenticator app on your phone and enter the 6-digit code.",
    legend: "Code from the authenticator app",
    digit: "Digit {{index}} of 6",
    hint: "The code changes every 30 seconds. You can paste all 6 digits into the first box.",
    verify: "Verify",
    verifying: "Verifying…",
    backup: "Use a backup code",
    backupLegend: "Backup code",
    backupHint:
      "One of the codes you saved when you set up two-step verification.",
    backupPlaceholder: "XXXX-XXXX-XXXX",
    useApp: "Use the authenticator app",
    back: "Back to sign-in",
    wrong:
      "That code is not right, or it was already used. Wait for the next code and try again.",
    expired: "This verification expired. Sign in again.",
    inactive:
      "This account cannot sign in right now. Contact your administrator.",
    locked: "Too many wrong codes. Try again in {{seconds}} seconds.",
  },
  enroll: {
    title: "Set up two-step verification",
    lead: "Your account requires a second step at sign-in. Scan the QR code with an authenticator app, then enter the 6-digit code it shows.",
    preparing: "Preparing your authenticator…",
    qrLabel: "QR code for your authenticator app",
    secretLabel: "Can't scan it? Enter this key in the app instead:",
    codeLabel: "6-digit code",
    verify: "Turn on and continue",
    verifying: "Verifying…",
    back: "Back to sign-in",
    wrong:
      "That code is not right, or it was already used. Wait for the next code and try again.",
    expired: "This set-up expired. Sign in again.",
    locked: "Too many wrong codes. Try again in {{seconds}} seconds.",
    unreachable:
      "Could not reach Notrelix. Check the connection and try again.",
    codesTitle: "Save your recovery codes",
    codesLead:
      "Each code works once if you lose your phone. They are shown only now.",
    codesContinue: "I saved them, continue",
  },
  forgot: {
    title: "Reset your password",
    lead: "Enter the email you sign in with. We send a 6-digit code that works for 10 minutes.",
    label: "Email",
    placeholder: "name@company.com",
    send: "Send the code",
    sending: "Sending…",
    sso: "Signing in through your company (single sign-on)? That password is reset by your company's IT department.",
    back: "Back to sign-in",
    invalid: "Enter an email like name@company.com.",
    unreachable:
      "Could not reach Notrelix. Check the connection and try again.",
    limited: "Too many requests for this email. Try again in a little while.",
  },
  sent: {
    title: "Check your email",
    body: "If the email has an account, we sent a 6-digit code to ",
    bodyEnd: ". The code works for 10 minutes.",
    spam: "Not there yet? Look in the spam folder, or send it again in a few minutes.",
    enterCode: "Enter the code",
    resend: "Send again",
    resendWait: "Send again · {{time}}",
    resendWaitLabel: ", available in {{seconds}} seconds",
    back: "Back to sign-in",
    other: "Use another email",
    limited: "Too many requests for this email. Try again in a little while.",
    unreachable:
      "Could not reach Notrelix. Check the connection and try again.",
  },
  reset: {
    title: "Choose a new password",
    lead: "Enter the 6-digit code from the email and a new password. Every device signs out when it changes.",
    emailLabel: "Email",
    codeLabel: "Code from the email",
    codeHint: "The code works for 10 minutes.",
    passwordLabel: "New password",
    passwordHint: "At least 8 characters.",
    show: "Show password",
    hide: "Hide password",
    submit: "Change password",
    submitting: "Changing…",
    sendAgain: "Send a new code",
    back: "Back to sign-in",
    invalidEmail: "Enter an email like name@company.com.",
    invalidCode: "Enter the 6 digits from the email.",
    shortPassword: "Use at least 8 characters.",
    rejected:
      "That code is not right or has run out. Check the latest email, or ask for a new code.",
    tooMany: "Too many wrong codes. Ask for a new code.",
    limited: "Too many tries. Wait a little while and try again.",
    unreachable:
      "Could not reach Notrelix. Check the connection and try again.",
  },
  verifyEmail: {
    confirmingTitle: "Confirming your email",
    confirmingLead: "One moment.",
    doneTitle: "Your email is confirmed",
    doneLead: "You can set up your company now.",
    continue: "Continue",
    failedTitle: "This link no longer works",
    failedLead:
      "It may have been used already or it has expired. Enter your email and we send a new one.",
    expiredTitle: "This link has expired",
    expiredLead:
      "A confirmation link works for a limited time. Enter your email and we send a new one.",
    waitingTitle: "Confirm your email",
    waitingLead:
      "We sent a link to your email. Open it to finish setting up your account.",
    label: "Email",
    placeholder: "name@company.com",
    send: "Send a new link",
    sending: "Sending…",
    sentNotice: "A new link is on its way. Check your inbox and spam folder.",
    limited: "Too many requests for this email. Try again in a little while.",
    sendWaitLabel: ", available in {{seconds}} seconds",
    invalid: "Enter an email like name@company.com.",
    unreachable:
      "Could not reach Notrelix. Check the connection and try again.",
    back: "Back to sign-in",
  },
  register: {
    title: "Create your account",
    lead: "Start with your work email. We send a message to confirm it.",
    firstName: "First name",
    lastName: "Last name",
    email: "Work email",
    emailPlaceholder: "name@company.com",
    password: "Password",
    passwordHint: "At least {{count}} characters.",
    show: "Show password",
    hide: "Hide password",
    termsBefore: "I agree to the ",
    terms: "Terms of Service",
    termsBetween: " and the ",
    privacy: "Privacy Policy",
    submit: "Create account",
    submitting: "Creating…",
    haveAccount: "Already have an account?",
    signIn: "Sign in",
    firstRequired: "Enter your first name.",
    lastRequired: "Enter your last name.",
    emailInvalid: "Enter an email like name@company.com.",
    passwordShort: "Use at least {{count}} characters.",
    termsRequired: "Agree to the terms to create an account.",
    unreachable:
      "Could not reach Notrelix. Check the connection and try again.",
    limited: "Too many attempts. Try again in a little while.",
    sentTitle: "Check your email",
    sentBody: "We sent a message to ",
    sentBodyEnd:
      ". Open it to confirm the address, then sign in. If the address already has an account, the message says so.",
    sentSpam: "Not there yet? Look in the spam folder.",
    sentSignIn: "Go to sign-in",
    sentOther: "Use another email",
  },
  invite: {
    title: "{{inviter}} invited you to the board {{board}} of {{org}}",
    workspaceTitle: "{{inviter}} invited you to join {{org}}",
    workspaceRoles: { member: "Member", guest: "Guest" },
    workspaceSee: {
      member: "The Boards and Docs of the workspace that are open to members.",
      guest: "Only the Boards and Docs that are shared with you.",
    },
    guest: "Guest",
    levels: {
      viewer: "Can view",
      commenter: "Can comment",
      editor: "Can edit",
    },
    until: "until {{date}}",
    seeTitle: "What you will see",
    seeBody: "This board only. You do not see the other spaces or boards.",
    emailLabel: "Invited email",
    emailHint: "The invitation is tied to this email and cannot be changed.",
    mismatch:
      "You are signed in as {{current}}; the invitation is for {{invited}}.",
    switchAccount: "Switch account",
    emailNotConfirmed:
      "Confirm your email before you accept this invitation. Open the link we sent you, or ask for a new one.",
    resendEmail: "Resend the confirmation email",
    resendingEmail: "Sending…",
    resendSent: "We sent a new confirmation link to {{email}}.",
    resendFailed:
      "The confirmation email could not be sent. Try again shortly.",
    refused:
      "This invitation could not be accepted. Try again, or ask the person who invited you for a new one.",
    nameLabel: "Full name",
    passwordLabel: "Create a password",
    passwordHint: "At least {{count}} characters.",
    show: "Show password",
    hide: "Hide password",
    accept: "Accept and create the account",
    acceptExisting: "Accept the invitation",
    accepting: "Accepting…",
    decline: "Decline",
    declining: "Declining…",
    safe: "The invitation gives you no access until you accept. Pressing accept twice is safe, you are added only once.",
    hasAccount: "Already have a Notrelix account?",
    signInToAccept: "Sign in to accept",
    nameRequired: "Enter your name.",
    passwordShort: "Use at least {{count}} characters.",
    unreachable:
      "Could not reach Notrelix. Check the connection and try again.",
    unreachableTitle: "Couldn't open the invitation",
    retry: "Try again",
    mobile: {
      accept: "Accept",
      yourAccess: "Your access",
      boardOnlyTitle: "This board only",
      boardOnlyBody:
        "You do not see the other boards, spaces or members of {{org}}.",
      sentTo:
        "The invitation was sent to {{email}}. You have no access until you accept.",
    },
    declined: {
      title: "You declined the invitation",
      body: "Nothing was added to your account. If this was a mistake, ask {{inviter}} to send a new invitation.",
    },
  },
  gone: {
    expiredTitle: "The invitation expired",
    expiredBody: "The invitation to {{org}} cannot be used any more.",
    expiredHelp: "Ask the person who invited you to send a new one.",
    usedTitle: "The invitation was already used",
    usedBody: "The invitation to {{org}} was accepted before.",
    usedHelp: "Sign in with the account you created to open the board.",
    missingTitle: "We cannot find this invitation",
    missingBody: "The link may be incomplete or the invitation was withdrawn.",
    missingHelp: "Ask the person who invited you to send a new one.",
    toSignIn: "Back to the sign-in page",
  },
  loading: "Loading",
};

export type AuthCopy = typeof en;

export const vi: AuthCopy = {
  shell: {
    brand: "Notrelix",
    promise: "Mọi không gian, mọi board, một chỗ để biết việc gì đang chờ ai.",
    terms: "Điều khoản",
    privacy: "Quyền riêng tư",
    help: "Trợ giúp",
    language: "Ngôn ngữ",
    vi: "Tiếng Việt",
    en: "English",
    footerLabel: "Về Notrelix",
  },
  email: {
    title: "Đăng nhập Notrelix",
    lead: "Nhập email công việc. Chúng tôi đưa bạn tới cách đăng nhập của công ty bạn.",
    label: "Email",
    placeholder: "ten@congty.vn",
    continue: "Tiếp tục",
    checking: "Đang kiểm tra…",
    or: "hoặc",
    github: "Tiếp tục với GitHub",
    google: "Tiếp tục với Google",
    microsoft: "Tiếp tục với Microsoft",
    noAccount: "Chưa có tài khoản?",
    createWorkspace: "Tạo workspace",
    invalid: "Nhập email dạng ten@congty.vn.",
    unreachable: "Chưa kết nối được Notrelix. Kiểm tra mạng rồi thử lại.",
    mfaRequired:
      "Tài khoản này có xác minh hai bước, nên đăng nhập bằng email và mật khẩu rồi nhập mã từ ứng dụng xác thực.",
    providerFailed:
      "Đăng nhập bằng nhà cung cấp chưa được. Thử lại, hoặc dùng email và mật khẩu.",
    providerUnavailable:
      "Hiện chưa đăng nhập được bằng nhà cung cấp này. Hãy dùng email và mật khẩu.",
    providerExpired:
      "Lần đăng nhập đó đã quá lâu hoặc đã được dùng. Hãy bắt đầu lại, hoặc dùng email và mật khẩu.",
    providerDenied:
      "Bạn đã dừng việc đăng nhập tại nhà cung cấp. Hãy bắt đầu lại, hoặc dùng email và mật khẩu.",
    providerEmailInUse:
      "Đã có tài khoản dùng email này. Hãy đăng nhập bằng email và mật khẩu, rồi liên kết nhà cung cấp trong trang Bảo mật của tài khoản.",
    providerEmailUnverified:
      "Nhà cung cấp chưa xác minh email đó nên chưa tạo được tài khoản. Hãy xác minh ở đó, hoặc dùng email và mật khẩu.",
    providerNotLinked:
      "Tài khoản Microsoft đó chưa được liên kết với tài khoản Notrelix. Hãy đăng nhập bằng cách khác, rồi liên kết trong trang Bảo mật của tài khoản.",
    sessionEnded:
      "Phiên của bạn đã kết thúc nên bạn đã bị đăng xuất. Hãy đăng nhập lại để tiếp tục.",
    redirecting: "Đang chuyển đến {{provider}}…",
    passwordReset:
      "Mật khẩu đã được đổi và mọi thiết bị đã bị đăng xuất. Hãy đăng nhập bằng mật khẩu mới.",
    mfaEnrollmentRequired:
      "Tài khoản của bạn nay bắt buộc xác minh hai bước. Hãy đăng nhập để thiết lập.",
    ssoState:
      "Lần đăng nhập qua công ty đã quá lâu hoặc đã được dùng rồi. Hãy bắt đầu lại.",
    ssoDenied:
      "Bạn đã dừng đăng nhập ở nhà cung cấp của công ty. Hãy bắt đầu lại khi sẵn sàng.",
    ssoFailed:
      "Đăng nhập qua công ty chưa thành công. Hãy thử lại, hoặc hỏi quản trị viên.",
    ssoEmailUnverified:
      "Nhà cung cấp của công ty chưa xác minh email của bạn nên Notrelix chưa cho đăng nhập. Hãy hỏi quản trị viên.",
    ssoDomainMismatch:
      "Email mà nhà cung cấp của công ty trả về không thuộc tên miền công ty đã xác minh trong Notrelix. Hãy hỏi quản trị viên.",
    ssoIdentityConflict:
      "Không dùng được lần đăng nhập công ty này cho tài khoản này. Hãy hỏi quản trị viên.",
    ssoNotProvisioned:
      "Công ty bạn chưa thiết lập quyền truy cập cho bạn trong Notrelix. Hãy nhờ quản trị viên thêm bạn.",
    ssoUnavailable:
      "Đăng nhập một lần chưa dùng được cho địa chỉ này. Hãy thử lại, hoặc hỏi quản trị viên.",
    ssoRequiredSocial:
      "Công ty bạn bắt buộc đăng nhập một lần nên không dùng được đăng nhập mạng xã hội. Hãy nhập email công việc và tiếp tục với công ty.",
  },
  password: {
    title: "Nhập mật khẩu",
    lead: "Tài khoản Notrelix cá nhân, đăng nhập bằng mật khẩu.",
    change: "Đổi",
    changeLabel: "Dùng email khác",
    label: "Mật khẩu",
    forgot: "Quên mật khẩu?",
    show: "Hiện mật khẩu",
    hide: "Ẩn mật khẩu",
    wrong: "Email hoặc mật khẩu chưa đúng.",
    lockTitle: "Thử lại sau {{seconds}} giây",
    lockBody:
      "Để bảo vệ tài khoản, đăng nhập tạm dừng sau nhiều lần thử chưa đúng. Bạn có thể đặt lại mật khẩu ngay.",
    signIn: "Đăng nhập",
    signingIn: "Đang đăng nhập…",
    lockedButton: "Đăng nhập",
    lockedLabel: ", mở lại sau {{seconds}} giây",
    other: "Đăng nhập bằng cách khác",
    unreachable: "Chưa kết nối được Notrelix. Kiểm tra mạng rồi thử lại.",
  },
  sso: {
    orgLine: "Đăng nhập một lần cho email @{{domain}}",
    title: "{{org}} dùng đăng nhập một lần qua {{provider}}",
    lead: "Bạn sẽ chuyển sang trang đăng nhập của công ty, rồi quay lại Notrelix.",
    continue: "Tiếp tục với {{org}}",
    redirecting: "Đang chuyển sang {{provider}}…",
    optionalTitle: "Bạn vẫn có thể dùng mật khẩu.",
    optionalBody:
      " Đăng nhập một lần là cách công ty bạn thiết lập; mật khẩu Notrelix vẫn dùng được.",
    enforcedTitle: "Công ty bạn bắt buộc đăng nhập một lần.",
    enforcedBody:
      " Chỉ chủ sở hữu tài khoản mới còn dùng được mật khẩu. Nếu là bạn, hãy chọn dùng mật khẩu bên dưới.",
    usePassword: "Dùng mật khẩu",
    unreachable: "Chưa kết nối được Notrelix. Kiểm tra mạng rồi thử lại.",
    refused:
      "{{org}} bắt buộc đăng nhập một lần nên mật khẩu không mở được tài khoản này. Hãy tiếp tục với {{org}}.",
    other: "Dùng email khác",
  },
  otp: {
    title: "Xác minh hai bước",
    lead: "Mở ứng dụng xác thực trên điện thoại và nhập mã 6 số cho {{email}}.",
    leadNoEmail: "Mở ứng dụng xác thực trên điện thoại và nhập mã 6 số.",
    legend: "Mã trong ứng dụng xác thực",
    digit: "Số {{index}} trên 6",
    hint: "Mã đổi sau mỗi 30 giây. Dán cả 6 số vào ô đầu cũng được.",
    verify: "Xác minh",
    verifying: "Đang xác minh…",
    backup: "Dùng mã dự phòng",
    backupLegend: "Mã dự phòng",
    backupHint: "Một trong các mã bạn đã lưu khi bật xác minh hai bước.",
    backupPlaceholder: "XXXX-XXXX-XXXX",
    useApp: "Dùng ứng dụng xác thực",
    back: "Quay lại đăng nhập",
    wrong:
      "Mã chưa đúng hoặc đã được dùng rồi. Hãy chờ mã tiếp theo rồi thử lại.",
    expired: "Phiên xác minh đã hết hạn. Hãy đăng nhập lại.",
    inactive:
      "Tài khoản này tạm thời không đăng nhập được. Hãy liên hệ quản trị viên.",
    locked: "Nhập sai mã quá nhiều lần. Thử lại sau {{seconds}} giây.",
  },
  enroll: {
    title: "Thiết lập xác minh hai bước",
    lead: "Tài khoản của bạn yêu cầu bước thứ hai khi đăng nhập. Quét mã QR bằng ứng dụng xác thực, rồi nhập mã 6 số ứng dụng hiển thị.",
    preparing: "Đang chuẩn bị ứng dụng xác thực…",
    qrLabel: "Mã QR cho ứng dụng xác thực",
    secretLabel: "Không quét được? Hãy nhập khóa này vào ứng dụng:",
    codeLabel: "Mã 6 số",
    verify: "Bật và tiếp tục",
    verifying: "Đang xác minh…",
    back: "Quay lại đăng nhập",
    wrong:
      "Mã chưa đúng hoặc đã được dùng rồi. Hãy chờ mã tiếp theo rồi thử lại.",
    expired: "Phiên thiết lập đã hết hạn. Hãy đăng nhập lại.",
    locked: "Nhập sai mã quá nhiều lần. Thử lại sau {{seconds}} giây.",
    unreachable: "Chưa kết nối được Notrelix. Kiểm tra mạng rồi thử lại.",
    codesTitle: "Lưu mã dự phòng của bạn",
    codesLead:
      "Mỗi mã dùng được một lần nếu bạn mất điện thoại. Các mã chỉ hiện lúc này.",
    codesContinue: "Tôi đã lưu, tiếp tục",
  },
  forgot: {
    title: "Đặt lại mật khẩu",
    lead: "Nhập email bạn dùng để đăng nhập. Chúng tôi sẽ gửi mã gồm 6 chữ số, dùng được trong 10 phút.",
    label: "Email",
    placeholder: "ten@congty.vn",
    send: "Gửi mã",
    sending: "Đang gửi…",
    sso: "Đăng nhập qua công ty (đăng nhập một lần)? Mật khẩu đó do bộ phận CNTT của công ty bạn đặt lại.",
    back: "Quay lại đăng nhập",
    invalid: "Nhập email dạng ten@congty.vn.",
    unreachable: "Chưa kết nối được Notrelix. Kiểm tra mạng rồi thử lại.",
    limited: "Đã yêu cầu quá nhiều lần cho email này. Bạn thử lại sau ít phút.",
  },
  sent: {
    title: "Kiểm tra email của bạn",
    body: "Nếu email có tài khoản, chúng tôi đã gửi mã gồm 6 chữ số tới ",
    bodyEnd: ". Mã dùng được trong 10 phút.",
    spam: "Chưa thấy thư? Xem trong mục thư rác, hoặc gửi lại sau ít phút.",
    enterCode: "Nhập mã",
    resend: "Gửi lại",
    resendWait: "Gửi lại · {{time}}",
    resendWaitLabel: ", dùng được sau {{seconds}} giây",
    back: "Quay lại đăng nhập",
    other: "Dùng email khác",
    limited: "Đã yêu cầu quá nhiều lần cho email này. Bạn thử lại sau ít phút.",
    unreachable: "Chưa kết nối được Notrelix. Kiểm tra mạng rồi thử lại.",
  },
  reset: {
    title: "Chọn mật khẩu mới",
    lead: "Nhập mã gồm 6 chữ số trong email và mật khẩu mới. Mọi thiết bị sẽ bị đăng xuất khi mật khẩu đổi.",
    emailLabel: "Email",
    codeLabel: "Mã trong email",
    codeHint: "Mã dùng được trong 10 phút.",
    passwordLabel: "Mật khẩu mới",
    passwordHint: "Ít nhất 8 ký tự.",
    show: "Hiện mật khẩu",
    hide: "Ẩn mật khẩu",
    submit: "Đổi mật khẩu",
    submitting: "Đang đổi…",
    sendAgain: "Gửi mã mới",
    back: "Quay lại đăng nhập",
    invalidEmail: "Nhập email dạng ten@congty.vn.",
    invalidCode: "Nhập 6 chữ số trong email.",
    shortPassword: "Dùng ít nhất 8 ký tự.",
    rejected:
      "Mã chưa đúng hoặc đã hết hạn. Xem email mới nhất, hoặc yêu cầu mã mới.",
    tooMany: "Nhập sai mã quá nhiều lần. Hãy yêu cầu mã mới.",
    limited: "Thử quá nhiều lần. Bạn chờ một lúc rồi thử lại.",
    unreachable: "Chưa kết nối được Notrelix. Kiểm tra mạng rồi thử lại.",
  },
  verifyEmail: {
    confirmingTitle: "Đang xác nhận email của bạn",
    confirmingLead: "Vui lòng chờ một chút.",
    doneTitle: "Email của bạn đã được xác nhận",
    doneLead: "Bạn có thể thiết lập công ty ngay bây giờ.",
    continue: "Tiếp tục",
    failedTitle: "Liên kết này không còn dùng được",
    failedLead:
      "Liên kết có thể đã được dùng hoặc đã hết hạn. Nhập email để chúng tôi gửi liên kết mới.",
    expiredTitle: "Liên kết này đã hết hạn",
    expiredLead:
      "Liên kết xác nhận chỉ dùng được trong một thời gian. Nhập email để chúng tôi gửi liên kết mới.",
    waitingTitle: "Xác nhận email của bạn",
    waitingLead:
      "Chúng tôi đã gửi một liên kết tới email của bạn. Mở liên kết để hoàn tất tài khoản.",
    label: "Email",
    placeholder: "ten@congty.vn",
    send: "Gửi liên kết mới",
    sending: "Đang gửi…",
    sentNotice: "Liên kết mới đang được gửi. Xem hộp thư đến và thư rác.",
    limited: "Đã yêu cầu quá nhiều lần cho email này. Bạn thử lại sau ít phút.",
    sendWaitLabel: ", dùng được sau {{seconds}} giây",
    invalid: "Nhập email dạng ten@congty.vn.",
    unreachable: "Chưa kết nối được Notrelix. Kiểm tra mạng rồi thử lại.",
    back: "Quay lại đăng nhập",
  },
  register: {
    title: "Tạo tài khoản",
    lead: "Bắt đầu bằng email công việc. Chúng tôi gửi một thư để xác nhận email đó.",
    firstName: "Tên",
    lastName: "Họ",
    email: "Email công việc",
    emailPlaceholder: "ten@congty.vn",
    password: "Mật khẩu",
    passwordHint: "Ít nhất {{count}} ký tự.",
    show: "Hiện mật khẩu",
    hide: "Ẩn mật khẩu",
    termsBefore: "Tôi đồng ý với ",
    terms: "Điều khoản dịch vụ",
    termsBetween: " và ",
    privacy: "Chính sách quyền riêng tư",
    submit: "Tạo tài khoản",
    submitting: "Đang tạo…",
    haveAccount: "Đã có tài khoản?",
    signIn: "Đăng nhập",
    firstRequired: "Nhập tên của bạn.",
    lastRequired: "Nhập họ của bạn.",
    emailInvalid: "Nhập email dạng ten@congty.vn.",
    passwordShort: "Dùng ít nhất {{count}} ký tự.",
    termsRequired: "Hãy đồng ý với điều khoản để tạo tài khoản.",
    unreachable: "Chưa kết nối được Notrelix. Kiểm tra mạng rồi thử lại.",
    limited: "Bạn thử quá nhiều lần. Thử lại sau ít phút.",
    sentTitle: "Kiểm tra email của bạn",
    sentBody: "Chúng tôi đã gửi một thư tới ",
    sentBodyEnd:
      ". Mở thư để xác nhận email, rồi đăng nhập. Nếu email đã có tài khoản, thư sẽ nói rõ điều đó.",
    sentSpam: "Chưa thấy thư? Xem trong mục thư rác.",
    sentSignIn: "Tới trang đăng nhập",
    sentOther: "Dùng email khác",
  },
  invite: {
    title: "{{inviter}} mời bạn vào board {{board}} của {{org}}",
    workspaceTitle: "{{inviter}} mời bạn tham gia {{org}}",
    workspaceRoles: { member: "Thành viên", guest: "Khách" },
    workspaceSee: {
      member: "Các Board và Doc của không gian làm việc mở cho thành viên.",
      guest: "Chỉ các Board và Doc được chia sẻ với bạn.",
    },
    guest: "Khách",
    levels: {
      viewer: "Chỉ xem",
      commenter: "Có thể bình luận",
      editor: "Có thể sửa",
    },
    until: "đến {{date}}",
    seeTitle: "Bạn sẽ thấy gì",
    seeBody: "Chỉ board này. Bạn không thấy các không gian hay board khác.",
    emailLabel: "Email được mời",
    emailHint: "Lời mời gắn với email này, không đổi được.",
    mismatch:
      "Bạn đang đăng nhập là {{current}}; lời mời dành cho {{invited}}.",
    switchAccount: "Đổi tài khoản",
    emailNotConfirmed:
      "Hãy xác nhận email của bạn trước khi nhận lời mời này. Mở liên kết chúng tôi đã gửi, hoặc yêu cầu gửi lại.",
    resendEmail: "Gửi lại email xác nhận",
    resendingEmail: "Đang gửi…",
    resendSent: "Đã gửi lại liên kết xác nhận tới {{email}}.",
    resendFailed: "Chưa gửi được email xác nhận. Hãy thử lại sau ít phút.",
    refused:
      "Chưa nhận được lời mời này. Hãy thử lại, hoặc nhờ người đã mời bạn gửi lời mời mới.",
    nameLabel: "Họ và tên",
    passwordLabel: "Tạo mật khẩu",
    passwordHint: "Ít nhất {{count}} ký tự.",
    show: "Hiện mật khẩu",
    hide: "Ẩn mật khẩu",
    accept: "Chấp nhận và tạo tài khoản",
    acceptExisting: "Chấp nhận lời mời",
    accepting: "Đang chấp nhận…",
    decline: "Từ chối",
    declining: "Đang từ chối…",
    safe: "Lời mời chưa cho bạn quyền gì cho đến khi bạn chấp nhận. Bấm chấp nhận hai lần cũng an toàn, bạn chỉ được thêm một lần.",
    hasAccount: "Đã có tài khoản Notrelix?",
    signInToAccept: "Đăng nhập để chấp nhận",
    nameRequired: "Nhập họ và tên của bạn.",
    passwordShort: "Dùng ít nhất {{count}} ký tự.",
    unreachable: "Chưa kết nối được Notrelix. Kiểm tra mạng rồi thử lại.",
    unreachableTitle: "Chưa mở được lời mời",
    retry: "Thử lại",
    mobile: {
      accept: "Chấp nhận",
      yourAccess: "Quyền của bạn",
      boardOnlyTitle: "Chỉ board này",
      boardOnlyBody:
        "Bạn không thấy board, không gian hay thành viên khác của {{org}}.",
      sentTo:
        "Lời mời gửi tới {{email}}. Bạn chưa có quyền gì cho tới khi chấp nhận.",
    },
    declined: {
      title: "Bạn đã từ chối lời mời",
      body: "Chưa có gì được thêm vào tài khoản của bạn. Nếu bấm nhầm, nhờ {{inviter}} gửi lại một lời mời mới.",
    },
  },
  gone: {
    expiredTitle: "Lời mời đã hết hạn",
    expiredBody: "Lời mời đến {{org}} không còn dùng được.",
    expiredHelp: "Nhờ người đã mời bạn gửi lại một lời mời mới.",
    usedTitle: "Lời mời đã được dùng",
    usedBody: "Lời mời đến {{org}} đã được chấp nhận trước đó.",
    usedHelp: "Đăng nhập bằng tài khoản bạn đã tạo để mở board.",
    missingTitle: "Không tìm thấy lời mời này",
    missingBody: "Liên kết có thể chưa đầy đủ hoặc lời mời đã bị thu hồi.",
    missingHelp: "Nhờ người đã mời bạn gửi lại một lời mời mới.",
    toSignIn: "Về trang đăng nhập",
  },
  loading: "Đang tải",
};

export function authCopy(locale: "vi" | "en"): AuthCopy {
  return locale === "vi" ? vi : en;
}
