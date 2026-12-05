//! What the shell takes from the outside world, so tests and the screenshot harness can replace it: the clock, the
//! person's UTC offset, where the window's own files live and how a web address is opened.
use chrono::{DateTime, FixedOffset, Utc};
use gpui_kit::App;
use std::{path::PathBuf, rc::Rc};

/// Opens a web address.
pub type OpenUrl = Rc<dyn Fn(&str, &mut App)>;

#[derive(Clone)]
pub struct Deps {
    /// Where `shell.json` lives; `None` keeps nothing between launches.
    pub state_dir: Option<PathBuf>,
    pub clock: Rc<dyn Fn() -> DateTime<Utc>>,
    pub offset: FixedOffset,
    pub open_url: OpenUrl,
}

impl Deps {
    /// The real clock, the system offset, the app's support directory and the system browser.
    pub fn system() -> Self {
        Self {
            state_dir: crate::shell_state::dir(),
            clock: Rc::new(Utc::now),
            offset: crate::format::system_offset(),
            open_url: Rc::new(|url, cx| cx.open_url(url)),
        }
    }

    pub fn now(&self) -> DateTime<Utc> {
        (self.clock)()
    }
}
