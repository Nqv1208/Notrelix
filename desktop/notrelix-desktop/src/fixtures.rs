//! Scripted stand-ins for the backend, for the screenshot harness and UI tests. Nothing here runs in the app.
use crate::sign_in::{BoxFuture, SignInBackend};
use gpui_kit::App;
use nx_api::{ApiError, LoginOutcome, NativeStart, Provider, Secret, SignInMethod};
use std::{cell::RefCell, rc::Rc};

/// The flow id the scripted starts answer, which the callbacks of a test must carry back.
pub const FLOW_ID: &str = "flow-1";

/// Answers each call with a fixed result, or never answers (`hold`), which is how the loading state is held still.
#[derive(Clone)]
pub struct Scripted {
    pub identify: Result<SignInMethod, ApiError>,
    pub login: Result<LoginOutcome, ApiError>,
    /// A provider start: the address the browser opens.
    pub start_provider: Result<NativeStart, ApiError>,
    /// The company start: the address the browser opens.
    pub start_sso: Result<NativeStart, ApiError>,
    pub exchange: Result<LoginOutcome, ApiError>,
    pub verify_mfa: Result<LoginOutcome, ApiError>,
    pub hold: bool,
    /// Every call made, as `identify:<email>`, `login:<email>:<password>`, `start_provider:<slug>`, `start_sso:<email>`, `open:<url>`,
    /// `exchange` or `verify_mfa:<code>`. Secrets (the verifier, the challenge) are never recorded.
    pub calls: Rc<RefCell<Vec<String>>>,
    /// The PKCE challenge of the last browser start, which a test checks against what the page was opened with.
    pub challenge: Rc<RefCell<Option<String>>>,
}

impl Default for Scripted {
    fn default() -> Self {
        Self {
            identify: Ok(SignInMethod::Password),
            login: Ok(LoginOutcome::SignedIn),
            start_provider: Ok(NativeStart {
                url: "https://idp.example.test/provider".to_owned(),
                flow_id: FLOW_ID.to_owned(),
            }),
            start_sso: Ok(NativeStart {
                url: "https://idp.example.test/authorize".to_owned(),
                flow_id: FLOW_ID.to_owned(),
            }),
            exchange: Ok(LoginOutcome::SignedIn),
            verify_mfa: Ok(LoginOutcome::SignedIn),
            hold: false,
            calls: Rc::default(),
            challenge: Rc::default(),
        }
    }
}

impl Scripted {
    fn answer<T: Clone + 'static>(&self, answer: &T) -> BoxFuture<T> {
        let (answer, hold) = (answer.clone(), self.hold);
        Box::pin(async move {
            if hold {
                std::future::pending::<()>().await;
            }
            answer
        })
    }

    fn record(&self, call: String) {
        self.calls.borrow_mut().push(call);
    }
}

impl SignInBackend for Scripted {
    fn identify(&self, email: String) -> BoxFuture<Result<SignInMethod, ApiError>> {
        self.record(format!("identify:{email}"));
        self.answer(&self.identify)
    }

    fn login(&self, email: String, password: String) -> BoxFuture<Result<LoginOutcome, ApiError>> {
        self.record(format!("login:{email}:{password}"));
        self.answer(&self.login)
    }

    fn start_provider(
        &self,
        provider: Provider,
        challenge: String,
    ) -> BoxFuture<Result<NativeStart, ApiError>> {
        self.record(format!("start_provider:{}", provider.slug()));
        *self.challenge.borrow_mut() = Some(challenge);
        self.answer(&self.start_provider)
    }

    fn start_sso(
        &self,
        email: String,
        challenge: String,
    ) -> BoxFuture<Result<NativeStart, ApiError>> {
        self.record(format!("start_sso:{email}"));
        *self.challenge.borrow_mut() = Some(challenge);
        self.answer(&self.start_sso)
    }

    fn exchange(&self, _: Secret, _: Secret) -> BoxFuture<Result<LoginOutcome, ApiError>> {
        self.record("exchange".to_owned());
        self.answer(&self.exchange)
    }

    fn verify_mfa(&self, _: Secret, code: String) -> BoxFuture<Result<LoginOutcome, ApiError>> {
        self.record(format!("verify_mfa:{code}"));
        self.answer(&self.verify_mfa)
    }

    /// Records the address instead of opening a browser.
    fn open_url(&self, url: &str, _: &mut App) {
        self.record(format!("open:{url}"));
    }
}

/// The Main board's data, seeded into the query cache, so the screenshot harness and the tests draw the board
/// without a server. The board's own numbers disagree with each other in places (its overdue card says 3 and its
/// list shows 1; its sidebar says 5 open items and its list has 6); the fixture follows the list and the rest
/// follows from the data.
pub mod main_board {
    use crate::{deps::Deps, format};
    use chrono::{DateTime, FixedOffset, Utc};
    use gpui_kit::App;
    use nx_api::{
        AccountScope, SessionUser, Workspace,
        cache::QueryCache,
        home::{
            Board, Bucket, Doc, HomeFeed, InboxSummary, MyWork, Progress, Reply, ReplyKind, Space,
            SpaceProgress, TargetKind, WorkItem, WorkStatus, WorkspaceRow, WorkspaceUnread,
        },
        keys,
    };
    use nx_ui::{AvatarTone, MarkTone};
    use std::{collections::HashMap, path::PathBuf, rc::Rc};
    use uuid::Uuid;

    /// Monday 12 October 2026, 09:41 in Vietnam.
    pub fn now() -> DateTime<Utc> {
        "2026-10-12T02:41:00Z".parse().expect("a timestamp")
    }

    pub fn offset() -> FixedOffset {
        FixedOffset::east_opt(7 * 3600).expect("offset")
    }

    pub fn deps(state_dir: Option<PathBuf>) -> Deps {
        Deps {
            state_dir,
            clock: Rc::new(now),
            offset: offset(),
            open_url: Rc::new(|_, _| {}),
        }
    }

    /// An id whose tile takes `tone`: a workspace keeps its colour for good, and the board's three are blue, green
    /// and violet.
    fn id_with_tone(seed: u128, tone: MarkTone) -> Uuid {
        (seed..)
            .map(Uuid::from_u128)
            .find(|id| format::workspace_tone(*id) == tone)
            .expect("a tone is hit within a few tries")
    }

    /// The person whose avatar is green on the board.
    pub fn user() -> Uuid {
        person_with_tone(0xa0, AvatarTone::Green)
    }

    fn person_with_tone(seed: u128, tone: AvatarTone) -> Uuid {
        (seed..)
            .map(Uuid::from_u128)
            .find(|id| format::person_tone(Some(*id)) == tone)
            .expect("a tone is hit within a few tries")
    }
    pub const ACCOUNT: Uuid = Uuid::from_u128(0xac);

    pub struct Ids {
        pub active: Uuid,
        pub retail: Uuid,
        pub binh_phat: Uuid,
        pub tech: Uuid,
        pub accounting: Uuid,
        pub erp: Uuid,
        pub sprint: Uuid,
        pub close: Uuid,
        pub approval: Uuid,
    }

    pub fn ids() -> Ids {
        Ids {
            active: id_with_tone(0x100, MarkTone::Accent),
            retail: id_with_tone(0x200, MarkTone::Success),
            binh_phat: id_with_tone(0x300, MarkTone::Violet),
            tech: Uuid::from_u128(0x501),
            accounting: Uuid::from_u128(0x502),
            erp: Uuid::from_u128(0x601),
            sprint: Uuid::from_u128(0x602),
            close: Uuid::from_u128(0x603),
            approval: Uuid::from_u128(0x701),
        }
    }

    pub fn scope(ids: &Ids) -> AccountScope {
        AccountScope {
            user: SessionUser {
                id: user().to_string(),
                email: "ha.nguyen@minhan.vn".into(),
                name: "Nguyễn Thu Hà".into(),
                avatar_url: None,
            },
            account_id: Some(ACCOUNT),
            workspaces: [
                (ids.active, "Minh An Group"),
                (ids.retail, "Minh Retail"),
                (ids.binh_phat, "Bình Phát"),
            ]
            .into_iter()
            .map(|(id, name)| Workspace {
                id,
                name: name.into(),
                slug: String::new(),
            })
            .collect(),
            personal_workspace_status: None,
        }
    }

    fn item(
        n: u128,
        board: Uuid,
        key: &str,
        name: &str,
        due: &str,
        status: (&str, Bucket),
    ) -> WorkItem {
        WorkItem {
            id: Uuid::from_u128(0x800 + n),
            board_id: board,
            key: Some(key.into()),
            name: name.into(),
            due_at: Some(due.parse().expect("a timestamp")),
            status: Some(WorkStatus {
                label: status.0.into(),
                bucket: status.1,
            }),
        }
    }

    /// Puts everything the shell and Home read into the cache, as if it had just been fetched.
    pub fn seed(cx: &mut App, ids: &Ids) {
        let w = ids.active;
        let boards = vec![
            Board {
                id: ids.erp,
                title: "Triển khai ERP Q4".into(),
                space_id: Some(ids.tech),
                space_name: Some("Công nghệ".into()),
            },
            Board {
                id: ids.sprint,
                title: "Sprint tháng 10".into(),
                space_id: Some(ids.tech),
                space_name: Some("Công nghệ".into()),
            },
            Board {
                id: ids.close,
                title: "Đóng sổ tháng 10".into(),
                space_id: Some(ids.accounting),
                space_name: Some("Kế toán".into()),
            },
        ];
        let spaces = [
            (ids.tech, "Công nghệ", "a"),
            (ids.accounting, "Kế toán", "b"),
            (Uuid::from_u128(0x503), "Nhân sự", "c"),
            (Uuid::from_u128(0x504), "Kinh doanh", "d"),
        ]
        .into_iter()
        .map(|(id, name, position)| Space {
            id,
            parent: None,
            name: name.into(),
            position: position.into(),
        })
        .collect::<Vec<_>>();
        let docs = vec![
            Doc {
                id: Uuid::from_u128(0x901),
                title: "Tài liệu kỹ thuật".into(),
                space_id: Some(ids.tech),
                parent: None,
            },
            Doc {
                id: Uuid::from_u128(0x902),
                title: "Quy trình nhập hoá đơn đầu vào".into(),
                space_id: Some(ids.accounting),
                parent: None,
            },
        ];
        let open = |n, board, key, name, due, status| item(n, board, key, name, due, status);
        let work = MyWork {
            open: vec![
                open(
                    1,
                    ids.erp,
                    "ERP-142",
                    "Chuyển dữ liệu khách hàng từ hệ thống cũ sang ERP",
                    "2026-10-09T05:00:00Z",
                    ("Đang làm", Bucket::Doing),
                ),
                open(
                    2,
                    ids.erp,
                    "ERP-144",
                    "Kiểm thử phân hệ công nợ với số liệu tháng 9",
                    "2026-10-11T17:00:00Z",
                    ("Đang làm", Bucket::Doing),
                ),
                open(
                    3,
                    ids.close,
                    "KT-27",
                    "Đối chiếu sao kê ngân hàng tháng 9",
                    "2026-10-12T10:00:00Z",
                    ("Cần làm", Bucket::Todo),
                ),
                open(
                    4,
                    ids.erp,
                    "ERP-138",
                    "Thiết lập đăng nhập một lần (SSO) cho toàn công ty",
                    "2026-10-11T17:00:00Z",
                    ("Chờ duyệt", Bucket::Review),
                ),
                open(
                    5,
                    ids.erp,
                    "ERP-155",
                    "Soạn biên bản họp chốt phạm vi giai đoạn 2",
                    "2026-10-11T17:00:00Z",
                    ("Cần làm", Bucket::Todo),
                ),
                open(
                    6,
                    ids.close,
                    "KT-31",
                    "Gửi báo cáo công nợ đầu kỳ cho Kế toán trưởng",
                    "2026-10-11T17:00:00Z",
                    ("Cần làm", Bucket::Todo),
                ),
            ],
        };
        let feed = HomeFeed {
            replies: vec![
                Reply {
                    id: ids.approval,
                    kind: ReplyKind::Approval,
                    actor: "Trần Minh Quân".into(),
                    actor_id: Some(person_with_tone(0xb1, AvatarTone::Blue)),
                    created_at: now() - chrono::Duration::minutes(12),
                    text: "gửi bạn duyệt “Thiết lập đăng nhập một lần (SSO)”".into(),
                    target_kind: TargetKind::Item,
                    target_id: Uuid::from_u128(0x804),
                    board_id: Some(ids.erp),
                    key: Some("ERP-138".into()),
                    title: Some("Thiết lập đăng nhập một lần (SSO)".into()),
                },
                Reply {
                    id: Uuid::from_u128(0x702),
                    kind: ReplyKind::Mention,
                    actor: "Lý Thu Trang".into(),
                    actor_id: Some(person_with_tone(0xb2, AvatarTone::Teal)),
                    created_at: now() - chrono::Duration::hours(1),
                    text: "nhắc tên bạn trong “Quy trình nhập hoá đơn đầu vào”".into(),
                    target_kind: TargetKind::Doc,
                    target_id: Uuid::from_u128(0x902),
                    board_id: None,
                    key: None,
                    title: Some("Quy trình nhập hoá đơn đầu vào".into()),
                },
            ],
            approvals_pending: 1,
            mentions_unread: 1,
        };
        QueryCache::seed(
            cx,
            keys::workspaces(ACCOUNT),
            vec![
                WorkspaceRow {
                    id: ids.active,
                    name: "Minh An Group".into(),
                },
                WorkspaceRow {
                    id: ids.retail,
                    name: "Minh Retail".into(),
                },
                WorkspaceRow {
                    id: ids.binh_phat,
                    name: "Bình Phát".into(),
                },
            ],
        );
        QueryCache::seed(
            cx,
            keys::inbox_summary(ACCOUNT),
            InboxSummary {
                per_workspace: vec![
                    WorkspaceUnread {
                        workspace_id: ids.active,
                        unread: 8,
                        has_mention: true,
                    },
                    WorkspaceUnread {
                        workspace_id: ids.retail,
                        unread: 3,
                        has_mention: false,
                    },
                    WorkspaceUnread {
                        workspace_id: ids.binh_phat,
                        unread: 0,
                        has_mention: true,
                    },
                ],
                total: 11,
            },
        );
        QueryCache::seed(cx, keys::my_work(w), work);
        QueryCache::seed(cx, keys::home_feed(w), feed);
        QueryCache::seed(cx, keys::chat_unread(w), 4i32);
        QueryCache::seed(cx, keys::space_tree(w), spaces);
        QueryCache::seed(cx, keys::boards(w), boards);
        QueryCache::seed(cx, keys::docs(w), docs);
        QueryCache::seed(cx, keys::recents(w), vec![ids.erp, ids.close, ids.sprint]);
        let progress = |done_total: [(Uuid, i32, i32); 2]| SpaceProgress {
            boards: done_total
                .into_iter()
                .map(|(id, done, total)| (id, Progress { done, total }))
                .collect::<HashMap<_, _>>(),
        };
        QueryCache::seed(
            cx,
            keys::space_overview(w, ids.tech),
            progress([(ids.erp, 5, 16), (ids.sprint, 11, 20)]),
        );
        QueryCache::seed(
            cx,
            keys::space_overview(w, ids.accounting),
            progress([(ids.close, 9, 14), (ids.close, 9, 14)]),
        );
    }
}

/// Board-Kanban and Item-Popup: the Triển khai ERP Q4 board and the item ERP-142, as the boards draw them.
pub mod kanban_board {
    use super::main_board;
    use crate::{deps::Deps, format};
    use chrono::{DateTime, Utc};
    use gpui_kit::App;
    use nx_api::{
        board::{
            Board, Card, Checklist, ChecklistItem, Comment, Field, Group, Item, Person, Status,
        },
        cache::QueryCache,
        home::Bucket,
        keys,
    };
    use nx_ui::AvatarTone;
    use std::collections::HashMap;
    use uuid::Uuid;

    /// Monday 12 October 2026, 11:30 in Vietnam: after the comments the popup shows.
    pub fn now() -> DateTime<Utc> {
        "2026-10-12T04:30:00Z".parse().expect("a timestamp")
    }

    pub fn deps() -> Deps {
        Deps {
            clock: std::rc::Rc::new(now),
            ..main_board::deps(None)
        }
    }

    fn id(n: u128) -> Uuid {
        Uuid::from_u128(0xb000 + n)
    }

    fn with_tone(seed: u128, tone: AvatarTone) -> Uuid {
        (seed..)
            .map(Uuid::from_u128)
            .find(|id| format::person_tone(Some(*id)) == tone)
            .expect("a tone is hit within a few tries")
    }

    /// The people of the board, in the order its avatars stack: TQ, NH, LP, PH, then the rest.
    pub fn people() -> Vec<Person> {
        let named = |seed: u128, name: &str, tone: AvatarTone| Person {
            id: Some(with_tone(seed, tone)),
            name: name.into(),
        };
        let mut people = vec![
            named(0x1000, "Trần Minh Quân", AvatarTone::Blue),
            named(0x2000, "Nguyễn Thu Hà", AvatarTone::Green),
            named(0x3000, "Lê Hoài Phương", AvatarTone::Amber),
            named(0x4000, "Phạm Văn Hùng", AvatarTone::Violet),
            named(0x5000, "Vũ Thanh Tùng", AvatarTone::Teal),
            named(0x6000, "Đỗ Thị Lan", AvatarTone::Rose),
            named(0x7000, "Hoàng Việt Anh", AvatarTone::Green),
            named(0x8000, "Lương Văn Tài", AvatarTone::Teal),
        ];
        for n in 0..4u128 {
            people.push(Person {
                id: Some(Uuid::from_u128(0x9000 + n)),
                name: format!("Thành viên {}", n + 1),
            });
        }
        people
    }

    fn who(initials: &str) -> Person {
        let people = people();
        let at = match initials {
            "TQ" => 0,
            "NH" => 1,
            "LP" => 2,
            "PH" => 3,
            "VT" => 4,
            "ĐL" => 5,
            "HA" => 6,
            _ => 7,
        };
        people[at].clone()
    }

    pub const STATUS_TODO: Uuid = Uuid::from_u128(0xb100);
    pub const STATUS_DOING: Uuid = Uuid::from_u128(0xb101);
    pub const STATUS_REVIEW: Uuid = Uuid::from_u128(0xb102);
    pub const STATUS_DONE: Uuid = Uuid::from_u128(0xb103);
    pub const GROUP: Uuid = Uuid::from_u128(0xb200);
    /// The item the popup shows.
    pub const ITEM: Uuid = Uuid::from_u128(0xb00e);
    const PRIORITY_URGENT: Uuid = Uuid::from_u128(0xb300);
    const FIELD_MODULE: Uuid = Uuid::from_u128(0xb401);
    const FIELD_ESTIMATE: Uuid = Uuid::from_u128(0xb402);
    const MODULE_ACCOUNTING: Uuid = Uuid::from_u128(0xb501);

    #[allow(clippy::too_many_arguments)]
    fn card(
        n: u128,
        key: &str,
        title: &str,
        status: Uuid,
        due: &str,
        label: Option<&str>,
        checklist: (i32, i32),
        assignee: Option<&str>,
    ) -> Card {
        Card {
            id: if key == "ERP-142" { ITEM } else { id(n) },
            key: Some(key.into()),
            title: title.into(),
            version: 3,
            group: GROUP,
            status: Some(status),
            due: Some(due.parse().expect("a timestamp")),
            assignees: assignee.map(who).into_iter().collect(),
            labels: label.map(str::to_owned).into_iter().collect(),
            checklist,
            pending: false,
        }
    }

    pub fn board(ids: &main_board::Ids) -> Board {
        let status = |id: Uuid, name: &str, bucket: Bucket| Status {
            id,
            name: name.into(),
            bucket,
        };
        // The card's due dates are local days at 00:00 +07, which is 17:00 UTC the day before.
        let d = |day: u32| format!("2026-10-{:02}T17:00:00Z", day - 1);
        let cards = vec![
            card(
                150,
                "ERP-150",
                "Cấu hình máy in hoá đơn cho chi nhánh Đà Nẵng",
                STATUS_TODO,
                &d(20),
                None,
                (0, 0),
                Some("VT"),
            ),
            card(
                142,
                "ERP-142",
                "Chuyển dữ liệu khách hàng từ hệ thống cũ sang ERP",
                STATUS_DOING,
                &d(9),
                Some("Dữ liệu"),
                (2, 5),
                Some("TQ"),
            ),
            card(
                138,
                "ERP-138",
                "Thiết lập đăng nhập một lần (SSO) cho toàn công ty",
                STATUS_REVIEW,
                &d(12),
                Some("Bảo mật"),
                (0, 0),
                Some("TQ"),
            ),
            card(
                130,
                "ERP-130",
                "Khảo sát quy trình mua hàng",
                STATUS_DONE,
                &d(2),
                None,
                (0, 0),
                Some("NH"),
            ),
            card(
                151,
                "ERP-151",
                "Soạn tài liệu hướng dẫn cho phòng Kế toán",
                STATUS_TODO,
                &d(22),
                Some("Tài liệu"),
                (0, 0),
                Some("NH"),
            ),
            card(
                149,
                "ERP-149",
                "Tối ưu truy vấn báo cáo công nợ",
                STATUS_DOING,
                &d(15),
                None,
                (1, 4),
                Some("LP"),
            ),
            card(
                140,
                "ERP-140",
                "Ký hợp đồng bảo trì với nhà cung cấp",
                STATUS_REVIEW,
                &d(14),
                None,
                (0, 0),
                Some("LT"),
            ),
            card(
                131,
                "ERP-131",
                "Chốt phạm vi giai đoạn 1",
                STATUS_DONE,
                &d(3),
                None,
                (0, 0),
                Some("HA"),
            ),
            card(
                152,
                "ERP-152",
                "Thiết lập phân quyền theo chức danh",
                STATUS_TODO,
                &d(24),
                None,
                (0, 0),
                None,
            ),
            card(
                146,
                "ERP-146",
                "Đồng bộ danh mục sản phẩm sang kho",
                STATUS_DOING,
                &d(16),
                None,
                (0, 0),
                Some("PH"),
            ),
            card(
                141,
                "ERP-141",
                "Báo cáo rủi ro dữ liệu giai đoạn 1",
                STATUS_REVIEW,
                &d(15),
                None,
                (0, 0),
                Some("VT"),
            ),
            card(
                135,
                "ERP-135",
                "Cài đặt môi trường UAT",
                STATUS_DONE,
                &d(6),
                None,
                (0, 0),
                Some("LP"),
            ),
            card(
                153,
                "ERP-153",
                "Lên kế hoạch đào tạo người dùng cuối",
                STATUS_TODO,
                &d(27),
                None,
                (0, 0),
                Some("PH"),
            ),
            card(
                147,
                "ERP-147",
                "Kiểm thử tích hợp cổng thanh toán",
                STATUS_DOING,
                &d(18),
                None,
                (0, 0),
                Some("ĐL"),
            ),
            card(
                136,
                "ERP-136",
                "Họp khởi động với nhà cung cấp",
                STATUS_DONE,
                &d(7),
                None,
                (0, 0),
                Some("PH"),
            ),
            card(
                148,
                "ERP-148",
                "Chuẩn hoá danh mục tài khoản kế toán",
                STATUS_DOING,
                &d(19),
                None,
                (0, 0),
                Some("NH"),
            ),
        ];
        let _ = ids;
        Board {
            id: ids.erp,
            title: "Triển khai ERP Q4".into(),
            description: Some("Go-live 01/11".into()),
            space_id: Some(ids.tech),
            status_field: Some(id(0x10)),
            statuses: vec![
                status(STATUS_TODO, "Cần làm", Bucket::Todo),
                status(STATUS_DOING, "Đang làm", Bucket::Doing),
                status(STATUS_REVIEW, "Chờ duyệt", Bucket::Review),
                status(STATUS_DONE, "Hoàn thành", Bucket::Done),
            ],
            option_names: HashMap::from([(PRIORITY_URGENT, "Khẩn".to_owned())]),
            fields: vec![
                Field {
                    id: FIELD_MODULE,
                    name: "Phân hệ".into(),
                    kind: "select".into(),
                    system: false,
                    options: vec![(MODULE_ACCOUNTING, "Kế toán".into())],
                },
                Field {
                    id: FIELD_ESTIMATE,
                    name: "Ước lượng".into(),
                    kind: "text".into(),
                    system: false,
                    options: vec![],
                },
            ],
            groups: vec![Group {
                id: GROUP,
                title: "Việc".into(),
                cards,
            }],
            members: people(),
            total: 16,
        }
    }

    pub fn item() -> Item {
        let sub = |title: &str, done: bool| ChecklistItem {
            title: title.into(),
            done,
        };
        Item {
            id: ITEM,
            board: Uuid::from_u128(0x601),
            group: GROUP,
            key: Some("ERP-142".into()),
            title: "Chuyển dữ liệu khách hàng từ hệ thống cũ sang ERP".into(),
            description: "Chuyển 48.200 hồ sơ khách hàng từ phần mềm bán hàng cũ. Giữ nguyên mã khách hàng, gộp bản ghi trùng theo mã số thuế, đối chiếu công nợ đầu kỳ với phòng Kế toán trước khi chốt.".into(),
            version: 3,
            status: Some(STATUS_DOING),
            priority: Some(PRIORITY_URGENT),
            due: Some("2026-10-08T17:00:00Z".parse().expect("a timestamp")),
            created: Some("2026-09-28T03:00:00Z".parse().expect("a timestamp")),
            assignees: vec![who("TQ")],
            labels: vec!["Dữ liệu".into(), "Chuyển đổi".into()],
            checklists: vec![Checklist {
                title: "Việc con".into(),
                items: vec![
                    sub("Xuất dữ liệu từ hệ thống cũ", true),
                    sub("Làm sạch mã số thuế trùng", true),
                    sub("Nhập thử 500 hồ sơ lên UAT", false),
                    sub("Đối chiếu công nợ đầu kỳ với Kế toán", false),
                ],
            }],
            completed: false,
            archived: false,
            field_values: HashMap::from([
                (FIELD_MODULE, serde_json::json!(MODULE_ACCOUNTING.to_string())),
                (FIELD_ESTIMATE, serde_json::json!("40 giờ")),
            ]),
        }
    }

    pub fn comments() -> Vec<Comment> {
        let comment = |n: u128, who_: &str, at: &str, text: &str| Comment {
            id: Some(id(0x700 + n)),
            author: who(who_),
            text: text.into(),
            at: Some(at.parse().expect("a timestamp")),
            pending: false,
        };
        vec![
            comment(
                1,
                "NH",
                "2026-10-12T03:12:00Z",
                "Chiều nay mình họp với Kế toán để chốt bước gộp bản ghi. Quân cập nhật tiến độ UAT trước 15:00 giúp mình nhé.",
            ),
            comment(
                2,
                "TQ",
                "2026-10-12T03:05:00Z",
                "Đã nhập xong 48.200 hồ sơ lên UAT, còn lệch 2 khách do trùng mã số thuế.",
            ),
        ]
    }

    /// Everything the shell, the board and the popup read, as if it had just been fetched.
    pub fn seed(cx: &mut App, ids: &main_board::Ids) {
        main_board::seed(cx, ids);
        let w = ids.active;
        let board = board(ids);
        let mut item = item();
        item.board = ids.erp;
        QueryCache::seed(cx, keys::board_full(w, ids.erp), board);
        QueryCache::seed(cx, keys::item(w, ITEM), item);
        QueryCache::seed(cx, keys::item_comments(w, ITEM), comments());
    }
}
