//! System notifications through `UNUserNotificationCenter`.
//!
//! The center only exists for an app with a bundle identifier. A bare binary has none, and Apple's API then
//! raises an Objective-C exception; [`bundle_identifier`] lets the caller see that first, and every call here
//! also catches the exception and returns it as an error instead of aborting.
use block2::RcBlock;
use objc2::{exception, runtime::Bool};
use objc2_foundation::{NSBundle, NSError, NSString};
use objc2_user_notifications::{
    UNAuthorizationOptions, UNMutableNotificationContent, UNNotificationRequest,
    UNUserNotificationCenter,
};
use std::{panic::AssertUnwindSafe, sync::mpsc::Sender};

#[derive(Debug, PartialEq, Eq)]
pub enum Error {
    /// The process is not inside an `.app` bundle with a bundle identifier.
    NotBundled,
    /// Apple's framework raised this exception.
    Exception(String),
}

pub fn bundle_identifier() -> Option<String> {
    NSBundle::mainBundle()
        .bundleIdentifier()
        .map(|id| id.to_string())
}

fn guarded<T>(f: impl FnOnce() -> T) -> Result<T, Error> {
    if bundle_identifier().is_none() {
        return Err(Error::NotBundled);
    }
    exception::catch(AssertUnwindSafe(f)).map_err(|e| {
        Error::Exception(e.map_or_else(|| "nil exception".into(), |e| format!("{e:?}")))
    })
}

/// Asks for permission, then posts one notification. Progress and results arrive on `log`, from whichever
/// thread the framework calls back on.
pub fn request_and_post(title: &str, body: &str, log: Sender<String>) -> Result<(), Error> {
    let (title, body) = (title.to_owned(), body.to_owned());
    guarded(move || {
        let center = UNUserNotificationCenter::currentNotificationCenter();
        let options = UNAuthorizationOptions::Alert
            | UNAuthorizationOptions::Sound
            | UNAuthorizationOptions::Badge;
        let center_for_post = center.clone();
        let handler = RcBlock::new(move |granted: Bool, error: *mut NSError| {
            let error = unsafe { error.as_ref() }.map(|e| e.localizedDescription().to_string());
            let _ = log.send(format!(
                "authorization granted={} error={error:?}",
                granted.as_bool()
            ));
            if !granted.as_bool() {
                return;
            }
            let content = UNMutableNotificationContent::new();
            content.setTitle(&NSString::from_str(&title));
            content.setBody(&NSString::from_str(&body));
            let request = UNNotificationRequest::requestWithIdentifier_content_trigger(
                &NSString::from_str("nx-probe"),
                &content,
                None,
            );
            let log = log.clone();
            let done = RcBlock::new(move |error: *mut NSError| {
                let error = unsafe { error.as_ref() }.map(|e| e.localizedDescription().to_string());
                let _ = log.send(format!("post error={error:?}"));
            });
            center_for_post.addNotificationRequest_withCompletionHandler(&request, Some(&done));
        });
        center.requestAuthorizationWithOptions_completionHandler(options, &handler);
    })
}
