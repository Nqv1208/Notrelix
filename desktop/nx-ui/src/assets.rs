//! Asset source: the board icons bundled here, then GPUI Kit's Lucide set as the fallback.
use gpui_kit::{AssetSource, Result, SharedString};
use rust_embed::RustEmbed;
use std::borrow::Cow;

#[derive(RustEmbed)]
#[folder = "assets/icons"]
#[prefix = "icons/"]
struct BoardIcons;

/// Brand art the boards draw as pictures: the Sign-In panel (blurred colour fields, which GPUI cannot blur live)
/// and the Notrelix mark (a gradient, which a tinted SVG cannot carry). Both are rendered at 2x from the board.
#[derive(RustEmbed)]
#[folder = "assets/brand"]
#[prefix = "brand/"]
struct BrandArt;

/// Pass to `Application::with_assets`.
pub struct NxAssets;

impl AssetSource for NxAssets {
    fn load(&self, path: &str) -> Result<Option<Cow<'static, [u8]>>> {
        if let Some(file) = BoardIcons::get(path).or_else(|| BrandArt::get(path)) {
            return Ok(Some(file.data));
        }
        gpui_kit::assets::Assets.load(path)
    }

    fn list(&self, path: &str) -> Result<Vec<SharedString>> {
        let mut all = gpui_kit::assets::Assets.list(path)?;
        all.extend(
            BoardIcons::iter()
                .chain(BrandArt::iter())
                .filter(|p| p.starts_with(path))
                .map(|p| SharedString::from(p.into_owned())),
        );
        Ok(all)
    }
}

/// Every board icon name, for the gallery and tests.
pub fn board_icon_names() -> Vec<String> {
    let mut names: Vec<String> = BoardIcons::iter()
        .filter_map(|p| {
            p.strip_prefix("icons/")
                .and_then(|n| n.strip_suffix(".svg"))
                .map(str::to_owned)
        })
        .collect();
    names.sort();
    names
}
