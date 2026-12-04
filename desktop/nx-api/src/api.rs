//! The calls the app makes, on one handle: sign-in steps, bootstrap and sign-out, over the generated client and the
//! [`Session`]. Every method runs on the tokio runtime and can be awaited from GPUI's executor.
use crate::{
    ApiError, Secret, Session, SessionUser,
    error::from_generated,
    generated::{
        Client,
        types::{
            NotrelixApiContractsIdentityAuthSessionResponse as SessionWire,
            NotrelixApiEndpointsIdentityAuthCommandsCompleteMfaChallengeRequest as MfaBody,
            NotrelixApiEndpointsIdentityAuthCommandsLoginRequest as LoginBody,
            NotrelixApiEndpointsIdentityAuthQueriesIdentifySignInRequest as IdentifyBody,
        },
    },
    http_client,
    native_flow::RETURN_URI,
    session::Tokens,
    vault::{FirstLaunch, Vault},
};
use progenitor_client::ClientInfo;
use std::{future::Future, sync::Arc};
use tokio::runtime::Handle;
use uuid::Uuid;

/// How an email signs in.
#[derive(Clone, Debug, PartialEq, Eq)]
pub enum SignInMethod {
    Password,
    /// The company's identity provider, reached through the system browser.
    Sso {
        org_name: Option<String>,
        /// Who the company signs in with (for example "Okta"), as the backend names it.
        provider_label: Option<String>,
        /// The company allows no password for this address.
        enforced: bool,
    },
}

/// What a native start answers: the address the system browser opens, and the id the callback must carry back.
#[derive(Clone, Debug, PartialEq, Eq)]
pub struct NativeStart {
    pub url: String,
    /// `None` until the backend sends one.
    pub flow_id: Option<String>,
}

/// The social providers a person can sign in with.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Provider {
    GitHub,
    Google,
    Microsoft,
}

impl Provider {
    pub fn slug(self) -> &'static str {
        match self {
            Self::GitHub => "github",
            Self::Google => "google",
            Self::Microsoft => "microsoft",
        }
    }

    pub fn label(self) -> &'static str {
        match self {
            Self::GitHub => "GitHub",
            Self::Google => "Google",
            Self::Microsoft => "Microsoft",
        }
    }
}

#[derive(Clone, Debug, PartialEq, Eq)]
pub enum LoginOutcome {
    /// The tokens are in the session; it is signed in.
    SignedIn,
    /// A second step is due (an authenticator or recovery code). No session exists yet; `challenge` is what
    /// [`Api::verify_mfa`] answers.
    MfaRequired { challenge: Secret },
    /// The Account requires two-step verification and the person has none set up.
    MfaEnrollmentRequired,
}

#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Workspace {
    pub id: Uuid,
    pub name: String,
    pub slug: String,
}

/// What `GET /auth/bootstrap` says about the signed-in person: the account scope the app works inside.
#[derive(Clone, Debug, PartialEq, Eq)]
pub struct AccountScope {
    pub user: SessionUser,
    pub account_id: Option<Uuid>,
    pub workspaces: Vec<Workspace>,
    /// `ready`, `pending` or whatever the backend reports.
    pub personal_workspace_status: Option<String>,
}

#[derive(Clone)]
pub struct Api {
    client: Client,
    session: Session,
    handle: Handle,
}

impl std::fmt::Debug for Api {
    fn fmt(&self, f: &mut std::fmt::Formatter<'_>) -> std::fmt::Result {
        f.debug_struct("Api")
            .field("session", &self.session)
            .finish_non_exhaustive()
    }
}

impl Api {
    /// `base_url` is the origin, for example `http://localhost:8000`; the `/api/v1` prefix is part of each path.
    pub fn new(
        base_url: &str,
        handle: Handle,
        vault: Arc<Vault>,
        first_launch: Arc<dyn FirstLaunch>,
    ) -> Result<Self, reqwest::Error> {
        let http = http_client()?;
        let session = Session::new(base_url, http.clone(), vault, first_launch);
        let client = Client::new_with_client(base_url.trim_end_matches('/'), http, session.clone());
        Ok(Self {
            client,
            session,
            handle,
        })
    }

    pub fn session(&self) -> &Session {
        &self.session
    }

    /// Runs `work` on the runtime thread; the caller can be on any executor.
    async fn run<T, F>(&self, work: F) -> Result<T, ApiError>
    where
        T: Send + 'static,
        F: Future<Output = Result<T, ApiError>> + Send + 'static,
    {
        match self.handle.spawn(work).await {
            Ok(result) => result,
            Err(_) => Err(ApiError::unexpected("the call was cancelled")),
        }
    }

    /// App start: reads the Keychain and rotates the refresh token it holds, if any.
    pub async fn restore(&self) {
        let session = self.session.clone();
        let _ = self
            .run(async move {
                session.restore().await;
                Ok(())
            })
            .await;
    }

    /// The generated client, once an access token is held. A generated call made without one is refused (401), so
    /// callers that may run right after an offline launch go through here.
    pub async fn authed_client(&self) -> Result<Client, ApiError> {
        let session = self.session.clone();
        self.run(async move { session.ensure_access().await })
            .await?;
        Ok(self.client.clone())
    }

    /// Asks how the email signs in.
    pub async fn identify(&self, email: &str) -> Result<SignInMethod, ApiError> {
        let client = self.client.clone();
        let body = IdentifyBody {
            email: Some(email.to_owned()),
        };
        self.run(async move {
            let answer = settle(
                client
                    .identity_auth_identify_sign_in()
                    .body(body)
                    .send()
                    .await,
            )
            .await?;
            Ok(match answer.method.as_deref() {
                Some("sso") => {
                    let sso = answer.sso;
                    SignInMethod::Sso {
                        org_name: sso.as_ref().and_then(|s| s.org_name.clone()),
                        provider_label: sso.as_ref().and_then(|s| s.provider_label.clone()),
                        enforced: sso.is_some_and(|s| s.enforced.unwrap_or(false)),
                    }
                }
                _ => SignInMethod::Password,
            })
        })
        .await
    }

    /// Password step. On success the tokens are stored and the session is signed in.
    pub async fn login(&self, email: &str, password: &str) -> Result<LoginOutcome, ApiError> {
        let client = self.client.clone();
        let session = self.session.clone();
        let body = LoginBody {
            email: Some(email.to_owned()),
            password: Some(password.to_owned()),
        };
        self.run(async move {
            let wire = settle(client.identity_auth_login().body(body).send().await).await?;
            finish(&session, wire).await
        })
        .await
    }

    /// Starts a social sign-in and answers the address the system browser opens. The app asks for it with a POST that
    /// names the app (`X-Notrelix-Client: desktop`), so a plain link can never start a native flow. The person lands
    /// on a Notrelix confirmation page, then the provider, then back at `notrelix://auth/callback?code=...`.
    // shortcut: not in the generated client yet (the backend lane's OpenAPI change adds the native start); the call
    // is hand-written. Switch to the generated method once the spec has it.
    pub async fn start_provider(
        &self,
        provider: Provider,
        challenge: &str,
    ) -> Result<NativeStart, ApiError> {
        let path = format!("/api/v1/auth/oauth/{}/start", provider.slug());
        let body = serde_json::json!({ "codeChallenge": challenge, "returnUri": RETURN_URI });
        self.native_start(path, body).await
    }

    /// Starts the company sign-in for `email` and answers the address the system browser opens.
    // shortcut: the generated client predates the native fields of `POST /auth/sso/start` (codeChallenge,
    // returnUri); this posts the body by hand. Switch to the generated method once the OpenAPI document has them.
    pub async fn start_sso(&self, email: &str, challenge: &str) -> Result<NativeStart, ApiError> {
        let body = serde_json::json!({ "email": email, "codeChallenge": challenge, "returnUri": RETURN_URI });
        self.native_start("/api/v1/auth/sso/start".to_owned(), body)
            .await
    }

    /// The POST both native starts share: the answer is `{authorizeUrl}`.
    async fn native_start(
        &self,
        path: String,
        body: serde_json::Value,
    ) -> Result<NativeStart, ApiError> {
        let http = self.client.client().clone();
        let url = format!("{}{path}", self.client.baseurl().trim_end_matches('/'));
        self.run(async move {
            let response = http
                .post(url)
                .header("api-version", crate::API_VERSION)
                .json(&body)
                .send()
                .await?;
            if !response.status().is_success() {
                return Err(ApiError::from_response(response).await);
            }
            let answer: serde_json::Value = response.json().await?;
            // `authorizationUrl` is what the company start answered before the native contract settled.
            let url = ["authorizeUrl", "authorizationUrl"]
                .iter()
                .find_map(|field| answer[*field].as_str())
                .filter(|u| !u.is_empty())
                .map(str::to_owned)
                .ok_or_else(|| ApiError::unexpected("the sign-in start answered no address"))?;
            let flow_id = answer["flowId"]
                .as_str()
                .filter(|f| !f.is_empty())
                .map(str::to_owned);
            Ok(NativeStart { url, flow_id })
        })
        .await
    }

    /// Trades the one-time code the browser brought back, and the PKCE verifier of the flow it belongs to, for the
    /// session. The answer is the same as a password sign-in's: tokens, or a second step.
    // shortcut: `POST /auth/native/exchange` is not in the OpenAPI document yet (the backend lane adds it), so this
    // is a hand-written call. Switch to the generated method once the spec has it.
    pub async fn exchange(
        &self,
        code: &Secret,
        verifier: &Secret,
    ) -> Result<LoginOutcome, ApiError> {
        let http = self.client.client().clone();
        let url = format!(
            "{}/api/v1/auth/native/exchange",
            self.client.baseurl().trim_end_matches('/')
        );
        let body = serde_json::json!({ "code": code.expose(), "codeVerifier": verifier.expose() });
        let session = self.session.clone();
        self.run(async move {
            let response = http
                .post(url)
                .header("api-version", crate::API_VERSION)
                .json(&body)
                .send()
                .await?;
            if !response.status().is_success() {
                return Err(ApiError::from_response(response).await);
            }
            let wire: SessionWire = response.json().await?;
            finish(&session, wire).await
        })
        .await
    }

    /// The second step: the 6-digit authenticator code, or a recovery code, for the challenge a sign-in answered.
    pub async fn verify_mfa(
        &self,
        challenge: &Secret,
        code: &str,
    ) -> Result<LoginOutcome, ApiError> {
        let client = self.client.clone();
        let session = self.session.clone();
        let body = MfaBody {
            challenge_token: Some(challenge.expose().to_owned()),
            code: Some(code.to_owned()),
        };
        self.run(async move {
            let wire = settle(
                client
                    .identity_mfa_verify_challenge()
                    .body(body)
                    .send()
                    .await,
            )
            .await?;
            finish(&session, wire).await
        })
        .await
    }

    /// `GET /auth/bootstrap`: the signed-in person and the account scope.
    pub async fn bootstrap(&self) -> Result<AccountScope, ApiError> {
        let client = self.authed_client().await?;
        self.run(async move {
            let answer = settle(client.identity_auth_get_bootstrap().send().await).await?;
            Ok(AccountScope {
                user: SessionUser {
                    id: answer.user.id.to_string(),
                    email: answer.user.email.unwrap_or_default(),
                    name: answer.user.name.unwrap_or_default(),
                    avatar_url: answer.user.avatar_url,
                },
                account_id: answer.account_id,
                workspaces: answer
                    .workspaces
                    .unwrap_or_default()
                    .into_iter()
                    .map(|w| Workspace {
                        id: w.id,
                        name: w.name.unwrap_or_default(),
                        slug: w.slug.unwrap_or_default(),
                    })
                    .collect(),
                personal_workspace_status: answer.personal_workspace.status,
            })
        })
        .await
    }

    /// Signs out: Keychain and memory are cleared first, then the server is told (best effort).
    pub async fn sign_out(&self) {
        let session = self.session.clone();
        let _ = self
            .run(async move {
                session.sign_out().await;
                Ok(())
            })
            .await;
    }
}

/// What a sign-in answer means: a session (kept), a second step, or an enrolment the Account demands.
async fn finish(session: &Session, wire: SessionWire) -> Result<LoginOutcome, ApiError> {
    if wire.mfa_enrollment_required == Some(true) {
        return Ok(LoginOutcome::MfaEnrollmentRequired);
    }
    if wire.mfa_required == Some(true) {
        return match wire.mfa_challenge_token.filter(|t| !t.is_empty()) {
            Some(token) => Ok(LoginOutcome::MfaRequired {
                challenge: Secret::new(token),
            }),
            None => Err(ApiError::unexpected("the second step carried no challenge")),
        };
    }
    let Some(tokens) = Tokens::from_wire(wire) else {
        return Err(ApiError::unexpected("the sign-in answer carried no tokens"));
    };
    session.start(tokens).await;
    Ok(LoginOutcome::SignedIn)
}

/// A generated call's answer as its body, or the typed error read from the response.
async fn settle<T>(
    result: Result<crate::generated::ResponseValue<T>, crate::generated::Error<()>>,
) -> Result<T, ApiError> {
    match result {
        Ok(value) => Ok(value.into_inner()),
        Err(error) => Err(from_generated(error).await),
    }
}
