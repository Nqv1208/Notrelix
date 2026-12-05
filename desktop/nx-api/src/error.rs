//! One error type for every call, and the one place a `problem+json` body is read.
//!
//! The backend answers a refusal with `application/problem+json`: `status`, `title`, `detail` (English text for
//! logs) and a stable dotted `errorCode`. Callers match on [`ErrorKind`] and show their own Vietnamese copy; the
//! API's `detail` is kept for diagnostics and as a last-resort line. Nothing here ever holds a token.
use serde::Deserialize;
use std::{collections::BTreeMap, fmt};

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum ErrorKind {
    /// The call never got an answer: no connection, DNS failure, timeout.
    Network,
    InvalidCredentials,
    /// The account is locked for a while after too many sign-in attempts.
    TooManyAttempts,
    EmailNotConfirmed,
    /// The company signs in through its identity provider, not a password.
    SsoRequired,
    /// 401 with no more specific code: the session is gone or the token is refused.
    Unauthorized,
    Forbidden,
    NotFound,
    /// 400 or 422: the request body or a field was refused.
    Validation,
    Conflict,
    /// 429 from the API's volume limit.
    RateLimited,
    /// 5xx.
    Server,
    /// A status or body this client does not know, or an answer it could not read.
    Unexpected,
}

#[derive(Clone, Debug, PartialEq, Eq)]
pub struct ApiError {
    pub kind: ErrorKind,
    pub status: Option<u16>,
    /// The stable dotted code, for example `identity.auth.invalid-credentials`.
    pub code: Option<String>,
    /// The API's own `detail` (or `title`) line.
    pub message: Option<String>,
    /// Seconds to wait, from `Retry-After`, when the API sent it.
    pub retry_after: Option<u64>,
    /// First message per field of a validation refusal.
    pub field_errors: BTreeMap<String, String>,
}

impl ApiError {
    pub fn new(kind: ErrorKind) -> Self {
        Self {
            kind,
            status: None,
            code: None,
            message: None,
            retry_after: None,
            field_errors: BTreeMap::new(),
        }
    }

    pub fn network() -> Self {
        Self::new(ErrorKind::Network)
    }

    pub fn unexpected(message: impl Into<String>) -> Self {
        Self {
            message: Some(message.into()),
            ..Self::new(ErrorKind::Unexpected)
        }
    }

    /// Reads a non-success answer: status, `Retry-After` and the `problem+json` body, when there is one.
    pub fn from_parts(status: u16, retry_after: Option<&str>, body: &[u8]) -> Self {
        let problem: Problem = serde_json::from_slice(body).unwrap_or_default();
        let message = problem
            .detail
            .filter(|s| !s.trim().is_empty())
            .or(problem.title.filter(|s| !s.trim().is_empty()));
        let field_errors = problem
            .errors
            .into_iter()
            .filter_map(|(field, messages)| messages.into_iter().next().map(|m| (field, m)))
            .collect();
        Self {
            kind: classify(status, problem.error_code.as_deref()),
            status: Some(status),
            code: problem.error_code,
            message,
            retry_after: retry_after.and_then(|v| v.trim().parse().ok()),
            field_errors,
        }
    }

    /// Reads a response the generated client did not type. A body that cannot be read leaves the status only.
    pub async fn from_response(response: reqwest::Response) -> Self {
        let status = response.status().as_u16();
        let retry_after = response
            .headers()
            .get(reqwest::header::RETRY_AFTER)
            .and_then(|v| v.to_str().ok())
            .map(str::to_owned);
        let body = response.bytes().await.unwrap_or_default();
        Self::from_parts(status, retry_after.as_deref(), &body)
    }

    pub fn is_unauthorized(&self) -> bool {
        self.status == Some(401)
    }
}

impl fmt::Display for ApiError {
    fn fmt(&self, f: &mut fmt::Formatter<'_>) -> fmt::Result {
        write!(f, "{:?}", self.kind)?;
        if let Some(status) = self.status {
            write!(f, " ({status})")?;
        }
        if let Some(code) = &self.code {
            write!(f, " {code}")?;
        }
        Ok(())
    }
}

impl std::error::Error for ApiError {}

impl From<reqwest::Error> for ApiError {
    fn from(error: reqwest::Error) -> Self {
        if error.is_connect() || error.is_timeout() || error.is_request() {
            return Self::network();
        }
        Self::unexpected("the answer could not be read")
    }
}

/// Reads any error of a generated call, including the `problem+json` body of an untyped response.
pub async fn from_generated(error: crate::generated::Error<()>) -> ApiError {
    use crate::generated::Error as E;
    match error {
        E::CommunicationError(e) | E::InvalidUpgrade(e) | E::ResponseBodyError(e) => e.into(),
        E::UnexpectedResponse(response) => ApiError::from_response(response).await,
        E::ErrorResponse(value) => ApiError::from_parts(value.status().as_u16(), None, b""),
        E::InvalidRequest(_) | E::InvalidResponsePayload(..) | E::Custom(_) => {
            ApiError::unexpected("the answer did not match the API contract")
        }
    }
}

fn classify(status: u16, code: Option<&str>) -> ErrorKind {
    match code {
        Some("identity.auth.invalid-credentials") => return ErrorKind::InvalidCredentials,
        Some("identity.auth.too-many-attempts") => return ErrorKind::TooManyAttempts,
        Some("auth.email_not_confirmed") => return ErrorKind::EmailNotConfirmed,
        Some("identity.auth.sso-required") => return ErrorKind::SsoRequired,
        Some("rate_limit.exceeded") => return ErrorKind::RateLimited,
        _ => {}
    }
    match status {
        401 => ErrorKind::Unauthorized,
        403 => ErrorKind::Forbidden,
        404 => ErrorKind::NotFound,
        400 | 422 => ErrorKind::Validation,
        409 | 412 => ErrorKind::Conflict,
        429 => ErrorKind::RateLimited,
        500..=599 => ErrorKind::Server,
        _ => ErrorKind::Unexpected,
    }
}

#[derive(Default, Deserialize)]
struct Problem {
    title: Option<String>,
    detail: Option<String>,
    #[serde(rename = "errorCode")]
    error_code: Option<String>,
    #[serde(default)]
    errors: BTreeMap<String, Vec<String>>,
}

#[cfg(test)]
mod tests {
    use super::*;

    const INVALID_CREDENTIALS: &str = r#"{"type":"https://docs.notrelix.com/problems/identity-auth-invalid-credentials","title":"Unauthorized","status":401,"detail":"Invalid email or password","errorCode":"identity.auth.invalid-credentials","traceId":"00-abc"}"#;

    #[test]
    fn reads_code_detail_and_status_of_a_problem_body() {
        let error = ApiError::from_parts(401, None, INVALID_CREDENTIALS.as_bytes());
        assert_eq!(error.kind, ErrorKind::InvalidCredentials);
        assert_eq!(error.status, Some(401));
        assert_eq!(
            error.code.as_deref(),
            Some("identity.auth.invalid-credentials")
        );
        assert_eq!(error.message.as_deref(), Some("Invalid email or password"));
    }

    #[test]
    fn keeps_a_vietnamese_detail_as_the_message_untouched() {
        let body = r#"{"title":"Lỗi","detail":"Email hoặc mật khẩu chưa đúng.","errorCode":"identity.auth.invalid-credentials"}"#;
        let error = ApiError::from_parts(401, None, body.as_bytes());
        assert_eq!(
            error.message.as_deref(),
            Some("Email hoặc mật khẩu chưa đúng.")
        );
    }

    #[test]
    fn falls_back_to_the_title_when_there_is_no_detail() {
        let error = ApiError::from_parts(403, None, br#"{"title":"Forbidden","detail":"  "}"#);
        assert_eq!(error.kind, ErrorKind::Forbidden);
        assert_eq!(error.message.as_deref(), Some("Forbidden"));
    }

    #[test]
    fn takes_the_first_message_of_each_field() {
        let body = r#"{"title":"Validation failed","status":400,"errorCode":"validation.failed","errors":{"Email":["'Email' must not be empty.","'Email' is not a valid email address."],"Password":["'Password' must not be empty."]}}"#;
        let error = ApiError::from_parts(400, None, body.as_bytes());
        assert_eq!(error.kind, ErrorKind::Validation);
        assert_eq!(error.field_errors["Email"], "'Email' must not be empty.");
        assert_eq!(
            error.field_errors["Password"],
            "'Password' must not be empty."
        );
    }

    #[test]
    fn a_body_that_is_not_json_still_gives_a_typed_status() {
        for (status, kind) in [
            (401, ErrorKind::Unauthorized),
            (403, ErrorKind::Forbidden),
            (404, ErrorKind::NotFound),
            (409, ErrorKind::Conflict),
            (429, ErrorKind::RateLimited),
            (502, ErrorKind::Server),
            (418, ErrorKind::Unexpected),
        ] {
            let error = ApiError::from_parts(status, None, b"<html>bad gateway</html>");
            assert_eq!(error.kind, kind, "{status}");
            assert_eq!(error.message, None);
        }
    }

    #[test]
    fn an_empty_body_is_not_an_error_of_its_own() {
        let error = ApiError::from_parts(400, None, b"");
        assert_eq!(error.kind, ErrorKind::Validation);
    }

    #[test]
    fn reads_retry_after_seconds_and_ignores_an_http_date() {
        let body = br#"{"errorCode":"identity.auth.too-many-attempts"}"#;
        let error = ApiError::from_parts(429, Some("45"), body);
        assert_eq!(error.kind, ErrorKind::TooManyAttempts);
        assert_eq!(error.retry_after, Some(45));
        let error = ApiError::from_parts(429, Some("Wed, 21 Oct 2026 07:28:00 GMT"), b"");
        assert_eq!(error.retry_after, None);
    }

    #[test]
    fn known_codes_win_over_the_status() {
        for (code, kind) in [
            ("auth.email_not_confirmed", ErrorKind::EmailNotConfirmed),
            ("identity.auth.sso-required", ErrorKind::SsoRequired),
            ("rate_limit.exceeded", ErrorKind::RateLimited),
        ] {
            let body = format!(r#"{{"errorCode":"{code}"}}"#);
            assert_eq!(ApiError::from_parts(403, None, body.as_bytes()).kind, kind);
        }
    }

    #[test]
    fn display_names_kind_status_and_code_and_never_the_body_text() {
        let error = ApiError::from_parts(401, None, INVALID_CREDENTIALS.as_bytes());
        assert_eq!(
            error.to_string(),
            "InvalidCredentials (401) identity.auth.invalid-credentials"
        );
    }
}
