//! The calls the app makes, on one handle: sign-in steps, bootstrap and sign-out, over the generated client and the
//! [`Session`]. Every method runs on the tokio runtime and can be awaited from GPUI's executor.
use crate::{
    ApiError, Session, SessionUser,
    error::from_generated,
    generated::{
        Client,
        types::{
            NotrelixApiEndpointsIdentityAuthCommandsLoginRequest as LoginBody,
            NotrelixApiEndpointsIdentityAuthQueriesIdentifySignInRequest as IdentifyBody,
        },
    },
    http_client,
    session::Tokens,
    vault::{FirstLaunch, Vault},
};
use std::{future::Future, sync::Arc};
use tokio::runtime::Handle;
use uuid::Uuid;

/// How an email signs in.
#[derive(Clone, Debug, PartialEq, Eq)]
pub enum SignInMethod {
    Password,
    /// The company's identity provider. The desktop cannot complete that sign-in yet.
    Sso {
        org_name: Option<String>,
    },
}

#[derive(Clone, Debug, PartialEq, Eq)]
pub enum LoginOutcome {
    /// The tokens are in the session; it is signed in.
    SignedIn,
    /// A second step is due (an authenticator code). No session exists yet.
    MfaRequired,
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
                Some("sso") => SignInMethod::Sso {
                    org_name: answer.sso.and_then(|s| s.org_name),
                },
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
            if wire.mfa_enrollment_required == Some(true) {
                return Ok(LoginOutcome::MfaEnrollmentRequired);
            }
            if wire.mfa_required == Some(true) {
                return Ok(LoginOutcome::MfaRequired);
            }
            let Some(tokens) = Tokens::from_wire(wire) else {
                return Err(ApiError::unexpected("the sign-in answer carried no tokens"));
            };
            session.start(tokens).await;
            Ok(LoginOutcome::SignedIn)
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

/// A generated call's answer as its body, or the typed error read from the response.
async fn settle<T>(
    result: Result<crate::generated::ResponseValue<T>, crate::generated::Error<()>>,
) -> Result<T, ApiError> {
    match result {
        Ok(value) => Ok(value.into_inner()),
        Err(error) => Err(from_generated(error).await),
    }
}
