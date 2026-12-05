//! The macOS menu bar, as the App-Menu board draws it: Notrelix, Tệp, Sửa, Xem, Cửa sổ and Trợ giúp. The shortcut
//! shown beside an item is the key binding of its action (GPUI reads it from the keymap), so a menu and its shortcut
//! cannot drift apart: [`crate::bind_keys`] is the only place a shortcut is written.
use crate::{
    AddWorkspace, AllWorkspaces, CloseWindow, ExportCsv, GoInbox, HideApp, ImportData,
    MinimizeWindow, NewBoard, NewItem, NewWindow, OpenPreferences, OpenSearch, OpenWeb, Quit,
    ShowShortcuts, SignOut, SwitchWorkspace, ToggleZoom, copy,
};
use gpui_kit::{
    App, Global, Menu, MenuItem, OsAction, SystemMenuType,
    component::input::{Copy, Cut, Paste, Redo, SelectAll, Undo},
};
use uuid::Uuid;

/// What the menus show of the signed-in window: the workspaces (in the rail's order) and which one is open.
#[derive(Clone, Debug, Default, PartialEq, Eq)]
pub struct MenuState {
    pub workspaces: Vec<(Uuid, String)>,
    pub active: Option<Uuid>,
    pub signed_in: bool,
}

impl Global for MenuState {}

fn menu(name: &'static str, items: Vec<MenuItem>) -> Menu {
    Menu {
        name: name.into(),
        items,
        disabled: false,
    }
}

/// The menu bar for `state`. Items that act on a signed-in window are present but disabled before sign-in.
pub fn build(state: &MenuState) -> Vec<Menu> {
    let on = state.signed_in;
    let mut switch: Vec<MenuItem> = vec![
        MenuItem::action(copy::ALL_WORKSPACES, AllWorkspaces).disabled(!on),
        MenuItem::separator(),
    ];
    for (index, (id, name)) in state.workspaces.iter().enumerate() {
        switch.push(
            MenuItem::action(name.clone(), SwitchWorkspace(index))
                .checked(state.active == Some(*id))
                .disabled(!on),
        );
    }
    switch.push(MenuItem::separator());
    switch.push(MenuItem::action(copy::MENU_ADD_WORKSPACE, AddWorkspace).disabled(!on));

    vec![
        menu(
            "Notrelix",
            vec![
                MenuItem::action(copy::MENU_PREFERENCES, OpenPreferences),
                MenuItem::separator(),
                MenuItem::action(copy::MENU_SIGN_OUT, SignOut).disabled(!on),
                MenuItem::separator(),
                MenuItem::os_submenu(copy::MENU_SERVICES, SystemMenuType::Services),
                MenuItem::separator(),
                MenuItem::action(copy::MENU_HIDE, HideApp),
                MenuItem::action(copy::MENU_QUIT, Quit),
            ],
        ),
        menu(
            copy::MENU_FILE,
            vec![
                MenuItem::action(copy::MENU_NEW_ITEM, NewItem).disabled(!on),
                MenuItem::action(copy::MENU_NEW_BOARD, NewBoard).disabled(!on),
                MenuItem::action(copy::MENU_NEW_WINDOW, NewWindow).disabled(!on),
                MenuItem::separator(),
                MenuItem::submenu(menu(copy::MENU_SWITCH_WORKSPACE, switch)),
                MenuItem::separator(),
                MenuItem::action(copy::MENU_IMPORT, ImportData).disabled(!on),
                // Exporting a board needs the board screen, which the desktop does not have yet.
                MenuItem::action(copy::MENU_EXPORT_CSV, ExportCsv).disabled(true),
                MenuItem::separator(),
                MenuItem::action(copy::MENU_CLOSE_WINDOW, CloseWindow),
            ],
        ),
        menu(
            copy::MENU_EDIT,
            vec![
                MenuItem::os_action(copy::MENU_UNDO, Undo, OsAction::Undo),
                MenuItem::os_action(copy::MENU_REDO, Redo, OsAction::Redo),
                MenuItem::separator(),
                MenuItem::os_action(copy::MENU_CUT, Cut, OsAction::Cut),
                MenuItem::os_action(copy::MENU_COPY, Copy, OsAction::Copy),
                MenuItem::os_action(copy::MENU_PASTE, Paste, OsAction::Paste),
                MenuItem::separator(),
                MenuItem::os_action(copy::MENU_SELECT_ALL, SelectAll, OsAction::SelectAll),
            ],
        ),
        menu(
            copy::MENU_VIEW,
            vec![
                MenuItem::action(copy::SC_OPEN_PALETTE, OpenSearch).disabled(!on),
                MenuItem::action(copy::SC_GO_INBOX, GoInbox).disabled(!on),
            ],
        ),
        menu(
            copy::MENU_WINDOW,
            vec![
                MenuItem::action(copy::MENU_MINIMIZE, MinimizeWindow),
                MenuItem::action(copy::MENU_ZOOM, ToggleZoom),
            ],
        ),
        menu(
            copy::MENU_HELP,
            vec![
                MenuItem::action(copy::MENU_SHORTCUTS_HELP, ShowShortcuts),
                MenuItem::action(copy::MENU_OPEN_WEB, OpenWeb).disabled(!on),
            ],
        ),
    ]
}

/// Changes what the menus show and draws the bar again when it differs.
pub fn update(cx: &mut App, change: impl FnOnce(&mut MenuState)) {
    let mut state = cx.try_global::<MenuState>().cloned().unwrap_or_default();
    let before = state.clone();
    change(&mut state);
    if state != before || cx.try_global::<MenuState>().is_none() {
        cx.set_menus(build(&state));
        cx.set_global(state);
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    fn names(menu: &Menu) -> Vec<String> {
        menu.items
            .iter()
            .filter_map(|i| match i {
                MenuItem::Action { name, .. } => Some(name.to_string()),
                MenuItem::Submenu(m) => Some(m.name.to_string()),
                _ => None,
            })
            .collect()
    }

    fn state() -> MenuState {
        MenuState {
            workspaces: vec![
                (Uuid::from_u128(1), "Minh An Group".into()),
                (Uuid::from_u128(2), "Minh An Retail".into()),
                (Uuid::from_u128(3), "Công ty Bình Phát".into()),
            ],
            active: Some(Uuid::from_u128(1)),
            signed_in: true,
        }
    }

    #[test]
    fn the_bar_has_the_boards_six_menus_in_order() {
        let bar = build(&state());
        let titles: Vec<String> = bar.iter().map(|m| m.name.to_string()).collect();
        assert_eq!(
            titles,
            ["Notrelix", "Tệp", "Sửa", "Xem", "Cửa sổ", "Trợ giúp"]
        );
    }

    #[test]
    fn tep_lists_the_boards_items_and_the_workspaces() {
        let bar = build(&state());
        assert_eq!(
            names(&bar[1]),
            [
                "Thêm việc mới",
                "Thêm board mới",
                "Mở cửa sổ mới",
                "Chuyển workspace",
                "Nhập dữ liệu…",
                "Xuất board ra CSV…",
                "Đóng cửa sổ"
            ]
        );
        let Some(MenuItem::Submenu(switch)) = bar[1]
            .items
            .iter()
            .find(|i| matches!(i, MenuItem::Submenu(_)))
        else {
            panic!("the workspace submenu");
        };
        assert_eq!(
            names(switch),
            [
                "Tất cả workspace",
                "Minh An Group",
                "Minh An Retail",
                "Công ty Bình Phát",
                "Thêm workspace…"
            ]
        );
        // The open workspace carries the check, the export is greyed out.
        let checked: Vec<String> = switch
            .items
            .iter()
            .filter(|i| i.is_checked())
            .filter_map(|i| match i {
                MenuItem::Action { name, .. } => Some(name.to_string()),
                _ => None,
            })
            .collect();
        assert_eq!(checked, ["Minh An Group"]);
        let export_disabled = bar[1].items.iter().any(|i| {
            matches!(i, MenuItem::Action { name, disabled: true, .. } if name.as_ref() == "Xuất board ra CSV…")
        });
        assert!(export_disabled);
    }

    #[test]
    fn the_app_menu_has_preferences_and_quit() {
        let bar = build(&state());
        let app = names(&bar[0]);
        assert!(app.contains(&"Tuỳ chọn…".to_owned()));
        assert!(app.contains(&"Đăng xuất".to_owned()));
        assert_eq!(app.last().map(String::as_str), Some("Thoát Notrelix"));
    }

    #[test]
    fn before_sign_in_the_items_that_need_a_workspace_are_disabled() {
        let bar = build(&MenuState::default());
        let disabled = |menu: &Menu, label: &str| {
            menu.items.iter().any(|i| {
                matches!(i, MenuItem::Action { name, disabled: true, .. } if name.as_ref() == label)
            })
        };
        assert!(disabled(&bar[1], "Thêm việc mới"));
        assert!(disabled(&bar[0], "Đăng xuất"));
        assert!(!disabled(&bar[0], "Thoát Notrelix"));
        assert!(!disabled(&bar[0], "Tuỳ chọn…"));
    }
}
