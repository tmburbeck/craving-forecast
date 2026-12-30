use std::net::SocketAddr;
use std::sync::Arc;
use std::time::Duration;

use base64::engine::general_purpose::URL_SAFE_NO_PAD as B64_URL;
use base64::Engine;
use rand::RngCore;
use tracing_subscriber::EnvFilter;

use salus_api::alerts::{run_alert_sender, AlertLog};
use salus_api::config::AppConfig;
use salus_api::email::{BrevoEmailSender, EmailSender, FolderEmailSender, NotConfiguredEmailSender};
use salus_api::forecast_service::ForecastService;
use salus_api::push::{run_keep_awake, run_nudge_dispatcher, VapidKeyStore, WebPushSender};
use salus_api::rate_limit::FixedWindowLimiter;
use salus_api::routes::{build_router, AppState};
use salus_api::storage::Database;

const TOKEN_SECRET_KEY: &str = "salus.token_secret";

async fn load_or_create_secret(db: &Database) -> Vec<u8> {
    if let Ok(Some(raw)) = db.get_setting(TOKEN_SECRET_KEY).await {
        if let Ok(bytes) = B64_URL.decode(raw.trim()) {
            if bytes.len() >= 32 {
                return bytes;
            }
        }
    }
    let mut secret = vec![0u8; 32];
    rand::thread_rng().fill_bytes(&mut secret);
    let _ = db.set_setting(TOKEN_SECRET_KEY, &B64_URL.encode(&secret)).await;
    secret
}

#[tokio::main]
async fn main() {
    tracing_subscriber::fmt()
        .with_env_filter(EnvFilter::try_from_default_env().unwrap_or_else(|_| "info".into()))
        .init();

    let config = AppConfig::from_env();
    let db = Database::connect(config.connection_string.as_deref())
        .await
        .expect("failed to connect to database");

    let token_secret = Arc::new(load_or_create_secret(&db).await);
    let email: Arc<dyn EmailSender> = match (&config.email_brevo_api_key, &config.email_pickup_dir) {
        (Some(key), _) => Arc::new(BrevoEmailSender::new(
            key.clone(),
            config.email_sender.clone().unwrap_or_default(),
        )),
        (None, Some(dir)) => Arc::new(FolderEmailSender::new(dir)),
        (None, None) => Arc::new(NotConfiguredEmailSender),
    };
    let alerts = Arc::new(AlertLog::default());
    let vapid = Arc::new(VapidKeyStore::new(db.clone()));
    let push = Arc::new(WebPushSender::new(vapid.clone(), config.push_subject.clone()));
    let svc = Arc::new(ForecastService::new(config.clone()));

    let state = AppState {
        auth_limiter: Arc::new(FixedWindowLimiter::new(
            config.auth_requests_per_minute,
            Duration::from_secs(60),
        )),
        contact_limiter: Arc::new(FixedWindowLimiter::new(
            config.contact_messages_per_hour,
            Duration::from_secs(3600),
        )),
        config: config.clone(),
        db: db.clone(),
        svc: svc.clone(),
        email: email.clone(),
        alerts: alerts.clone(),
        vapid,
        push: push.clone(),
        token_secret,
    };

    tokio::spawn(run_nudge_dispatcher(
        db,
        svc,
        push,
        config.push_dispatch_enabled,
    ));
    tokio::spawn(run_keep_awake(config.keep_awake_url.clone()));
    tokio::spawn(run_alert_sender(
        alerts,
        email,
        config.alert_recipient().map(String::from),
    ));

    let app = build_router(state);
    let addr = SocketAddr::from(([0, 0, 0, 0], config.port));
    tracing::info!("Salus Rust API listening on http://{addr}");
    let listener = tokio::net::TcpListener::bind(addr)
        .await
        .expect("bind failed");
    axum::serve(
        listener,
        app.into_make_service_with_connect_info::<SocketAddr>(),
    )
    .with_graceful_shutdown(shutdown_signal())
    .await
    .expect("server error");
}

async fn shutdown_signal() {
    let ctrl_c = async {
        tokio::signal::ctrl_c()
            .await
            .expect("failed to install Ctrl+C handler");
    };
    #[cfg(unix)]
    let terminate = async {
        tokio::signal::unix::signal(tokio::signal::unix::SignalKind::terminate())
            .expect("failed to install signal handler")
            .recv()
            .await;
    };
    #[cfg(not(unix))]
    let terminate = std::future::pending::<()>();
    tokio::select! {
        _ = ctrl_c => {},
        _ = terminate => {},
    }
    tracing::info!("Shutting down cleanly.");
}
