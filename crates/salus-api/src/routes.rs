//! All HTTP endpoints for Salus, matching the existing ASP.NET Core API contract 1:1.

use std::collections::HashSet;
use std::net::SocketAddr;
use std::sync::Arc;
use std::time::Duration;

use axum::extract::{ConnectInfo, Path, Query, Request, State};
use axum::http::header::{CACHE_CONTROL, CONTENT_DISPOSITION, CONTENT_TYPE, SET_COOKIE, STRICT_TRANSPORT_SECURITY};
use axum::http::{HeaderMap, HeaderValue, StatusCode};
use axum::middleware::{self, Next};
use axum::response::{IntoResponse, Redirect, Response};
use axum::routing::{get, post, put};
use axum::{Json, Router};
use base64::engine::general_purpose::URL_SAFE_NO_PAD as B64_URL;
use base64::Engine;
use chrono::{NaiveDate, Utc};
use serde::Deserialize;
use serde_json::{json, Value};
use tower_http::services::{ServeDir, ServeFile};
use url::Url;
use uuid::Uuid;

use salus_core::archetypes::ArchetypeCatalog;
use salus_core::checkout::Checkout;
use salus_core::contracts::{
    AuthRequest, ChangePasswordRequest, CheckInRequest, CheckoutRequest, ComfortRequest,
    ContactRequest, ContextRequest, DeleteAccountRequest, FollowUpRequest, ForgotPasswordRequest,
    FullnessRequest, GlpStageRequest, GoTosRequest, HelpedRequest, HungerRequest,
    KeepAnswersRequest, LookRequest, LoopRequest, MeResponse, MealHoursRequest,
    NotificationsRequest, OnboardingRequest, OnboardingResponse, PushPublicKeyResponse,
    PushSubscriptionRequest, PushTestResponse, PushUnsubscribeRequest, RefreshRequest,
    ResetPasswordRequest, TimeZoneRequest, TokenResponse, TryRequest, VestaReply,
    VestaTypedRequest,
};
use salus_core::daily_tips::DailyTips;
use salus_core::glp1::GlpMode;
use salus_core::helping::Helping;
use salus_core::loop_state::{CravingLoop, Cues, FollowUps, FullnessAnswer, HungerAnswer};
use salus_core::models::{
    date_key, parse_tz, CheckIn, DailyContext, GoTos, OnboardingProfile,
};
use salus_core::nudges::NotificationChoices;
use salus_core::presentation::AnswersText;

use crate::alerts::AlertLog;
use crate::auth::{hash_password, new_stamp, sign_token, verify_password, verify_token, TokenKind};
use crate::config::AppConfig;
use crate::email::{EmailSender, EmailState, Emails};
use crate::forecast_service::ForecastService;
use crate::mapping;
use crate::push::{PushMessage, PushResult, VapidKeyStore, WebPushSender};
use crate::rate_limit::{visitor_ip, FixedWindowLimiter};
use crate::storage::{Database, UserRow, UserState};
use crate::vesta::{VestaChats, VestaFoods};

const AUTH_COOKIE_NAME: &str = "salus.auth";
const ACCESS_TTL_SECS: i64 = 3600;
const REFRESH_TTL_SECS: i64 = 30 * 24 * 3600;
const COOKIE_TTL_SECS: i64 = 30 * 24 * 3600;
const RESET_TTL_SECS: i64 = 3600;

#[derive(Clone)]
pub struct AppState {
    pub config: AppConfig,
    pub db: Database,
    pub svc: Arc<ForecastService>,
    pub email: Arc<dyn EmailSender>,
    pub alerts: Arc<AlertLog>,
    pub vapid: Arc<VapidKeyStore>,
    pub push: Arc<WebPushSender>,
    pub token_secret: Arc<Vec<u8>>,
    pub auth_limiter: Arc<FixedWindowLimiter>,
    pub contact_limiter: Arc<FixedWindowLimiter>,
}

#[derive(Clone)]
struct AuthUser {
    id: Uuid,
    email: String,
}

fn validation_problem(field: &str, message: &str) -> Response {
    let body = json!({
        "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
        "title": "One or more validation errors occurred.",
        "status": 400,
        "errors": { field: [message] }
    });
    (StatusCode::BAD_REQUEST, Json(body)).into_response()
}

fn problem(status: StatusCode, detail: &str) -> Response {
    let body = json!({
        "status": status.as_u16(),
        "detail": detail,
    });
    (status, Json(body)).into_response()
}

fn is_valid_email(email: &str) -> bool {
    let s = email.trim();
    if s.is_empty() || s.len() > 254 || s.contains('\r') || s.contains('\n') || s.contains(' ') {
        return false;
    }
    let Some((local, domain)) = s.split_once('@') else {
        return false;
    };
    !local.is_empty()
        && !domain.is_empty()
        && !domain.contains('@')
        && domain.contains('.')
        && !domain.starts_with('.')
        && !domain.ends_with('.')
}

fn extract_auth_token(headers: &HeaderMap) -> Option<(String, TokenKind)> {
    if let Some(auth) = headers.get("authorization").and_then(|v| v.to_str().ok()) {
        if let Some(token) = auth
            .strip_prefix("Bearer ")
            .or_else(|| auth.strip_prefix("bearer "))
        {
            return Some((token.trim().to_string(), TokenKind::Access));
        }
    }
    if let Some(cookie_hdr) = headers.get("cookie").and_then(|v| v.to_str().ok()) {
        for part in cookie_hdr.split(';') {
            if let Some((k, v)) = part.trim().split_once('=') {
                if k == AUTH_COOKIE_NAME && !v.is_empty() {
                    return Some((v.trim().to_string(), TokenKind::Cookie));
                }
            }
        }
    }
    None
}

async fn authenticate(state: &AppState, headers: &HeaderMap) -> Option<AuthUser> {
    let (token, kind) = extract_auth_token(headers)?;
    let claims = verify_token(&state.token_secret, &token, kind)?;
    let user = state.db.find_user_by_id(claims.sub).await.ok()??;
    if user.security_stamp != claims.stamp {
        return None;
    }
    Some(AuthUser {
        id: user.id,
        email: user.email,
    })
}

fn client_ip(headers: &HeaderMap, req_remote: Option<SocketAddr>, state: &AppState) -> String {
    visitor_ip(
        headers,
        state.config.proxy_key.as_deref(),
        req_remote.map(|s| s.ip()),
    )
}

fn build_auth_cookie(token: &str, secure: bool, max_age_secs: i64) -> String {
    let secure_attr = if secure { "; Secure" } else { "" };
    format!("{AUTH_COOKIE_NAME}={token}; Path=/; HttpOnly; SameSite=Lax; Max-Age={max_age_secs}{secure_attr}")
}

fn request_is_https(headers: &HeaderMap) -> bool {
    headers
        .get("x-forwarded-proto")
        .and_then(|v| v.to_str().ok())
        .is_some_and(|p| p.eq_ignore_ascii_case("https"))
}

fn check_rate_limit(limiter: &FixedWindowLimiter, key: &str) -> Result<(), Response> {
    if limiter.allow(key) {
        Ok(())
    } else {
        Err((StatusCode::TOO_MANY_REQUESTS, Json(json!({ "status": 429, "detail": "Too many attempts. Wait a minute and try again." }))).into_response())
    }
}

fn onboarding_problem(r: &OnboardingRequest, tz_id: &str) -> Option<Response> {
    if !(0..=23).contains(&r.wake_hour) || !(0..=23).contains(&r.bed_hour) {
        return Some(validation_problem("hours", "Wake and bed hours must be 0–23."));
    }
    if r.wake_hour == r.bed_hour {
        return Some(validation_problem("hours", AnswersText::SAME_HOUR));
    }
    if parse_tz(tz_id).is_none() {
        return Some(validation_problem(
            "timeZoneId",
            &format!("Unknown time zone '{tz_id}'."),
        ));
    }
    None
}

async fn require_me(
    State(state): State<AppState>,
    mut req: Request,
    next: Next,
) -> Response {
    let Some(user) = authenticate(&state, req.headers()).await else {
        return StatusCode::UNAUTHORIZED.into_response();
    };
    req.extensions_mut().insert(user);
    next.run(req).await
}

async fn moved_web_app_and_hsts(
    State(state): State<AppState>,
    req: Request,
    next: Next,
) -> Response {
    let path = req.uri().path();
    if let Some(site) = &state.config.web_address {
        let method = req.method();
        if !path.starts_with("/api") && (method == axum::http::Method::GET || method == axum::http::Method::HEAD) {
            let query = req
                .uri()
                .query()
                .map(|q| format!("?{q}"))
                .unwrap_or_default();
            let target = format!("{}{}{}", site.trim_end_matches('/'), path, query);
            return Redirect::temporary(&target).into_response();
        }
    }
    let is_https = request_is_https(req.headers());
    let mut resp = next.run(req).await;
    if is_https || state.config.web_address.is_some() {
        resp.headers_mut().insert(
            STRICT_TRANSPORT_SECURITY,
            HeaderValue::from_static("max-age=31536000; includeSubDomains"),
        );
    }
    resp
}

pub fn build_router(state: AppState) -> Router {
    let me = Router::new()
        .route("/", get(me_get))
        .route("/profile", get(profile_get).post(profile_post).put(profile_put))
        .route("/time-zone", put(time_zone_put))
        .route("/go-tos", put(go_tos_put))
        .route("/notifications", put(notifications_put))
        .route("/forecast", get(forecast_get))
        .route("/checkins", post(checkins_post))
        .route("/asks", get(asks_get))
        .route("/keep-answers", put(keep_answers_put))
        .route("/hunger", post(hunger_post))
        .route("/fullness", post(fullness_post))
        .route("/loops", post(loops_post))
        .route("/loops/{id}/follow-up", post(loop_follow_up_post))
        .route("/loops/{id}/helped", post(loop_helped_post))
        .route("/glp", put(glp_put).delete(glp_delete))
        .route("/glp/meals", put(glp_meals_put))
        .route("/glp/comfort", post(glp_comfort_post))
        .route("/glp/same", post(glp_same_post))
        .route("/context/{date}", put(context_put))
        .route("/checkout", post(checkout_post))
        .route("/week", get(week_get))
        .route("/week/experiment", put(week_experiment_put))
        .route("/vesta", get(vesta_get))
        .route("/vesta/typed", post(vesta_typed_post))
        .route("/look", put(look_put))
        .route("/nudges", get(nudges_get))
        .route("/push/subscriptions", post(push_subscribe_post))
        .route("/push/unsubscribe", post(push_unsubscribe_post))
        .route("/push/test", post(push_test_post))
        .route("/export", get(export_get))
        .route("/password", post(password_post))
        .route("/delete", post(delete_account_post))
        .route_layer(middleware::from_fn_with_state(state.clone(), require_me));

    let auth = Router::new()
        .route("/register", post(auth_register))
        .route("/login", post(auth_login))
        .route("/refresh", post(auth_refresh))
        .route("/logout", post(auth_logout))
        .route("/forgot", post(auth_forgot))
        .route("/reset", post(auth_reset));

    let api = Router::new()
        .route("/health", get(health))
        .route("/health/database", get(health_database))
        .route("/health/email", get(health_email))
        .route("/archetypes", get(archetypes_get))
        .route("/daily-tip", get(daily_tip_get))
        .route("/contact", post(contact_post))
        .route("/push/public-key", get(push_public_key_get))
        .nest("/auth", auth)
        .nest("/me", me)
        .fallback(|| async { StatusCode::NOT_FOUND });

    let mut router = Router::new().nest("/api", api);

    if let Some(dir) = &state.config.static_dir {
        let index = format!("{}/index.html", dir.trim_end_matches('/'));
        router = router.fallback_service(ServeDir::new(dir).fallback(ServeFile::new(index)));
    }

    router
        .layer(middleware::from_fn_with_state(state.clone(), moved_web_app_and_hsts))
        .with_state(state)
}

// ---------- Health & public ----------

async fn health() -> impl IntoResponse {
    Json(json!({
        "status": "ok",
        "version": env!("CARGO_PKG_VERSION"),
        "engine": "rust",
    }))
}

async fn health_database(
    State(state): State<AppState>,
    headers: HeaderMap,
    extensions: axum::http::Extensions,
) -> Response {
    let ip = client_ip(
        &headers,
        extensions.get::<ConnectInfo<SocketAddr>>().map(|c| c.0),
        &state,
    );
    if let Err(resp) = check_rate_limit(&state.auth_limiter, &ip) {
        return resp;
    }
    let up = tokio::time::timeout(Duration::from_secs(20), state.db.ping())
        .await
        .unwrap_or(false);
    if up {
        (StatusCode::OK, Json(json!({ "status": "ok" }))).into_response()
    } else {
        (
            StatusCode::SERVICE_UNAVAILABLE,
            Json(json!({ "status": "no database" })),
        )
            .into_response()
    }
}

async fn health_email(
    State(state): State<AppState>,
    headers: HeaderMap,
    extensions: axum::http::Extensions,
) -> Response {
    let ip = client_ip(
        &headers,
        extensions.get::<ConnectInfo<SocketAddr>>().map(|c| c.0),
        &state,
    );
    if let Err(resp) = check_rate_limit(&state.auth_limiter, &ip) {
        return resp;
    }
    match state.email.check().await {
        EmailState::Ok => (StatusCode::OK, Json(json!({ "status": "ok" }))).into_response(),
        EmailState::Off => (
            StatusCode::OK,
            Json(json!({ "status": "email isn't set up" })),
        )
            .into_response(),
        EmailState::KeyRefused => (
            StatusCode::SERVICE_UNAVAILABLE,
            Json(json!({ "status": "the email service refuses the key or the server's address" })),
        )
            .into_response(),
        EmailState::AccountOff => (
            StatusCode::SERVICE_UNAVAILABLE,
            Json(json!({ "status": "the email service hasn't turned on sending for the account" })),
        )
            .into_response(),
        EmailState::SenderUnverified => (
            StatusCode::SERVICE_UNAVAILABLE,
            Json(json!({ "status": "the sender isn't verified with the email service" })),
        )
            .into_response(),
        EmailState::Unknown => (
            StatusCode::SERVICE_UNAVAILABLE,
            Json(json!({ "status": "the email service isn't answering" })),
        )
            .into_response(),
    }
}

async fn archetypes_get() -> impl IntoResponse {
    let list: Vec<Value> = ArchetypeCatalog::all()
        .into_iter()
        .map(|a| json!({ "id": a.id, "name": a.name, "description": a.description }))
        .collect();
    Json(list)
}

#[derive(Deserialize)]
struct DailyTipQuery {
    date: Option<NaiveDate>,
}

async fn daily_tip_get(Query(q): Query<DailyTipQuery>) -> impl IntoResponse {
    let day = q.date.unwrap_or_else(|| Utc::now().date_naive());
    Json(DailyTips::dto_for(day))
}

async fn contact_post(
    State(state): State<AppState>,
    headers: HeaderMap,
    extensions: axum::http::Extensions,
    Json(r): Json<ContactRequest>,
) -> Response {
    let ip = client_ip(
        &headers,
        extensions.get::<ConnectInfo<SocketAddr>>().map(|c| c.0),
        &state,
    );
    if let Err(resp) = check_rate_limit(&state.contact_limiter, &ip) {
        return resp;
    }
    if r.website.as_deref().is_some_and(|w| !w.is_empty()) {
        return StatusCode::NO_CONTENT.into_response();
    }
    let from = r.email.as_deref().unwrap_or("").trim();
    let msg = r.message.as_deref().unwrap_or("").trim();
    let mut errors = serde_json::Map::new();
    if !is_valid_email(from) {
        errors.insert(
            "email".into(),
            json!(["Enter the email address you'd like a reply at."]),
        );
    }
    if msg.len() < 10 {
        errors.insert(
            "message".into(),
            json!(["Write a little more so we can help."]),
        );
    } else if msg.len() > 4000 {
        errors.insert("message".into(), json!(["Keep it under 4,000 characters."]));
    }
    if !errors.is_empty() {
        return (
            StatusCode::BAD_REQUEST,
            Json(json!({ "status": 400, "errors": errors })),
        )
            .into_response();
    }
    let Some(to) = state.config.contact_forward_to.as_deref() else {
        tracing::error!("A contact-form message couldn't be delivered: Contact__ForwardTo isn't set.");
        state.alerts.record("contact", "Contact__ForwardTo isn't set.");
        return problem(
            StatusCode::SERVICE_UNAVAILABLE,
            "The contact form isn't working right now. Please try again later.",
        );
    };
    if state.email.check().await.cant_send() {
        tracing::error!("A contact-form message couldn't be delivered, because email isn't working.");
        state.alerts.record("contact", "Email isn't working.");
        return problem(
            StatusCode::SERVICE_UNAVAILABLE,
            "The contact form isn't working right now. Please try again later.",
        );
    }
    let outgoing = Emails::contact_message(to, from, msg, state.svc.now());
    if let Err(e) = state.email.send(&outgoing).await {
        tracing::error!("Couldn't send a contact-form message: {e}");
        state.alerts.record("contact", "Couldn't send a contact-form message");
        return problem(
            StatusCode::SERVICE_UNAVAILABLE,
            "Your message couldn't be sent. Please try again later.",
        );
    }
    StatusCode::NO_CONTENT.into_response()
}

// ---------- Auth ----------

async fn auth_register(
    State(state): State<AppState>,
    headers: HeaderMap,
    extensions: axum::http::Extensions,
    Json(r): Json<AuthRequest>,
) -> Response {
    let ip = client_ip(
        &headers,
        extensions.get::<ConnectInfo<SocketAddr>>().map(|c| c.0),
        &state,
    );
    if let Err(resp) = check_rate_limit(&state.auth_limiter, &ip) {
        return resp;
    }
    let email = r.email.trim();
    if !is_valid_email(email) {
        return validation_problem("InvalidEmail", &format!("Email '{email}' is invalid."));
    }
    if r.password.chars().count() < 10 {
        return validation_problem(
            "PasswordTooShort",
            "Passwords must be at least 10 characters.",
        );
    }
    match state.db.find_user_by_email(email).await {
        Ok(Some(_)) => {
            return validation_problem(
                "DuplicateUserName",
                &format!("Username '{email}' is already taken."),
            );
        }
        Ok(None) => {}
        Err(e) => {
            tracing::error!("Database error during register lookup: {e}");
            return problem(StatusCode::INTERNAL_SERVER_ERROR, "Couldn't create the account.");
        }
    }

    let user = UserRow {
        id: Uuid::new_v4(),
        email: email.to_string(),
        password_hash: hash_password(&r.password),
        security_stamp: new_stamp(),
        email_confirmed: false,
        lockout_end: None,
        access_failed_count: 0,
    };
    if let Err(e) = state.db.create_user(&user).await {
        tracing::error!("Database error creating user: {e}");
        return problem(StatusCode::INTERNAL_SERVER_ERROR, "Couldn't create the account.");
    }
    StatusCode::OK.into_response()
}

#[derive(Deserialize)]
#[serde(rename_all = "camelCase")]
struct LoginQuery {
    #[serde(default)]
    use_cookies: bool,
    #[serde(default)]
    use_session_cookies: bool,
}

async fn auth_login(
    State(state): State<AppState>,
    Query(q): Query<LoginQuery>,
    headers: HeaderMap,
    extensions: axum::http::Extensions,
    Json(r): Json<AuthRequest>,
) -> Response {
    let ip = client_ip(
        &headers,
        extensions.get::<ConnectInfo<SocketAddr>>().map(|c| c.0),
        &state,
    );
    if let Err(resp) = check_rate_limit(&state.auth_limiter, &ip) {
        return resp;
    }
    let email = r.email.trim();
    let user = match state.db.find_user_by_email(email).await {
        Ok(Some(u)) => u,
        Ok(None) => return problem(StatusCode::UNAUTHORIZED, "Failed"),
        Err(e) => {
            tracing::error!("Database error during login: {e}");
            return problem(StatusCode::INTERNAL_SERVER_ERROR, "Couldn't sign in.");
        }
    };

    if user.lockout_end.is_some_and(|end| end > Utc::now()) {
        return problem(StatusCode::UNAUTHORIZED, "LockedOut");
    }

    if !verify_password(&user.password_hash, &r.password) {
        let failed = user.access_failed_count + 1;
        let lock_end = if failed >= 5 {
            Some(Utc::now() + chrono::Duration::minutes(15))
        } else {
            None
        };
        let _ = state.db.update_lockout(user.id, failed, lock_end).await;
        if lock_end.is_some() {
            return problem(StatusCode::UNAUTHORIZED, "LockedOut");
        }
        return problem(StatusCode::UNAUTHORIZED, "Failed");
    }

    if user.access_failed_count > 0 || user.lockout_end.is_some() {
        let _ = state.db.update_lockout(user.id, 0, None).await;
    }

    if q.use_cookies || q.use_session_cookies {
        let cookie_tok = sign_token(
            &state.token_secret,
            user.id,
            &user.security_stamp,
            TokenKind::Cookie,
            COOKIE_TTL_SECS,
        );
        let max_age = if q.use_session_cookies { 0 } else { COOKIE_TTL_SECS };
        let hdr = build_auth_cookie(&cookie_tok, request_is_https(&headers), max_age);
        let mut resp = StatusCode::OK.into_response();
        if let Ok(val) = HeaderValue::from_str(&hdr) {
            resp.headers_mut().append(SET_COOKIE, val);
        }
        return resp;
    }

    let access_token = sign_token(
        &state.token_secret,
        user.id,
        &user.security_stamp,
        TokenKind::Access,
        ACCESS_TTL_SECS,
    );
    let refresh_token = sign_token(
        &state.token_secret,
        user.id,
        &user.security_stamp,
        TokenKind::Refresh,
        REFRESH_TTL_SECS,
    );
    Json(TokenResponse {
        token_type: "Bearer".into(),
        access_token,
        expires_in: ACCESS_TTL_SECS,
        refresh_token,
    })
    .into_response()
}

async fn auth_refresh(
    State(state): State<AppState>,
    headers: HeaderMap,
    extensions: axum::http::Extensions,
    Json(r): Json<RefreshRequest>,
) -> Response {
    let ip = client_ip(
        &headers,
        extensions.get::<ConnectInfo<SocketAddr>>().map(|c| c.0),
        &state,
    );
    if let Err(resp) = check_rate_limit(&state.auth_limiter, &ip) {
        return resp;
    }
    let Some(claims) = verify_token(&state.token_secret, &r.refresh_token, TokenKind::Refresh) else {
        return StatusCode::UNAUTHORIZED.into_response();
    };
    let Ok(Some(user)) = state.db.find_user_by_id(claims.sub).await else {
        return StatusCode::UNAUTHORIZED.into_response();
    };
    if user.security_stamp != claims.stamp {
        return StatusCode::UNAUTHORIZED.into_response();
    }
    Json(TokenResponse {
        token_type: "Bearer".into(),
        access_token: sign_token(
            &state.token_secret,
            user.id,
            &user.security_stamp,
            TokenKind::Access,
            ACCESS_TTL_SECS,
        ),
        expires_in: ACCESS_TTL_SECS,
        refresh_token: sign_token(
            &state.token_secret,
            user.id,
            &user.security_stamp,
            TokenKind::Refresh,
            REFRESH_TTL_SECS,
        ),
    })
    .into_response()
}

async fn auth_logout(headers: HeaderMap) -> Response {
    let mut resp = StatusCode::NO_CONTENT.into_response();
    let cleared = build_auth_cookie("", request_is_https(&headers), 0);
    if let Ok(val) = HeaderValue::from_str(&cleared) {
        resp.headers_mut().append(SET_COOKIE, val);
    }
    resp
}

async fn auth_forgot(
    State(state): State<AppState>,
    headers: HeaderMap,
    extensions: axum::http::Extensions,
    Json(r): Json<ForgotPasswordRequest>,
) -> Response {
    let ip = client_ip(
        &headers,
        extensions.get::<ConnectInfo<SocketAddr>>().map(|c| c.0),
        &state,
    );
    if let Err(resp) = check_rate_limit(&state.auth_limiter, &ip) {
        return resp;
    }
    if state.email.check().await.cant_send() {
        tracing::error!("A password-reset email couldn't be sent, because email isn't working.");
        state.alerts.record("auth/forgot", "Email isn't working.");
        return problem(
            StatusCode::SERVICE_UNAVAILABLE,
            "Salus can't send email right now, so there's no link on its way. Please try again later.",
        );
    }
    let email = r.email.as_deref().unwrap_or("").trim();
    if let Ok(Some(user)) = state.db.find_user_by_email(email).await {
        let token = sign_token(
            &state.token_secret,
            user.id,
            &user.security_stamp,
            TokenKind::Reset,
            RESET_TTL_SECS,
        );
        let code = B64_URL.encode(token.as_bytes());
        let link = format!(
            "{}/reset-password?email={}&code={code}",
            state.config.site(),
            urlencoding::encode(&user.email)
        );
        if let Err(e) = state.email.send(&Emails::password_reset(&user.email, &link)).await {
            tracing::error!("Couldn't send a password-reset email: {e}");
            state.alerts.record("auth/forgot", "Couldn't send a password-reset email");
        }
    }
    StatusCode::OK.into_response()
}

async fn auth_reset(
    State(state): State<AppState>,
    headers: HeaderMap,
    extensions: axum::http::Extensions,
    Json(r): Json<ResetPasswordRequest>,
) -> Response {
    let ip = client_ip(
        &headers,
        extensions.get::<ConnectInfo<SocketAddr>>().map(|c| c.0),
        &state,
    );
    if let Err(resp) = check_rate_limit(&state.auth_limiter, &ip) {
        return resp;
    }
    let bad_link = || {
        validation_problem(
            "code",
            "This reset link has expired or was already used. Ask for a new one.",
        )
    };
    let email = r.email.as_deref().unwrap_or("").trim();
    let Ok(Some(user)) = state.db.find_user_by_email(email).await else {
        return bad_link();
    };
    let Ok(decoded_bytes) = B64_URL.decode(r.code.as_deref().unwrap_or("")) else {
        return bad_link();
    };
    let Ok(token) = String::from_utf8(decoded_bytes) else {
        return bad_link();
    };
    let Some(claims) = verify_token(&state.token_secret, &token, TokenKind::Reset) else {
        return bad_link();
    };
    if claims.sub != user.id || claims.stamp != user.security_stamp {
        return bad_link();
    }
    let new_pw = r.new_password.as_deref().unwrap_or("");
    if new_pw.chars().count() < 10 {
        return validation_problem(
            "PasswordTooShort",
            "Passwords must be at least 10 characters.",
        );
    }
    if let Err(e) = state
        .db
        .update_password(user.id, &hash_password(new_pw), &new_stamp(), true)
        .await
    {
        tracing::error!("Couldn't reset password: {e}");
        return problem(StatusCode::INTERNAL_SERVER_ERROR, "Couldn't reset password.");
    }
    StatusCode::NO_CONTENT.into_response()
}

// ---------- Account (/api/me/*) ----------

async fn me_get(
    State(state): State<AppState>,
    req: Request,
) -> Response {
    let user = req.extensions().get::<AuthUser>().unwrap().clone();
    let has_profile = state.db.get_state(user.id).await.ok().flatten().is_some();
    Json(MeResponse {
        email: user.email,
        has_profile,
    })
    .into_response()
}

async fn delete_account_post(
    State(state): State<AppState>,
    headers: HeaderMap,
    extensions: axum::http::Extensions,
    axum::Extension(user): axum::Extension<AuthUser>,
    Json(r): Json<DeleteAccountRequest>,
) -> Response {
    let ip = client_ip(
        &headers,
        extensions.get::<ConnectInfo<SocketAddr>>().map(|c| c.0),
        &state,
    );
    if let Err(resp) = check_rate_limit(&state.auth_limiter, &ip) {
        return resp;
    }
    let Ok(Some(account)) = state.db.find_user_by_id(user.id).await else {
        return StatusCode::UNAUTHORIZED.into_response();
    };
    if !verify_password(&account.password_hash, r.password.as_deref().unwrap_or("")) {
        return validation_problem("password", "That password isn't right.");
    }
    if let Err(e) = state.db.delete_user(account.id).await {
        tracing::error!("Couldn't delete an account: {e}");
        return problem(
            StatusCode::INTERNAL_SERVER_ERROR,
            "Couldn't delete the account. Please try again.",
        );
    }
    let mut resp = StatusCode::NO_CONTENT.into_response();
    let cleared = build_auth_cookie("", request_is_https(&headers), 0);
    if let Ok(val) = HeaderValue::from_str(&cleared) {
        resp.headers_mut().append(SET_COOKIE, val);
    }
    resp
}

async fn password_post(
    State(state): State<AppState>,
    headers: HeaderMap,
    extensions: axum::http::Extensions,
    axum::Extension(user): axum::Extension<AuthUser>,
    Json(r): Json<ChangePasswordRequest>,
) -> Response {
    let ip = client_ip(
        &headers,
        extensions.get::<ConnectInfo<SocketAddr>>().map(|c| c.0),
        &state,
    );
    if let Err(resp) = check_rate_limit(&state.auth_limiter, &ip) {
        return resp;
    }
    let Ok(Some(account)) = state.db.find_user_by_id(user.id).await else {
        return StatusCode::UNAUTHORIZED.into_response();
    };
    if !verify_password(
        &account.password_hash,
        r.current_password.as_deref().unwrap_or(""),
    ) {
        return validation_problem("currentPassword", "That current password isn't right.");
    }
    let next_pw = r.new_password.as_deref().unwrap_or("");
    if next_pw.chars().count() < 10 {
        return validation_problem("newPassword", "Passwords must be at least 10 characters.");
    }
    let stamp = new_stamp();
    if let Err(e) = state
        .db
        .update_password(account.id, &hash_password(next_pw), &stamp, false)
        .await
    {
        tracing::error!("Couldn't change password: {e}");
        return problem(StatusCode::INTERNAL_SERVER_ERROR, "Couldn't change password.");
    }
    let mut resp = StatusCode::NO_CONTENT.into_response();
    // Refresh browser cookie session so this tab stays signed in while other devices sign out.
    if headers.get("authorization").is_none() {
        let cookie_tok = sign_token(
            &state.token_secret,
            account.id,
            &stamp,
            TokenKind::Cookie,
            COOKIE_TTL_SECS,
        );
        let hdr = build_auth_cookie(&cookie_tok, request_is_https(&headers), COOKIE_TTL_SECS);
        if let Ok(val) = HeaderValue::from_str(&hdr) {
            resp.headers_mut().append(SET_COOKIE, val);
        }
    }
    resp
}

async fn export_get(
    State(state): State<AppState>,
    headers: HeaderMap,
    extensions: axum::http::Extensions,
    axum::Extension(user): axum::Extension<AuthUser>,
) -> Response {
    let ip = client_ip(
        &headers,
        extensions.get::<ConnectInfo<SocketAddr>>().map(|c| c.0),
        &state,
    );
    if let Err(resp) = check_rate_limit(&state.auth_limiter, &ip) {
        return resp;
    }
    let Ok(Some(account)) = state.db.find_user_by_id(user.id).await else {
        return StatusCode::UNAUTHORIZED.into_response();
    };
    let raw_state = state.db.get_state_raw(account.id).await.ok().flatten();
    let salus_json: Value = raw_state
        .and_then(|s| serde_json::from_str(&s).ok())
        .unwrap_or(Value::Null);
    let devices = state
        .db
        .list_push_subscriptions(Some(account.id))
        .await
        .unwrap_or_default();
    let now = Utc::now();
    let devices_json: Vec<Value> = devices
        .into_iter()
        .map(|d| {
            let service = Url::parse(&d.endpoint)
                .ok()
                .and_then(|u| u.host_str().map(String::from));
            json!({
                "service": service,
                "address": d.endpoint,
                "turnedOnAt": d.created_utc.format("%Y-%m-%dT%H:%M:%SZ").to_string(),
            })
        })
        .collect();
    let payload = json!({
        "about": "Everything Salus keeps about you. Your password is stored scrambled, so it can't be read and isn't here. The private keys for sending notifications to your devices are left out too.",
        "downloadedAt": now.format("%Y-%m-%dT%H:%M:%SZ").to_string(),
        "email": account.email,
        "devicesWithNotifications": devices_json,
        "salus": salus_json,
    });
    let body = serde_json::to_vec_pretty(&payload).unwrap_or_default();
    let filename = format!("salus-data-{}.json", now.format("%Y-%m-%d"));
    let mut resp = (StatusCode::OK, body).into_response();
    resp.headers_mut()
        .insert(CONTENT_TYPE, HeaderValue::from_static("application/json"));
    resp.headers_mut()
        .insert(CACHE_CONTROL, HeaderValue::from_static("no-store"));
    if let Ok(cd) = HeaderValue::from_str(&format!("attachment; filename=\"{filename}\"")) {
        resp.headers_mut().insert(CONTENT_DISPOSITION, cd);
    }
    resp
}

// ---------- Profile / Forecast / Check-ins ----------

async fn profile_post(
    State(state): State<AppState>,
    axum::Extension(user): axum::Extension<AuthUser>,
    Json(r): Json<OnboardingRequest>,
) -> Response {
    let tz_id = r
        .time_zone_id
        .as_deref()
        .map(str::trim)
        .filter(|s| !s.is_empty())
        .unwrap_or("America/Chicago");
    if let Some(p) = onboarding_problem(&r, tz_id) {
        return p;
    }
    if state.db.get_state(user.id).await.ok().flatten().is_some() {
        return (
            StatusCode::CONFLICT,
            Json(json!({ "message": "This account has already done the quiz." })),
        )
            .into_response();
    }
    let tz = parse_tz(tz_id).unwrap();
    let start = state.svc.now().with_timezone(&tz).date_naive();
    let profile = OnboardingProfile {
        wake_hour: r.wake_hour,
        bed_hour: r.bed_hour,
        schedule: r.schedule,
        largest_meal: r.largest_meal,
        graze: r.graze,
        skip: r.skip,
        triggers: r.triggers.unwrap_or_default(),
        craving_type: r.craving_type,
        nudge_style: r.nudge_style,
        start_date: start,
        time_zone_id: tz_id.to_string(),
        go_tos: None,
    };
    let ustate = UserState::new(user.id, profile);
    if let Err(e) = state.db.create_state(&ustate).await {
        tracing::error!("Couldn't create state: {e}");
        return problem(StatusCode::INTERNAL_SERVER_ERROR, "Couldn't save your quiz.");
    }
    let dto = state.svc.dto(&ustate, start);
    (
        StatusCode::CREATED,
        Json(OnboardingResponse {
            user_id: user.id,
            forecast: dto,
        }),
    )
        .into_response()
}

async fn profile_get(
    State(state): State<AppState>,
    axum::Extension(user): axum::Extension<AuthUser>,
) -> Response {
    match state.db.get_state(user.id).await {
        Ok(Some(u)) => Json(mapping::about_me_dto(&u)).into_response(),
        Ok(None) => StatusCode::NOT_FOUND.into_response(),
        Err(_) => StatusCode::INTERNAL_SERVER_ERROR.into_response(),
    }
}

async fn profile_put(
    State(state): State<AppState>,
    axum::Extension(user): axum::Extension<AuthUser>,
    Json(r): Json<OnboardingRequest>,
) -> Response {
    if let Some(tz_id) = r.time_zone_id.as_deref().filter(|s| !s.trim().is_empty()) {
        if let Some(p) = onboarding_problem(&r, tz_id) {
            return p;
        }
    }
    if let Some(p) = onboarding_problem(&r, "UTC") {
        return p;
    }
    let now = state.svc.now();
    let res = state
        .db
        .update_state(user.id, |u| {
            let next = OnboardingProfile {
                wake_hour: r.wake_hour,
                bed_hour: r.bed_hour,
                schedule: r.schedule,
                largest_meal: r.largest_meal,
                graze: r.graze,
                skip: r.skip,
                triggers: r.triggers.clone().unwrap_or_default(),
                craving_type: r.craving_type,
                nudge_style: r.nudge_style,
                start_date: u.profile.start_date,
                time_zone_id: r
                    .time_zone_id
                    .as_deref()
                    .filter(|s| !s.trim().is_empty())
                    .map(String::from)
                    .unwrap_or_else(|| u.profile.time_zone_id.clone()),
                go_tos: u.profile.go_tos.clone(),
            };
            u.change_profile(next, now);
            state.svc.dto(u, state.svc.today(&u.profile))
        })
        .await;
    match res {
        Ok(Some(dto)) => Json(dto).into_response(),
        Ok(None) => StatusCode::NOT_FOUND.into_response(),
        Err(_) => StatusCode::INTERNAL_SERVER_ERROR.into_response(),
    }
}

async fn time_zone_put(
    State(state): State<AppState>,
    axum::Extension(user): axum::Extension<AuthUser>,
    Json(r): Json<TimeZoneRequest>,
) -> Response {
    if r.time_zone_id.trim().is_empty() || parse_tz(&r.time_zone_id).is_none() {
        return validation_problem("timeZoneId", "Unknown time zone.");
    }
    let now = state.svc.now();
    let res = state
        .db
        .update_state(user.id, |u| {
            let mut next = u.profile.clone();
            next.time_zone_id = r.time_zone_id.clone();
            u.change_profile(next, now);
            state.svc.dto(u, state.svc.today(&u.profile))
        })
        .await;
    match res {
        Ok(Some(dto)) => Json(dto).into_response(),
        Ok(None) => StatusCode::NOT_FOUND.into_response(),
        Err(_) => StatusCode::INTERNAL_SERVER_ERROR.into_response(),
    }
}

async fn go_tos_put(
    State(state): State<AppState>,
    axum::Extension(user): axum::Extension<AuthUser>,
    Json(r): Json<GoTosRequest>,
) -> Response {
    let foods = GoTos::tidy(r.foods.unwrap_or_default());
    let activities = GoTos::tidy(r.activities.unwrap_or_default());
    if foods.len() > GoTos::MOST || activities.len() > GoTos::MOST {
        return validation_problem(
            "list",
            &format!("Keep each list to {} or fewer.", GoTos::MOST),
        );
    }
    if foods
        .iter()
        .chain(activities.iter())
        .any(|t| t.chars().count() > GoTos::LONGEST)
    {
        return validation_problem(
            "text",
            &format!("Keep each one to {} letters or fewer.", GoTos::LONGEST),
        );
    }
    let res = state
        .db
        .update_state(user.id, |u| {
            u.profile.go_tos = if foods.is_empty() && activities.is_empty() {
                None
            } else {
                Some(GoTos {
                    foods: foods.clone(),
                    activities: activities.clone(),
                })
            };
            state.svc.dto(u, state.svc.today(&u.profile))
        })
        .await;
    match res {
        Ok(Some(dto)) => Json(dto).into_response(),
        Ok(None) => StatusCode::NOT_FOUND.into_response(),
        Err(_) => StatusCode::INTERNAL_SERVER_ERROR.into_response(),
    }
}

async fn notifications_put(
    State(state): State<AppState>,
    axum::Extension(user): axum::Extension<AuthUser>,
    Json(r): Json<NotificationsRequest>,
) -> Response {
    let now = state.svc.now();
    let res = state
        .db
        .update_state(user.id, |u| {
            let cur = &u.notifications;
            let paused_until = match r.paused {
                Some(true) => Some(now + NotificationChoices::pause_duration()),
                Some(false) => None,
                None => cur.paused_until,
            };
            u.notifications = NotificationChoices {
                heads_ups: r.heads_ups.unwrap_or(cur.heads_ups),
                checkout: r.checkout.unwrap_or(cur.checkout),
                paused_until,
            };
            state.svc.asks(u, &user.email)
        })
        .await;
    match res {
        Ok(Some(dto)) => Json(dto).into_response(),
        Ok(None) => StatusCode::NOT_FOUND.into_response(),
        Err(_) => StatusCode::INTERNAL_SERVER_ERROR.into_response(),
    }
}

#[derive(Deserialize)]
struct ForecastQuery {
    date: Option<NaiveDate>,
}

async fn forecast_get(
    State(state): State<AppState>,
    Query(q): Query<ForecastQuery>,
    axum::Extension(user): axum::Extension<AuthUser>,
) -> Response {
    match state.db.get_state(user.id).await {
        Ok(Some(u)) => {
            let d = q.date.unwrap_or_else(|| state.svc.today(&u.profile));
            Json(state.svc.dto(&u, d)).into_response()
        }
        Ok(None) => StatusCode::NOT_FOUND.into_response(),
        Err(_) => StatusCode::INTERNAL_SERVER_ERROR.into_response(),
    }
}

async fn checkins_post(
    State(state): State<AppState>,
    axum::Extension(user): axum::Extension<AuthUser>,
    Json(r): Json<CheckInRequest>,
) -> Response {
    if !(1..=10).contains(&r.level) {
        return validation_problem("level", "Level must be 1–10.");
    }
    let now = state.svc.now();
    let res = state
        .db
        .update_state(user.id, |u| {
            let may = u.consent_now() == Some(true);
            let cues = r.cues.clone().map(|cs| {
                let mut dedup = Vec::new();
                for c in cs {
                    if (may || !Cues::needs_permission(c)) && !dedup.contains(&c) {
                        dedup.push(c);
                    }
                }
                dedup
            });
            u.check_ins.push(CheckIn {
                at: r.at.unwrap_or(now),
                level: r.level,
                context: r.context.clone().unwrap_or_default(),
                weight: 1.0,
                source: salus_core::CheckInSource::User,
                cues,
                mood: if may { r.mood } else { None },
                local_hour: None,
            });
            state.svc.dto(u, state.svc.today(&u.profile))
        })
        .await;
    match res {
        Ok(Some(dto)) => Json(dto).into_response(),
        Ok(None) => StatusCode::NOT_FOUND.into_response(),
        Err(_) => StatusCode::INTERNAL_SERVER_ERROR.into_response(),
    }
}

// ---------- Consent-gated answers ----------

async fn asks_get(
    State(state): State<AppState>,
    axum::Extension(user): axum::Extension<AuthUser>,
) -> Response {
    match state.db.get_state(user.id).await {
        Ok(Some(u)) => Json(state.svc.asks(&u, &user.email)).into_response(),
        Ok(None) => StatusCode::NOT_FOUND.into_response(),
        Err(_) => StatusCode::INTERNAL_SERVER_ERROR.into_response(),
    }
}

async fn keep_answers_put(
    State(state): State<AppState>,
    axum::Extension(user): axum::Extension<AuthUser>,
    Json(r): Json<KeepAnswersRequest>,
) -> Response {
    let now = state.svc.now();
    let res = state
        .db
        .update_state(user.id, |u| {
            u.set_consent(r.keep, now);
            state.svc.asks(u, &user.email)
        })
        .await;
    match res {
        Ok(Some(dto)) => Json(dto).into_response(),
        Ok(None) => StatusCode::NOT_FOUND.into_response(),
        Err(_) => StatusCode::INTERNAL_SERVER_ERROR.into_response(),
    }
}

async fn record_with_consent<F>(state: &AppState, user: &AuthUser, mut record: F) -> Response
where
    F: FnMut(&mut UserState) -> Option<Response>,
{
    let mut refused = false;
    let mut problem_resp = None;
    let res = state
        .db
        .update_state(user.id, |u| {
            if u.consent_now() != Some(true) {
                refused = true;
            } else {
                problem_resp = record(u);
            }
            state.svc.asks(u, &user.email)
        })
        .await;
    if let Some(p) = problem_resp {
        return p;
    }
    match res {
        Ok(None) => StatusCode::NOT_FOUND.into_response(),
        Ok(Some(_)) if refused => (
            StatusCode::CONFLICT,
            Json(json!({ "message": "This account hasn't agreed to keep these answers." })),
        )
            .into_response(),
        Ok(Some(dto)) => Json(dto).into_response(),
        Err(_) => StatusCode::INTERNAL_SERVER_ERROR.into_response(),
    }
}

async fn hunger_post(
    State(state): State<AppState>,
    axum::Extension(user): axum::Extension<AuthUser>,
    Json(r): Json<HungerRequest>,
) -> Response {
    let now = state.svc.now();
    record_with_consent(&state, &user, |u| {
        u.hunger.push(HungerAnswer {
            at: now,
            answer: r.answer,
        });
        None
    })
    .await
}

async fn fullness_post(
    State(state): State<AppState>,
    axum::Extension(user): axum::Extension<AuthUser>,
    Json(r): Json<FullnessRequest>,
) -> Response {
    let now = state.svc.now();
    record_with_consent(&state, &user, |u| {
        u.fullness.push(FullnessAnswer {
            at: now,
            moment: r.moment,
            feeling: r.feeling,
        });
        None
    })
    .await
}

async fn loops_post(
    State(state): State<AppState>,
    axum::Extension(user): axum::Extension<AuthUser>,
    Json(r): Json<LoopRequest>,
) -> Response {
    if r.level.is_some_and(|l| !(1..=10).contains(&l)) {
        return validation_problem("level", "Level must be 1–10.");
    }
    let now = state.svc.now();
    record_with_consent(&state, &user, |u| {
        u.loops.push(CravingLoop {
            id: Uuid::new_v4(),
            at: now,
            choice: r.choice,
            level: r.level,
            after: None,
            after_at: None,
            helped: None,
            helped_own: None,
        });
        None
    })
    .await
}

async fn loop_follow_up_post(
    State(state): State<AppState>,
    Path(id): Path<Uuid>,
    axum::Extension(user): axum::Extension<AuthUser>,
    Json(r): Json<FollowUpRequest>,
) -> Response {
    let now = state.svc.now();
    record_with_consent(&state, &user, |u| {
        let Some(item) = u.loops.iter_mut().find(|l| l.id == id) else {
            return Some(StatusCode::NOT_FOUND.into_response());
        };
        if !FollowUps::fits(item.choice, r.answer) {
            return Some(validation_problem("answer", "That answer doesn't fit the question."));
        }
        if item.after.is_none() {
            item.after = Some(r.answer);
            item.after_at = Some(now);
        }
        None
    })
    .await
}

async fn loop_helped_post(
    State(state): State<AppState>,
    Path(id): Path<Uuid>,
    axum::Extension(user): axum::Extension<AuthUser>,
    Json(r): Json<HelpedRequest>,
) -> Response {
    record_with_consent(&state, &user, |u| {
        let Some(idx) = u.loops.iter().position(|l| l.id == id) else {
            return Some(StatusCode::NOT_FOUND.into_response());
        };
        let choice = u.loops[idx].choice;
        let after = u.loops[idx].after;
        let own = r.own.as_deref().and_then(|o| {
            Helping::own_for(choice, u.profile.go_tos.as_ref())
                .iter()
                .find(|x| x.eq_ignore_ascii_case(o))
                .cloned()
        });
        let valid = Helping::asks(after)
            && match r.help {
                Some(help) => r.own.is_none() && Helping::answers_for(choice).contains(&help),
                None => own.is_some(),
            };
        if !valid {
            return Some(validation_problem("help", "That answer doesn't fit the question."));
        }
        if u.loops[idx].helped.is_none() && u.loops[idx].helped_own.is_none() {
            u.loops[idx].helped = r.help;
            u.loops[idx].helped_own = own;
        }
        None
    })
    .await
}

// ---------- GLP-1 mode ----------

async fn glp_put(
    State(state): State<AppState>,
    axum::Extension(user): axum::Extension<AuthUser>,
    Json(r): Json<GlpStageRequest>,
) -> Response {
    let now = state.svc.now();
    let res = state
        .db
        .update_state(user.id, |u| {
            let next = match &u.glp {
                Some(g) => g.move_to(r.stage, now, Some(&u.rule_stats)),
                None => GlpMode::start(r.stage, now, Some(&u.rule_stats)),
            };
            u.glp = Some(next);
            state.svc.asks(u, &user.email)
        })
        .await;
    match res {
        Ok(Some(dto)) => Json(dto).into_response(),
        Ok(None) => StatusCode::NOT_FOUND.into_response(),
        Err(_) => StatusCode::INTERNAL_SERVER_ERROR.into_response(),
    }
}

async fn glp_delete(
    State(state): State<AppState>,
    axum::Extension(user): axum::Extension<AuthUser>,
) -> Response {
    let res = state
        .db
        .update_state(user.id, |u| {
            u.glp = None;
            u.meals_sent.clear();
            state.svc.asks(u, &user.email)
        })
        .await;
    match res {
        Ok(Some(dto)) => Json(dto).into_response(),
        Ok(None) => StatusCode::NOT_FOUND.into_response(),
        Err(_) => StatusCode::INTERNAL_SERVER_ERROR.into_response(),
    }
}

async fn change_glp<F>(state: &AppState, user: &AuthUser, mut f: F) -> Response
where
    F: FnMut(&GlpMode) -> GlpMode,
{
    let mut off = false;
    let res = state
        .db
        .update_state(user.id, |u| {
            if let Some(g) = &u.glp {
                u.glp = Some(f(g));
            } else {
                off = true;
            }
            state.svc.asks(u, &user.email)
        })
        .await;
    match res {
        Ok(None) => StatusCode::NOT_FOUND.into_response(),
        Ok(Some(_)) if off => (
            StatusCode::CONFLICT,
            Json(json!({ "message": "The GLP-1 mode is off." })),
        )
            .into_response(),
        Ok(Some(dto)) => Json(dto).into_response(),
        Err(_) => StatusCode::INTERNAL_SERVER_ERROR.into_response(),
    }
}

async fn glp_meals_put(
    State(state): State<AppState>,
    axum::Extension(user): axum::Extension<AuthUser>,
    Json(r): Json<MealHoursRequest>,
) -> Response {
    let Some(hours) = r.hours else {
        return validation_problem(
            "hours",
            &format!("Pick up to {} hours, each 0–23.", GlpMode::MOST_MEALS),
        );
    };
    let mut distinct: Vec<i32> = hours.iter().copied().collect();
    distinct.sort();
    distinct.dedup();
    if hours.iter().any(|h| !(0..=23).contains(h)) || distinct.len() > GlpMode::MOST_MEALS {
        return validation_problem(
            "hours",
            &format!("Pick up to {} hours, each 0–23.", GlpMode::MOST_MEALS),
        );
    }
    change_glp(&state, &user, |g| GlpMode {
        meal_hours: distinct.clone(),
        ..g.clone()
    })
    .await
}

async fn glp_comfort_post(
    State(state): State<AppState>,
    axum::Extension(user): axum::Extension<AuthUser>,
    Json(r): Json<ComfortRequest>,
) -> Response {
    let now = state.svc.now();
    change_glp(&state, &user, |g| g.add_comfort(r.answer, now)).await
}

async fn glp_same_post(
    State(state): State<AppState>,
    axum::Extension(user): axum::Extension<AuthUser>,
) -> Response {
    let now = state.svc.now();
    change_glp(&state, &user, |g| GlpMode {
        asked_at: Some(now),
        ..g.clone()
    })
    .await
}

// ---------- Context, Checkout, Weekly, Vesta, Look, Nudges ----------

async fn context_put(
    State(state): State<AppState>,
    Path(date): Path<NaiveDate>,
    axum::Extension(user): axum::Extension<AuthUser>,
    Json(r): Json<ContextRequest>,
) -> Response {
    let key = date_key(date);
    let res = state
        .db
        .update_state(user.id, |u| {
            let cur = u.contexts.get(&key).cloned().unwrap_or(DailyContext {
                date,
                sleep: None,
                back_to_back_meetings: false,
                activity: None,
            });
            u.contexts.insert(
                key.clone(),
                DailyContext {
                    date,
                    sleep: r.sleep.or(cur.sleep),
                    back_to_back_meetings: r.back_to_back_meetings.unwrap_or(cur.back_to_back_meetings),
                    activity: r.activity.or(cur.activity),
                },
            );
            state.svc.dto(u, date)
        })
        .await;
    match res {
        Ok(Some(dto)) => Json(dto).into_response(),
        Ok(None) => StatusCode::NOT_FOUND.into_response(),
        Err(_) => StatusCode::INTERNAL_SERVER_ERROR.into_response(),
    }
}

async fn checkout_post(
    State(state): State<AppState>,
    axum::Extension(user): axum::Extension<AuthUser>,
    Json(r): Json<CheckoutRequest>,
) -> Response {
    let mut problem_resp = None;
    let res = state
        .db
        .update_state(user.id, |u| {
            let today = state.svc.today(&u.profile);
            if r.date > today || r.date < today - chrono::Duration::days(1) {
                problem_resp = Some(validation_problem("date", "That day has passed."));
                return None;
            }
            let day_k = date_key(r.date);
            if u.checkouts.insert(day_k.clone()) && !r.passed {
                let f = state.svc.forecast_for(u, r.date);
                let rated: HashSet<i32> = f
                    .zones
                    .iter()
                    .map(|z| z.start_hour)
                    .filter(|h| u.feedback_given.contains(&format!("{day_k}@{h}")))
                    .collect();
                let parts = r.parts.clone().unwrap_or_default();
                let result = Checkout::apply(
                    &u.profile,
                    &f,
                    &parts,
                    &rated,
                    state.svc.local_now(&u.profile),
                    &u.rule_stats,
                );
                u.rule_stats = result.rule_stats;
                u.check_ins.extend(result.new_check_ins);
                for h in result.answered {
                    u.feedback_given.insert(format!("{day_k}@{h}"));
                }
            }
            Some(state.svc.dto(u, today))
        })
        .await;
    if let Some(p) = problem_resp {
        return p;
    }
    match res {
        Ok(Some(Some(dto))) => Json(dto).into_response(),
        _ => StatusCode::NOT_FOUND.into_response(),
    }
}

async fn week_get(
    State(state): State<AppState>,
    axum::Extension(user): axum::Extension<AuthUser>,
) -> Response {
    match state.db.get_state(user.id).await {
        Ok(Some(u)) => Json(state.svc.week(&u)).into_response(),
        Ok(None) => StatusCode::NOT_FOUND.into_response(),
        Err(_) => StatusCode::INTERNAL_SERVER_ERROR.into_response(),
    }
}

async fn week_experiment_put(
    State(state): State<AppState>,
    axum::Extension(user): axum::Extension<AuthUser>,
    Json(r): Json<TryRequest>,
) -> Response {
    let res = state
        .db
        .update_state(user.id, |u| {
            state.svc.try_experiment(u, r.should_try);
            state.svc.week(u)
        })
        .await;
    match res {
        Ok(Some(dto)) => Json(dto).into_response(),
        Ok(None) => StatusCode::NOT_FOUND.into_response(),
        Err(_) => StatusCode::INTERNAL_SERVER_ERROR.into_response(),
    }
}

async fn vesta_get(
    State(state): State<AppState>,
    axum::Extension(user): axum::Extension<AuthUser>,
) -> Response {
    match state.db.get_state(user.id).await {
        Ok(Some(u)) => {
            if !state.svc.has_premium(&u, &user.email) {
                return StatusCode::FORBIDDEN.into_response();
            }
            Json(VestaChats::for_moment(&state.svc.vesta_now(&u, None))).into_response()
        }
        Ok(None) => StatusCode::NOT_FOUND.into_response(),
        Err(_) => StatusCode::INTERNAL_SERVER_ERROR.into_response(),
    }
}

async fn vesta_typed_post(
    State(state): State<AppState>,
    axum::Extension(user): axum::Extension<AuthUser>,
    Json(r): Json<VestaTypedRequest>,
) -> Response {
    let Ok(Some(u)) = state.db.get_state(user.id).await else {
        return StatusCode::NOT_FOUND.into_response();
    };
    if !state.svc.has_premium(&u, &user.email) {
        return StatusCode::FORBIDDEN.into_response();
    }
    let text = r.text.as_deref().unwrap_or("");
    if text.trim().is_empty() || text.chars().count() > VestaReply::LONGEST {
        return validation_problem("text", "Type a few words.");
    }
    let at = state.svc.vesta_now(&u, Some(r.time));
    Json(VestaFoods::answer(text, &at)).into_response()
}

async fn look_put(
    State(state): State<AppState>,
    axum::Extension(user): axum::Extension<AuthUser>,
    Json(r): Json<LookRequest>,
) -> Response {
    let Ok(Some(cur)) = state.db.get_state(user.id).await else {
        return StatusCode::NOT_FOUND.into_response();
    };
    if !state.svc.has_premium(&cur, &user.email) {
        return StatusCode::FORBIDDEN.into_response();
    }
    let res = state
        .db
        .update_state(user.id, |u| {
            u.look = r.look;
            state.svc.asks(u, &user.email)
        })
        .await;
    match res {
        Ok(Some(dto)) => Json(dto).into_response(),
        Ok(None) => StatusCode::NOT_FOUND.into_response(),
        Err(_) => StatusCode::INTERNAL_SERVER_ERROR.into_response(),
    }
}

#[derive(Deserialize)]
struct NudgesQuery {
    days: Option<i32>,
}

async fn nudges_get(
    State(state): State<AppState>,
    Query(q): Query<NudgesQuery>,
    axum::Extension(user): axum::Extension<AuthUser>,
) -> Response {
    match state.db.get_state(user.id).await {
        Ok(Some(u)) => {
            let list: Vec<_> = state
                .svc
                .upcoming_nudges(&u, q.days.unwrap_or(2))
                .iter()
                .map(mapping::nudge_dto)
                .collect();
            Json(list).into_response()
        }
        Ok(None) => StatusCode::NOT_FOUND.into_response(),
        Err(_) => StatusCode::INTERNAL_SERVER_ERROR.into_response(),
    }
}

// ---------- Push notifications ----------

async fn push_public_key_get(State(state): State<AppState>) -> Response {
    match state.vapid.get().await {
        Ok(k) => Json(PushPublicKeyResponse {
            public_key: k.public,
        })
        .into_response(),
        Err(_) => StatusCode::INTERNAL_SERVER_ERROR.into_response(),
    }
}

async fn push_subscribe_post(
    State(state): State<AppState>,
    axum::Extension(user): axum::Extension<AuthUser>,
    Json(r): Json<PushSubscriptionRequest>,
) -> Response {
    let valid_url = Url::parse(&r.endpoint).is_ok_and(|u| u.scheme() == "https");
    if !valid_url || r.keys.p256dh.trim().is_empty() || r.keys.auth.trim().is_empty() {
        return validation_problem("endpoint", "That isn't a valid push subscription.");
    }
    if let Err(e) = state
        .db
        .upsert_push_subscription(user.id, &r.endpoint, &r.keys.p256dh, &r.keys.auth)
        .await
    {
        tracing::error!("Couldn't save push subscription: {e}");
        return StatusCode::INTERNAL_SERVER_ERROR.into_response();
    }
    StatusCode::NO_CONTENT.into_response()
}

async fn push_unsubscribe_post(
    State(state): State<AppState>,
    axum::Extension(user): axum::Extension<AuthUser>,
    Json(r): Json<PushUnsubscribeRequest>,
) -> Response {
    let _ = state
        .db
        .delete_push_subscription(user.id, &r.endpoint)
        .await;
    StatusCode::NO_CONTENT.into_response()
}

async fn push_test_post(
    State(state): State<AppState>,
    axum::Extension(user): axum::Extension<AuthUser>,
) -> Response {
    let subs = state
        .db
        .list_push_subscriptions(Some(user.id))
        .await
        .unwrap_or_default();
    let msg = PushMessage {
        title: "Notifications are on".into(),
        body: "Salus will give you a heads-up 30 minutes before each craving window.".into(),
        url: "/today".into(),
        tag: "salus-test".into(),
    };
    let mut sent = 0;
    for s in &subs {
        if state.push.send(s, &msg).await == PushResult::Sent {
            sent += 1;
        }
    }
    Json(PushTestResponse { sent }).into_response()
}
