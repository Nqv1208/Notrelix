# Notrelix mockups, October 2026 (reference copy)

Source canvas: https://claude.ai/artifact/18L4jUXGfdXh7Wn9YQvA2x, version 46; the other artboards of the canvas added from version 1793934513-82f7 (2026-11-06).

**Reference only. Product docs and code are authoritative; these files never ship.** They exist so the built UI can be compared with the approved design. Mockup world data (Minh An Group, Nguyễn Thu Hà, ...) may appear only in `src/verification/*` fixtures and stories of the product, never in product code.

## Layout

```text
README.md        this index
render.py        renders one screen state to static HTML
decisions.md     shared review decisions from the design review
briefs/          the design briefs the screens were produced from
  mobile.md  tablet.md  group4.md
src/             every artboard of the canvas (191 .dc.html: the Final-* screens, the BC-*, WM-*, Kanban-*, Gov-Roles-* and Acc-Admin-* state boards), copied unchanged
```

## Render a state

`render.py` resolves `src/` next to itself, so it runs from any directory. It needs only the Python standard library and `node`.

```bash
python3 -I docs/design/mockups/2026-10/render.py Final-Board.dc.html /tmp/board.html state=chi-xem mode=sang nav=an
open /tmp/board.html
```

Arguments: `<File.dc.html> <out.html> key=value ...`. Keys are the props listed in the table below. A prop you omit takes the default declared in the file, which is always the first value listed below (for example `Final-Table` defaults to `state=chon-nhieu`). `mode` is `sang` (light) or `dem` (dark) in every file; the table omits it. `nav` is the Notrelix system rail (`an` hidden, `hien-de` overlay, `hien-day` pinned); `sidebar` is the tablet sidebar (`mo` open, `thu-gon` collapsed).

## Screen index

Device comes from the file's preview size. Phase and owner come from the roadmap; `P17+` is tablet then native mobile, built after the web screens, and the owner column then names the responsive or native owner with the web owner in brackets.

| File | Device | Props and values | Roadmap phase | Owner package |
|---|---|---|---|---|
| `Final-Account.dc.html` | Desktop 1440 | `state`: `giao-dien`, `giao-dien-san-ho`, `ho-so`, `bao-mat`, `thong-bao`, `workspace`; `nav`: `an`, `hien-de`, `hien-day` | P12 | features/account |
| `Final-Auth.dc.html` | Desktop 1440 | `state`: `email`, `mat-khau`, `sso`, `xac-minh`, `loi`, `quen-mat-khau`, `da-gui`, `loi-moi`, `het-han` | P12 | features/auth |
| `Final-Automation.dc.html` | Desktop 1440 | `state`: `soan`, `chon-su-kien`, `chon-hanh-dong`, `lich`, `sua-khi-dang-bat`, `loi-cau-hinh`, `nhat-ky`, `lan-chay-loi`; `nav`: `an`, `hien-de`, `hien-day` | P13 | product/automation |
| `Final-Billing.dc.html` | Desktop 1440 | `state`: `tong-quan`, `so-sanh-goi`, `mua-cho`, `dang-xu-ly`, `hoa-don`, `qua-han`, `ha-goi`, `het-cho`, `chi-xem`; `nav`: `an`, `hien-de`, `hien-day` | P15 | features/billing |
| `Final-Board.dc.html` | Desktop 1440 | `state`: `binh-thuong`, `chi-xem`, `khong-ket-qua`; `detail`: `side`, `center`, `dong`; `nav`: `an`, `hien-de`, `hien-day` | P2 | product/work-management/web |
| `Final-Calendar.dc.html` | Desktop 1440 | `state`: `keo-tha`, `tao-nhanh`, `binh-thuong`, `khong-ket-qua`; `range`: `thang`, `tuan`, `ngay`; `nav`: `an`, `hien-de`, `hien-day` | P5 | product/work-management/web |
| `Final-Command.dc.html` | Desktop 1440 | `state`: `tim-kiem`, `chua-go`, `lenh`, `khong-thay`, `dang-chay`; `nav`: `an`, `hien-de`, `hien-day` | P7 | features/workspace shell + features/search |
| `Final-Detail.dc.html` | Desktop 1440 | `state`: `tong-quan`, `lich-su`, `xung-dot`, `chi-xem`, `binh-luan`; `nav`: `an`, `hien-de`, `hien-day` | P3 | product/work-management/web + apps/web route |
| `Final-Docs-2.dc.html` | Desktop 1440 | none (static, normal state, nav pinned; drawn from the shipped page) | P11 | product/docs/web |
| `Final-Docs-2-Dem.dc.html` | Desktop 1440 | none (static, dark twin of `Final-Docs-2`) | P11 | product/docs/web |
| `Final-Home.dc.html` | Desktop 1440 | `state`: `binh-thuong`, `xong-viec`, `dang-tai`; `nav`: `an`, `hien-de`, `hien-day` | P6 | features/workspace |
| `Final-Inbox.dc.html` | Desktop 1440 | `state`: `binh-thuong`, `het-viec`, `tat-ca`; `nav`: `an`, `hien-de`, `hien-day` | P6 | features/notifications |
| `Final-Integrations.dc.html` | Desktop 1440 | `state`: `danh-sach`, `chi-tiet`, `uy-quyen-lai`, `webhook`, `ket-noi`, `ngat-ket-noi`, `can-nang-cap`, `khong-co-quyen`; `nav`: `an`, `hien-de`, `hien-day` | P15 | features/integrations |
| `Final-Members.dc.html` | Desktop 1440 | `state`: `danh-sach`, `doi-vai-tro`, `them-nguoi`, `quan-tri-cuoi`, `go-nhom`; `nav`: `an`, `hien-de`, `hien-day` | P8 | features/workspace |
| `Final-MyWork.dc.html` | Desktop 1440 | `state`: `tat-ca`, `theo-board`, `chon-nhieu`, `da-xong`, `trong`, `chi-tiet`, `chon-nhom`, `doi-trang-thai`, `them-viec`; `nav`: `an`, `hien-de`, `hien-day` | P6 | features/workspace |
| `Final-Onboarding.dc.html` | Desktop 1440 | `state`: `tao-workspace`, `dia-chi-trung`, `phong-ban`, `moi-nguoi`, `mau-board`, `xong`, `tham-gia` | P12 | features/workspace |
| `Final-Reports.dc.html` | Desktop 1440 | `state`: `tong-quan`, `danh-sach`, `sua-bo-cuc`, `them-widget`, `mot-phan`, `trong` (the four shipped widget kinds; drawn from the shipped dashboards); `nav`: `an`, `hien-de`, `hien-day` | P14 | features/workspace (`web/reports`) |
| `Final-Settings.dc.html` | Desktop 1440 | `state`: `truong`, `them-truong`, `luu-tru`, `che-do-xem`, `xem-loi`, `khong-co-quyen`, `chung`, `nhom-viec`, `tu-dong`; `nav`: `an`, `hien-de`, `hien-day` | P9 | product/work-management/web |
| `Final-Share.dc.html` | Desktop 1440 | `state`: `chia-se`, `doi-quyen`, `rieng-tu`, `nhat-ky` | P8 | features/governance |
| `Final-Space.dc.html` | Desktop 1440 | `state`: `tong-quan`, `tao-moi`, `phong-moi`, `thiet-lap`, `chi-xem`; `nav`: `an`, `hien-de`, `hien-day` | P8 | features/workspace |
| `Final-States.dc.html` | Desktop 1440 | (none; `mode` only) | P16 | all |
| `Final-Table.dc.html` | Desktop 1440 | `state`: `chon-nhieu`, `sua-o`, `binh-thuong`, `khong-ket-qua`, `da-luu-tru`; `density`: `thoai-mai`, `gon`; `nav`: `an`, `hien-de`, `hien-day` | P4 | product/work-management/web |
| `Final-Teams.dc.html` | Desktop 1440 | `state`: `danh-sach`, `chi-tiet`, `tao-moi`, `luu-tru`, `chia-se`, `khong-co-quyen`; `nav`: `an`, `hien-de`, `hien-day` | P10 | features/workspace |
| `Final-Timeline.dc.html` | Desktop 1440 | `state`: `binh-thuong`, `keo-gian`, `duong-gang`; `scale`: `ngay`, `tuan`, `thang`; `nav`: `an`, `hien-de`, `hien-day` | P5 | product/work-management/web |
| `Final-T-Board.dc.html` | Tablet 1180 | `state`: `binh-thuong`, `chia-doi`, `keo-the`, `menu-the`, `chi-xem`, `doi-workspace`; `sidebar`: `mo`, `thu-gon` | P17+ | wm-web responsive (web owner: product/work-management/web) |
| `Final-T-Calendar.dc.html` | Tablet 1180 | `state`: `tuan`, `thang`, `chia-doi`, `dat-han`, `keo-tha`; `sidebar`: `mo`, `thu-gon` | P17+ | wm-web responsive (web owner: product/work-management/web) |
| `Final-T-Detail.dc.html` | Tablet 1180 | `state`: `tong-quan`, `doi-nguoi`, `nhac-ten`, `xung-dot`, `chi-xem`, `lich-su`; `sidebar`: `thu-gon`, `mo` | P17+ | wm-web responsive (web owner: product/work-management/web + apps/web route) |
| `Final-T-MyWork.dc.html` | Tablet 1180 | `state`: `tat-ca`, `chia-doi`, `vuot`, `da-xong`, `trong`, `them-viec`; `sidebar`: `mo`, `thu-gon` | P17+ | wm-web responsive (web owner: features/workspace) |
| `Final-T-Table.dc.html` | Tablet 1180 | `state`: `binh-thuong`, `chia-doi`, `sua-o`, `chon-nhieu`, `khong-ket-qua`; `sidebar`: `mo`, `thu-gon` | P17+ | wm-web responsive (web owner: product/work-management/web) |
| `Final-M-Account.dc.html` | Mobile 390 | `state`: `tong-quan`, `giao-dien`, `giao-dien-dem`, `bao-mat`, `thong-bao` | P17+ | apps/mobile + product/*/mobile (web owner: features/account) |
| `Final-M-Auth.dc.html` | Mobile 390 | `state`: `chao`, `email`, `sso`, `xac-minh`, `loi`, `loi-moi`, `vao-workspace` | P17+ | apps/mobile + product/*/mobile (web owner: features/auth) |
| `Final-M-Automation.dc.html` | Mobile 390 | `state`: `danh-sach`, `chi-tiet`, `soan`, `nhat-ky`, `lan-chay-loi`, `tat-quy-tac` | P17+ | apps/mobile + product/*/mobile (web owner: product/automation) |
| `Final-M-Board.dc.html` | Mobile 390 | `state`: `kanban`, `danh-sach`, `chuyen-cot`, `loc`, `them-viec`, `chi-xem`, `menu-board` | P17+ | apps/mobile + product/*/mobile (web owner: product/work-management/web) |
| `Final-M-Calendar.dc.html` | Mobile 390 | `state`: `tuan`, `thang`, `ngay`, `chua-co-ngay`, `doi-han` | P17+ | apps/mobile + product/*/mobile (web owner: product/work-management/web) |
| `Final-M-Detail.dc.html` | Mobile 390 | `state`: `tong-quan`, `doi-trang-thai`, `giao-viec`, `nhac-ten`, `xung-dot`, `chi-xem`, `ngoai-tuyen`, `cuon-viec-con`, `cuon-lien-ket`, `thao-tac` | P17+ | apps/mobile + product/*/mobile (web owner: product/work-management/web + apps/web route) |
| `Final-M-Docs.dc.html` | Mobile 390 | `state`: `doc`, `sua`, `binh-luan`, `muc-luc`, `loi-luu`, `chi-xem`, `thao-tac` | P17+ | apps/mobile + product/*/mobile (web owner: product/docs/web) |
| `Final-M-Home.dc.html` | Mobile 390 | `state`: `binh-thuong`, `chuyen-workspace`, `vuot-viec`, `dang-tai`, `xong-viec` | P17+ | apps/mobile + product/*/mobile (web owner: features/workspace) |
| `Final-M-Inbox.dc.html` | Mobile 390 | `state`: `can-xu-ly`, `doc`, `vuot`, `nhac-lai`, `tat-ca`, `het-viec` | P17+ | apps/mobile + product/*/mobile (web owner: features/notifications) |
| `Final-M-Members.dc.html` | Mobile 390 | `state`: `danh-sach`, `doi-vai-tro`, `quan-tri-cuoi`, `them-nguoi`, `go-nhom`, `chi-xem` | P17+ | apps/mobile + product/*/mobile (web owner: features/workspace) |
| `Final-M-MyWork.dc.html` | Mobile 390 | `state`: `tat-ca`, `vuot`, `hoan`, `loc`, `da-xong`, `trong`, `them-viec` | P17+ | apps/mobile + product/*/mobile (web owner: features/workspace) |
| `Final-M-Search.dc.html` | Mobile 390 | `state`: `gan-day`, `ket-qua`, `khong-co`, `nguoi`, `dang-tim` | P17+ | apps/mobile + product/*/mobile (web owner: features/search) |
| `Final-M-Share.dc.html` | Mobile 390 | `state`: `chia-se`, `doi-quyen`, `rieng-tu`, `nhat-ky`, `da-sao-chep` | P17+ | apps/mobile + product/*/mobile (web owner: features/governance) |
| `Final-M-Space.dc.html` | Mobile 390 | `state`: `danh-sach`, `phong`, `tao-moi`, `chi-xem`, `thiet-lap` | P17+ | apps/mobile + product/*/mobile (web owner: features/workspace) |

## State boards (static)

Three boards of the owner canvas carry every state of one component side by side, light (`sang`) and dark (`dem`), as fixed frames. They have no props and `render.py` does not apply: open the file in a browser and read a frame by its `data-frame` attribute (for example `wmmoveboard3-sang`). The specs measure boxes inside a frame the same way as for the screens above.

| File | Frames (`data-frame`) | Roadmap phase | Owner package |
|---|---|---|---|
| `WM-MoveBoard.dc.html` | `wmmoveboard1` to `wmmoveboard11` at 700 px, `wmmoveboard12` to `wmmoveboard14` at 390 px: move a board to a department, the access impact and who is left behind | P3 | product/work-management/web |
| `BC-Shell-1280-768.dc.html` | `sh1280-<state>-<mode>` (1022 px content column of the 1280 px window) and `sh768-<state>-<mode>`; nine states per width and mode (codes R, L, Er, NP, RO, E, Ev, NG, VM; R is the ready board) | P2 | product/work-management/web + apps/web shell |
| `BC-Shell-320.dc.html` | `sh320-<state>-<mode>`: the same nine states at 320 px | P2 | product/work-management/web + apps/web shell |

## Related

- [`decisions.md`](decisions.md): decisions from the design review that apply across screens.
- [`briefs/`](briefs/): the mobile, tablet and group 4 briefs and the group 4 product rules the screens follow.

## Mobile canvas boards (phone shell)

Copied byte for byte from the `mob/` folder of the Platform + Apps canvas (`https://claude.ai/artifact/XiNWfMxerLV88e3Mw2mvpP`; the boards are identical to the former Mobile canvas, checked by SHA-256), 390 x 844, static markup with no props. The web shell is measured against them by `frontend/e2e/mock/design-fidelity-mobile-shell.mock.e2e.spec.ts`: the files open as static pages, so no number is copied into the spec.

| File | Canvas board | What it draws |
|---|---|---|
| `Mobile-Home.dc.html` | `Home` | Top bar and the five-tab bar (83 px with the 34 px home-indicator inset) |
| `Mobile-Home-WS-Drawer.dc.html` | `Home-WS-Drawer` | The navigation drawer: 332 px, a 76 px workspace rail and the panel |
| `Mobile-Shortcuts-Sheet.dc.html` | `Shortcuts-Sheet` | The keyboard shortcuts as a bottom sheet 60 px under the top edge |
| `Mobile-Home-Invitations-Sheet.dc.html` | `Home-Invitations-Sheet` | Pending invitations, two rows with Accept and Decline |
| `Mobile-Home-Invitations-Empty.dc.html` | `Home-Invitations-Empty` | Pending invitations, nothing waiting |
