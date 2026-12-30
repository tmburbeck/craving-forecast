//! Pure-Rust Web Push (RFC 8291 `aes128gcm` + RFC 8292 VAPID), nudge dispatcher, and keep-awake loop.

use std::collections::{HashMap, HashSet};
use std::sync::Arc;
use std::time::Duration as StdDuration;

use aes_gcm::aead::{Aead, KeyInit};
use aes_gcm::{Aes128Gcm, Nonce};
use base64::engine::general_purpose::URL_SAFE_NO_PAD as B64_URL;
use base64::Engine;
use chrono::{DateTime, Duration, Utc};
use hkdf::Hkdf;
use p256::ecdh::diffie_hellman;
use p256::ecdsa::signature::Signer;
use p256::ecdsa::{Signature, SigningKey};
use p256::elliptic_curve::sec1::ToEncodedPoint;
use p256::{PublicKey, SecretKey};
use rand::rngs::OsRng;
use rand::RngCore;
use serde::Serialize;
use sha2::Sha256;
use tokio::sync::Mutex;
use url::Url;
use uuid::Uuid;

use salus_core::checkout::Checkout;
use salus_core::glp1::MealReminders;
use salus_core::models::date_key;
use salus_core::nudges::NudgePlanner;
use salus_core::presentation::CheckoutText;

use crate::forecast_service::ForecastService;
use crate::storage::{Database, PushSubscriptionRow, UserState};

const PUBLIC_KEY_NAME: &str = "vapid.public";
const PRIVATE_KEY_NAME: &str = "vapid.private";
const CATCH_UP_MINS: i64 = 20;

#[derive(Debug, Clone, Serialize)]
pub struct PushMessage {
    pub title: String,
    pub body: String,
    pub url: String,
    pub tag: String,
}

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum PushResult {
    Sent,
    Gone,
    Failed,
}

#[derive(Clone)]
pub struct VapidKeys {
    pub public: String,
    pub private: String,
}

pub struct VapidKeyStore {
    db: Database,
    cache: Mutex<Option<VapidKeys>>,
}

impl VapidKeyStore {
    pub fn new(db: Database) -> Self {
        Self {
            db,
            cache: Mutex::new(None),
        }
    }

    pub async fn get(&self) -> Result<VapidKeys, sqlx::Error> {
        let mut guard = self.cache.lock().await;
        if let Some(k) = guard.as_ref() {
            return Ok(k.clone());
        }
        let pub_k = self.db.get_setting(PUBLIC_KEY_NAME).await?;
        let priv_k = self.db.get_setting(PRIVATE_KEY_NAME).await?;
        let keys = match (pub_k, priv_k) {
            (Some(p), Some(s)) if !p.is_empty() && !s.is_empty() => VapidKeys {
                public: p,
                private: s,
            },
            _ => {
                let secret = SecretKey::random(&mut OsRng);
                let public = secret.public_key();
                let point = public.to_encoded_point(false);
                let made = VapidKeys {
                    public: B64_URL.encode(point.as_bytes()),
                    private: B64_URL.encode(secret.to_bytes()),
                };
                self.db.set_setting(PUBLIC_KEY_NAME, &made.public).await?;
                self.db.set_setting(PRIVATE_KEY_NAME, &made.private).await?;
                made
            }
        };
        *guard = Some(keys.clone());
        Ok(keys)
    }
}

/// Encrypts a Web Push payload using RFC 8291 (`aes128gcm` content encoding).
pub fn encrypt_aes128gcm(
    ua_public_b64: &str,
    auth_secret_b64: &str,
    plaintext: &[u8],
) -> Result<Vec<u8>, String> {
    let ua_pub_bytes = B64_URL
        .decode(ua_public_b64.trim_end_matches('='))
        .map_err(|e| format!("invalid p256dh: {e}"))?;
    let auth_secret = B64_URL
        .decode(auth_secret_b64.trim_end_matches('='))
        .map_err(|e| format!("invalid auth: {e}"))?;
    let ua_pub = PublicKey::from_sec1_bytes(&ua_pub_bytes)
        .map_err(|e| format!("invalid peer P-256 key: {e}"))?;

    let as_secret = SecretKey::random(&mut OsRng);
    let as_pub_bytes = as_secret.public_key().to_encoded_point(false).as_bytes().to_vec();

    let shared = diffie_hellman(as_secret.to_nonzero_scalar(), ua_pub.as_affine());
    let shared_bytes = shared.raw_secret_bytes();

    // IKM = HKDF-Expand(HKDF-Extract(auth_secret, ecdh_secret), "WebPush: info\0" || ua_public || as_public, 32)
    let mut key_info = Vec::with_capacity(14 + ua_pub_bytes.len() + as_pub_bytes.len());
    key_info.extend_from_slice(b"WebPush: info\0");
    key_info.extend_from_slice(&ua_pub_bytes);
    key_info.extend_from_slice(&as_pub_bytes);

    let hk_ikm = Hkdf::<Sha256>::new(Some(&auth_secret), shared_bytes);
    let mut ikm = [0u8; 32];
    hk_ikm
        .expand(&key_info, &mut ikm)
        .map_err(|_| "hkdf ikm expand failed".to_string())?;

    let mut salt = [0u8; 16];
    OsRng.fill_bytes(&mut salt);

    let hk_prk = Hkdf::<Sha256>::new(Some(&salt), &ikm);
    let mut cek = [0u8; 16];
    hk_prk
        .expand(b"Content-Encoding: aes128gcm\0", &mut cek)
        .map_err(|_| "hkdf cek expand failed".to_string())?;
    let mut nonce_bytes = [0u8; 12];
    hk_prk
        .expand(b"Content-Encoding: nonce\0", &mut nonce_bytes)
        .map_err(|_| "hkdf nonce expand failed".to_string())?;

    // Plaintext with RFC 8291 single-record delimiter 0x02.
    let mut padded = Vec::with_capacity(plaintext.len() + 1);
    padded.extend_from_slice(plaintext);
    padded.push(0x02);

    let cipher = Aes128Gcm::new_from_slice(&cek).map_err(|_| "aes key init failed".to_string())?;
    let ciphertext = cipher
        .encrypt(Nonce::from_slice(&nonce_bytes), padded.as_slice())
        .map_err(|_| "aes-gcm encrypt failed".to_string())?;

    // Header: salt(16) || rs(4 BE = 4096) || idlen(1 = 65) || keyid(65) || ciphertext
    let mut body = Vec::with_capacity(16 + 4 + 1 + as_pub_bytes.len() + ciphertext.len());
    body.extend_from_slice(&salt);
    body.extend_from_slice(&4096u32.to_be_bytes());
    body.push(as_pub_bytes.len() as u8);
    body.extend_from_slice(&as_pub_bytes);
    body.extend_from_slice(&ciphertext);
    Ok(body)
}

/// Builds the RFC 8292 `Authorization: vapid t=..., k=...` header value.
pub fn vapid_auth_header(
    keys: &VapidKeys,
    subject: &str,
    endpoint: &str,
) -> Result<String, String> {
    let url = Url::parse(endpoint).map_err(|e| format!("invalid endpoint url: {e}"))?;
    let origin = url.origin().ascii_serialization();
    let exp = Utc::now().timestamp() + 12 * 3600;

    let header = B64_URL.encode(br#"{"typ":"JWT","alg":"ES256"}"#);
    let claims = serde_json::json!({
        "aud": origin,
        "exp": exp,
        "sub": subject,
    });
    let payload = B64_URL.encode(serde_json::to_vec(&claims).map_err(|e| e.to_string())?);
    let signing_input = format!("{header}.{payload}");

    let priv_bytes = B64_URL
        .decode(keys.private.trim_end_matches('='))
        .map_err(|e| format!("invalid vapid private key: {e}"))?;
    let signing_key = SigningKey::from_slice(&priv_bytes)
        .map_err(|e| format!("invalid vapid scalar: {e}"))?;
    let sig: Signature = signing_key.sign(signing_input.as_bytes());
    let sig_b64 = B64_URL.encode(sig.to_bytes());
    let jwt = format!("{signing_input}.{sig_b64}");
    Ok(format!("vapid t={jwt}, k={}", keys.public))
}

pub struct WebPushSender {
    client: reqwest::Client,
    keys: Arc<VapidKeyStore>,
    subject: String,
}

impl WebPushSender {
    pub fn new(keys: Arc<VapidKeyStore>, subject: String) -> Self {
        let client = reqwest::Client::builder()
            .timeout(StdDuration::from_secs(20))
            .build()
            .expect("reqwest client builds");
        Self {
            client,
            keys,
            subject,
        }
    }

    pub async fn send(&self, sub: &PushSubscriptionRow, message: &PushMessage) -> PushResult {
        let keys = match self.keys.get().await {
            Ok(k) => k,
            Err(e) => {
                tracing::warn!("Couldn't load VAPID keys: {e}");
                return PushResult::Failed;
            }
        };
        let payload = match serde_json::to_vec(message) {
            Ok(p) => p,
            Err(_) => return PushResult::Failed,
        };
        let body = match encrypt_aes128gcm(&sub.p256dh, &sub.auth, &payload) {
            Ok(b) => b,
            Err(e) => {
                tracing::warn!("Push encryption failed: {e}");
                return PushResult::Failed;
            }
        };
        let auth = match vapid_auth_header(&keys, &self.subject, &sub.endpoint) {
            Ok(a) => a,
            Err(e) => {
                tracing::warn!("VAPID signing failed: {e}");
                return PushResult::Failed;
            }
        };

        match self
            .client
            .post(&sub.endpoint)
            .header("Authorization", auth)
            .header("Content-Encoding", "aes128gcm")
            .header("Content-Type", "application/octet-stream")
            .header("TTL", "1800")
            .header("Urgency", "high")
            .body(body)
            .send()
            .await
        {
            Ok(resp) if resp.status().is_success() => PushResult::Sent,
            Ok(resp) if matches!(resp.status().as_u16(), 404 | 410) => PushResult::Gone,
            Ok(resp) => {
                tracing::warn!("Push answered {}", resp.status().as_u16());
                PushResult::Failed
            }
            Err(e) => {
                tracing::warn!("Push failed: {e}");
                PushResult::Failed
            }
        }
    }
}

#[derive(Clone, Copy)]
enum DueKind {
    Nudge,
    Checkout,
    Meal,
}

struct DueMessage {
    key: String,
    kind: DueKind,
    message: PushMessage,
}

fn due_for(svc: &ForecastService, u: &UserState) -> Vec<DueMessage> {
    let now = svc.now();
    let cutoff = now - Duration::minutes(CATCH_UP_MINS);
    let in_window = |at: chrono::DateTime<chrono::FixedOffset>| at <= now && at > cutoff;
    let today = svc.today(&u.profile);
    let key_of = |at: chrono::DateTime<chrono::FixedOffset>| at.with_timezone(&Utc).to_rfc3339();
    let mut out = Vec::new();
    let mut seen_nudges = HashSet::new();

    for offset in [-1i64, 0, 1] {
        let day = today + Duration::days(offset);
        let f = svc.forecast_for(u, day);
        for n in NudgePlanner::plan(&u.profile, &f, svc.quiet_hunger(u)) {
            let k = key_of(n.send_at);
            if in_window(n.send_at)
                && u.notifications.sends_heads_up(n.send_at)
                && !u.nudges_sent.contains(&k)
                && seen_nudges.insert(k.clone())
            {
                out.push(DueMessage {
                    key: k.clone(),
                    kind: DueKind::Nudge,
                    message: PushMessage {
                        title: n.title,
                        body: n.body,
                        url: "/today".into(),
                        tag: format!("nudge-{k}"),
                    },
                });
            }
        }
    }

    for offset in [-1i64, 0] {
        let day = today + Duration::days(offset);
        if u.checkouts.contains(&date_key(day)) {
            continue;
        }
        let at = Checkout::send_at(&u.profile, day);
        let k = key_of(at);
        if in_window(at)
            && u.notifications.sends_checkout(at)
            && !u.checkouts_sent.contains(&k)
        {
            out.push(DueMessage {
                key: k.clone(),
                kind: DueKind::Checkout,
                message: PushMessage {
                    title: CheckoutText::PUSH_TITLE.into(),
                    body: CheckoutText::PUSH_BODY.into(),
                    url: "/today".into(),
                    tag: format!("checkout-{k}"),
                },
            });
        }
    }

    let meal_hours = u
        .glp
        .as_ref()
        .map(|g| g.meal_hours.as_slice())
        .unwrap_or(&[]);
    for m in MealReminders::plan(&u.profile, meal_hours, today) {
        let k = key_of(m.send_at);
        if in_window(m.send_at) && !u.meals_sent.contains(&k) {
            out.push(DueMessage {
                key: k.clone(),
                kind: DueKind::Meal,
                message: PushMessage {
                    title: m.title.into(),
                    body: m.body.into(),
                    url: "/today".into(),
                    tag: format!("meal-{k}"),
                },
            });
        }
    }

    out
}

pub async fn run_nudge_dispatcher(
    db: Database,
    svc: Arc<ForecastService>,
    sender: Arc<WebPushSender>,
    enabled: bool,
) {
    if !enabled {
        return;
    }
    let mut cache: HashMap<Uuid, (DateTime<Utc>, UserState)> = HashMap::new();
    let mut ticker = tokio::time::interval(StdDuration::from_secs(60));
    loop {
        ticker.tick().await;
        if let Err(first_err) = dispatch_once(&db, &svc, &sender, &mut cache).await {
            tracing::warn!("Nudge dispatch hit a transient error, retrying once: {first_err}");
            tokio::time::sleep(StdDuration::from_secs(2)).await;
            if let Err(e) = dispatch_once(&db, &svc, &sender, &mut cache).await {
                tracing::error!("Nudge dispatch failed: {e}");
            }
        }
    }
}

async fn dispatch_once(
    db: &Database,
    svc: &ForecastService,
    sender: &WebPushSender,
    cache: &mut HashMap<Uuid, (DateTime<Utc>, UserState)>,
) -> Result<(), sqlx::Error> {
    let subs = db.list_push_subscriptions(None).await?;
    if subs.is_empty() {
        cache.clear();
        return Ok(());
    }
    let mut by_user: HashMap<Uuid, Vec<PushSubscriptionRow>> = HashMap::new();
    for s in subs {
        by_user.entry(s.user_id).or_default().push(s);
    }
    let people: Vec<Uuid> = by_user.keys().copied().collect();
    let stamps = db.state_stamps(&people).await?;
    cache.retain(|k, _| stamps.contains_key(k));

    let mut gone = Vec::new();
    let prune_cutoff = svc.now() - Duration::days(2);

    for (uid, devices) in by_user {
        let Some(&updated) = stamps.get(&uid) else {
            continue;
        };
        let needs_reload = cache
            .get(&uid)
            .is_none_or(|(known_ts, _)| *known_ts != updated);
        if needs_reload {
            if let Some(fresh) = db.get_state(uid).await? {
                cache.insert(uid, (updated, fresh));
            } else {
                continue;
            }
        }
        if due_for(svc, &cache[&uid].1).is_empty() {
            continue;
        }

        // Claim due notifications under the user's lock before sending.
        let claimed = db
            .update_state(uid, |u| {
                let due = due_for(svc, u);
                for d in &due {
                    match d.kind {
                        DueKind::Nudge => {
                            u.nudges_sent.insert(d.key.clone());
                        }
                        DueKind::Checkout => {
                            u.checkouts_sent.insert(d.key.clone());
                        }
                        DueKind::Meal => {
                            u.meals_sent.insert(d.key.clone());
                        }
                    }
                }
                let prune = |set: &mut HashSet<String>| {
                    set.retain(|k| {
                        DateTime::parse_from_rfc3339(k)
                            .map(|t| t >= prune_cutoff)
                            .unwrap_or(true)
                    });
                };
                prune(&mut u.nudges_sent);
                prune(&mut u.checkouts_sent);
                prune(&mut u.meals_sent);
                due
            })
            .await?
            .unwrap_or_default();

        for d in claimed {
            for device in &devices {
                if sender.send(device, &d.message).await == PushResult::Gone {
                    gone.push(device.id);
                }
            }
        }
    }

    if !gone.is_empty() {
        db.delete_push_by_ids(&gone).await?;
    }
    Ok(())
}

pub async fn run_keep_awake(url: Option<String>) {
    let Some(base) = url.filter(|u| !u.is_empty()) else {
        return;
    };
    let Ok(target) = Url::parse(&base).and_then(|u| u.join("/api/health")) else {
        return;
    };
    let client = reqwest::Client::builder()
        .timeout(StdDuration::from_secs(30))
        .build()
        .expect("reqwest client builds");
    let mut ticker = tokio::time::interval(StdDuration::from_secs(600));
    ticker.tick().await;
    loop {
        ticker.tick().await;
        if let Err(e) = client.get(target.clone()).send().await {
            tracing::warn!("Keep-awake visit failed: {e}");
        }
    }
}
