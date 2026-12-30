use std::sync::Arc;
use std::time::Duration;

use axum::body::Body;
use axum::http::{header, Method, Request, StatusCode};
use base64::engine::general_purpose::URL_SAFE_NO_PAD as B64_URL;
use base64::Engine;
use http_body_util::BodyExt;
use serde_json::{json, Value};
use tower::ServiceExt;

use salus_api::alerts::AlertLog;
use salus_api::auth::{hash_password, verify_password};
use salus_api::config::AppConfig;
use salus_api::email::FolderEmailSender;
use salus_api::forecast_service::ForecastService;
use salus_api::push::{encrypt_aes128gcm, vapid_auth_header, VapidKeyStore, WebPushSender};
use salus_api::rate_limit::FixedWindowLimiter;
use salus_api::routes::{build_router, AppState};
use salus_api::storage::{Database, UserState};

async fn test_app(
    mail_dir: &std::path::Path,
    testers: Vec<String>,
) -> (axum::Router, Database, tempfile::TempDir) {
    let tmp = tempfile::tempdir().unwrap();
    let db_path = format!("Data Source={}/salus.db", tmp.path().display());
    let db = Database::connect(Some(&db_path)).await.unwrap();

    let config = AppConfig {
        connection_string: Some(db_path),
        web_address: None,
        base_url: Some("https://salus.example".into()),
        proxy_key: Some("secret-proxy-key".into()),
        email_brevo_api_key: None,
        email_sender: None,
        email_pickup_dir: Some(mail_dir.display().to_string()),
        contact_forward_to: Some("owner@example.com".into()),
        alerts_to: None,
        premium_testers: testers,
        auth_requests_per_minute: 100,
        contact_messages_per_hour: 10,
        push_subject: "https://salus.example".into(),
        push_dispatch_enabled: false,
        keep_awake_url: None,
        port: 0,
        static_dir: None,
    };

    let vapid = Arc::new(VapidKeyStore::new(db.clone()));
    let push = Arc::new(WebPushSender::new(vapid.clone(), config.push_subject.clone()));
    let state = AppState {
        auth_limiter: Arc::new(FixedWindowLimiter::new(
            config.auth_requests_per_minute,
            Duration::from_secs(60),
        )),
        contact_limiter: Arc::new(FixedWindowLimiter::new(
            config.contact_messages_per_hour,
            Duration::from_secs(3600),
        )),
        svc: Arc::new(ForecastService::new(config.clone())),
        email: Arc::new(FolderEmailSender::new(mail_dir)),
        alerts: Arc::new(AlertLog::default()),
        vapid,
        push,
        token_secret: Arc::new(vec![42u8; 32]),
        db: db.clone(),
        config,
    };
    (build_router(state), db, tmp)
}

async fn send(
    app: &axum::Router,
    method: Method,
    uri: &str,
    auth: Option<&str>,
    cookie: Option<&str>,
    body: Option<Value>,
) -> (StatusCode, axum::http::HeaderMap, String) {
    let mut builder = Request::builder().method(method).uri(uri);
    if let Some(tok) = auth {
        builder = builder.header(header::AUTHORIZATION, format!("Bearer {tok}"));
    }
    if let Some(c) = cookie {
        builder = builder.header(header::COOKIE, c);
    }
    let req = match body {
        Some(v) => builder
            .header(header::CONTENT_TYPE, "application/json")
            .body(Body::from(v.to_string()))
            .unwrap(),
        None => builder.body(Body::empty()).unwrap(),
    };
    let resp = app.clone().oneshot(req).await.unwrap();
    let status = resp.status();
    let headers = resp.headers().clone();
    let bytes = resp.into_body().collect().await.unwrap().to_bytes();
    (status, headers, String::from_utf8_lossy(&bytes).into_owned())
}

#[test]
fn identity_v3_password_hash_round_trip() {
    let h = hash_password("correct horse battery");
    assert!(verify_password(&h, "correct horse battery"));
    assert!(!verify_password(&h, "wrong password"));
    assert!(!verify_password("not-base64!!!", "anything"));
}

#[tokio::test]
async fn full_api_lifecycle_and_saved_account_compatibility() {
    let mail = tempfile::tempdir().unwrap();
    let (app, db, _tmp) = test_app(mail.path(), vec!["vesta@example.com".into()]).await;

    // Health + public endpoints
    let (st, _, body) = send(&app, Method::GET, "/api/health", None, None, None).await;
    assert_eq!(st, StatusCode::OK);
    assert!(body.contains("\"status\":\"ok\""));

    let (st, _, _) = send(&app, Method::GET, "/api/health/database", None, None, None).await;
    assert_eq!(st, StatusCode::OK);

    let (st, _, body) = send(&app, Method::GET, "/api/archetypes", None, None, None).await;
    assert_eq!(st, StatusCode::OK);
    let archs: Vec<Value> = serde_json::from_str(&body).unwrap();
    assert_eq!(archs.len(), 6);

    // Reject short password
    let (st, _, _) = send(
        &app,
        Method::POST,
        "/api/auth/register",
        None,
        None,
        Some(json!({ "email": "short@example.com", "password": "short" })),
    )
    .await;
    assert_eq!(st, StatusCode::BAD_REQUEST);

    // Register & login with Bearer token
    let creds = json!({ "email": "vesta@example.com", "password": "correct horse battery" });
    let (st, _, _) = send(&app, Method::POST, "/api/auth/register", None, None, Some(creds.clone())).await;
    assert_eq!(st, StatusCode::OK);

    let (st, _, body) = send(&app, Method::POST, "/api/auth/login", None, None, Some(creds.clone())).await;
    assert_eq!(st, StatusCode::OK);
    let tokens: Value = serde_json::from_str(&body).unwrap();
    let access = tokens["accessToken"].as_str().unwrap().to_string();
    let refresh = tokens["refreshToken"].as_str().unwrap().to_string();

    // Refresh tokens
    let (st, _, body) = send(
        &app,
        Method::POST,
        "/api/auth/refresh",
        None,
        None,
        Some(json!({ "refreshToken": refresh })),
    )
    .await;
    assert_eq!(st, StatusCode::OK);
    assert!(serde_json::from_str::<Value>(&body).unwrap()["accessToken"].is_string());

    // Cookie login works
    let (st, hdrs, _) = send(
        &app,
        Method::POST,
        "/api/auth/login?useCookies=true",
        None,
        None,
        Some(creds.clone()),
    )
    .await;
    assert_eq!(st, StatusCode::OK);
    let set_cookie = hdrs.get(header::SET_COOKIE).unwrap().to_str().unwrap().to_string();
    assert!(set_cookie.contains("salus.auth="));
    assert!(set_cookie.contains("HttpOnly"));
    let cookie_pair = set_cookie.split(';').next().unwrap().to_string();

    let (st, _, body) = send(&app, Method::GET, "/api/me", None, Some(&cookie_pair), None).await;
    assert_eq!(st, StatusCode::OK);
    let me: Value = serde_json::from_str(&body).unwrap();
    assert_eq!(me["email"], "vesta@example.com");
    assert_eq!(me["hasProfile"], false);

    // Load exact legacy SavedAccountTests JSON into DB and verify golden forecast!
    let user = db.find_user_by_email("vesta@example.com").await.unwrap().unwrap();
    let legacy = format!(
        r#"{{"id":"{}","profile":{{"wakeHour":7,"bedHour":23,"schedule":"Office","largestMeal":"Dinner","graze":"Boredom","skip":"None","triggers":["Slump"],"cravingType":"Sweet","nudgeStyle":"Mix","startDate":"2026-12-01","timeZoneId":"UTC"}},"checkIns":[{{"at":"2026-12-02T15:10:00+00:00","level":8,"context":["Slump"],"weight":1,"source":"User"}},{{"at":"2026-12-03T21:00:00+00:00","level":3,"context":[],"weight":2,"source":"Feedback"}}],"contexts":{{"2026-12-10":{{"date":"2026-12-10","sleep":"Poor","backToBackMeetings":true,"activity":null}}}},"ruleStats":{{"slump":{{"accurate":2,"missed":1}}}},"feedbackGiven":["2026-12-02@14"],"nudgesSent":[],"remindersSent":[],"checkInPromptsSent":[]}}"#,
        user.id
    );
    let parsed: UserState = serde_json::from_str(&legacy).unwrap();
    db.create_state(&parsed).await.unwrap();

    let (st, _, body) = send(
        &app,
        Method::GET,
        "/api/me/forecast?date=2026-12-10",
        Some(&access),
        None,
        None,
    )
    .await;
    assert_eq!(st, StatusCode::OK);
    let fc: Value = serde_json::from_str(&body).unwrap();
    let hours: Vec<String> = fc["hours"]
        .as_array()
        .unwrap()
        .iter()
        .map(|h| format!("{}", (h["risk"].as_f64().unwrap() * 100.0).round() as i32))
        .collect();
    assert_eq!(
        hours.join(" "),
        "0 0 0 0 0 0 0 22 22 22 22 22 22 22 81 100 53 66 42 55 51 46 46 0"
    );

    // Consent gating: hunger returns 409 before consent
    let (st, _, _) = send(
        &app,
        Method::POST,
        "/api/me/hunger",
        Some(&access),
        None,
        Some(json!({ "answer": "Yes" })),
    )
    .await;
    assert_eq!(st, StatusCode::CONFLICT);

    // Grant consent -> hunger succeeds
    let (st, _, _) = send(
        &app,
        Method::PUT,
        "/api/me/keep-answers",
        Some(&access),
        None,
        Some(json!({ "keep": true })),
    )
    .await;
    assert_eq!(st, StatusCode::OK);

    let (st, _, _) = send(
        &app,
        Method::POST,
        "/api/me/hunger",
        Some(&access),
        None,
        Some(json!({ "answer": "Yes" })),
    )
    .await;
    assert_eq!(st, StatusCode::OK);

    // Premium tester can access Vesta & Look
    let (st, _, body) = send(&app, Method::GET, "/api/me/vesta", Some(&access), None, None).await;
    assert_eq!(st, StatusCode::OK);
    assert!(body.contains("\"steps\""));

    let (st, _, body) = send(
        &app,
        Method::POST,
        "/api/me/vesta/typed",
        Some(&access),
        None,
        Some(json!({ "time": "Dinner", "text": "spicy tacos" })),
    )
    .await;
    assert_eq!(st, StatusCode::OK);
    assert!(body.contains("taco"));

    let (st, _, body) = send(
        &app,
        Method::PUT,
        "/api/me/look",
        Some(&access),
        None,
        Some(json!({ "look": "Ocean" })),
    )
    .await;
    assert_eq!(st, StatusCode::OK);
    assert!(body.contains("\"look\":\"Ocean\""));

    // GLP-1 mode lifecycle
    let (st, _, _) = send(
        &app,
        Method::PUT,
        "/api/me/glp",
        Some(&access),
        None,
        Some(json!({ "stage": "Starting" })),
    )
    .await;
    assert_eq!(st, StatusCode::OK);
    let (st, _, _) = send(
        &app,
        Method::PUT,
        "/api/me/glp/meals",
        Some(&access),
        None,
        Some(json!({ "hours": [8, 13, 18] })),
    )
    .await;
    assert_eq!(st, StatusCode::OK);
    let (st, _, _) = send(&app, Method::DELETE, "/api/me/glp", Some(&access), None, None).await;
    assert_eq!(st, StatusCode::OK);

    // Data export
    let (st, hdrs, body) = send(&app, Method::GET, "/api/me/export", Some(&access), None, None).await;
    assert_eq!(st, StatusCode::OK);
    assert!(hdrs
        .get(header::CONTENT_DISPOSITION)
        .unwrap()
        .to_str()
        .unwrap()
        .contains("salus-data-"));
    assert!(body.contains("vesta@example.com"));

    // Delete account -> subsequent /api/me returns 401
    let (st, _, _) = send(
        &app,
        Method::POST,
        "/api/me/delete",
        Some(&access),
        None,
        Some(json!({ "password": "correct horse battery" })),
    )
    .await;
    assert_eq!(st, StatusCode::NO_CONTENT);
    let (st, _, _) = send(&app, Method::GET, "/api/me", Some(&access), None, None).await;
    assert_eq!(st, StatusCode::UNAUTHORIZED);
}

#[tokio::test]
async fn web_push_crypto_and_vapid_work_end_to_end() {
    let mail = tempfile::tempdir().unwrap();
    let (_app, db, _tmp) = test_app(mail.path(), vec![]).await;
    let store = VapidKeyStore::new(db);
    let keys = store.get().await.unwrap();
    assert_eq!(B64_URL.decode(&keys.public).unwrap().len(), 65);
    assert_eq!(B64_URL.decode(&keys.private).unwrap().len(), 32);

    let auth = vapid_auth_header(&keys, "https://salus.example", "https://push.example/sub/123").unwrap();
    assert!(auth.starts_with("vapid t="));

    // Generate dummy subscriber P-256 keypair + 16-byte auth secret.
    use p256::elliptic_curve::sec1::ToEncodedPoint;
    let sub_secret = p256::SecretKey::random(&mut rand::rngs::OsRng);
    let sub_pub = B64_URL.encode(sub_secret.public_key().to_encoded_point(false).as_bytes());
    let sub_auth = B64_URL.encode([7u8; 16]);
    let enc = encrypt_aes128gcm(&sub_pub, &sub_auth, br#"{"title":"Hi","body":"Test"}"#).unwrap();
    assert!(enc.len() > 86);
}
