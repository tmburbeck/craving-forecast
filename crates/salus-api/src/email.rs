//! Email sending via Brevo HTTP API, pickup directory (for E2E tests), or disabled no-op.

use std::path::PathBuf;
use std::sync::Mutex;
use std::time::{Duration, Instant};

use async_trait::async_trait;
use chrono::{DateTime, FixedOffset, Utc};
use serde::{Deserialize, Serialize};
use uuid::Uuid;

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct OutgoingEmail {
    pub to: String,
    pub subject: String,
    pub text: String,
    pub html: String,
    #[serde(skip_serializing_if = "Option::is_none")]
    pub reply_to: Option<String>,
}

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum EmailState {
    Ok,
    Off,
    KeyRefused,
    AccountOff,
    SenderUnverified,
    Unknown,
}

impl EmailState {
    pub fn cant_send(self) -> bool {
        matches!(
            self,
            EmailState::Off | EmailState::KeyRefused | EmailState::AccountOff
        )
    }
}

#[async_trait]
pub trait EmailSender: Send + Sync {
    async fn send(&self, email: &OutgoingEmail) -> Result<(), String>;
    async fn check(&self) -> EmailState {
        EmailState::Ok
    }
}

pub struct NotConfiguredEmailSender;

#[async_trait]
impl EmailSender for NotConfiguredEmailSender {
    async fn send(&self, email: &OutgoingEmail) -> Result<(), String> {
        tracing::warn!(
            "Email isn't set up (Email__BrevoApiKey), so \"{}\" wasn't sent.",
            email.subject
        );
        Ok(())
    }

    async fn check(&self) -> EmailState {
        EmailState::Off
    }
}

pub struct FolderEmailSender {
    folder: PathBuf,
}

impl FolderEmailSender {
    pub fn new(folder: impl Into<PathBuf>) -> Self {
        Self {
            folder: folder.into(),
        }
    }
}

#[async_trait]
impl EmailSender for FolderEmailSender {
    async fn send(&self, email: &OutgoingEmail) -> Result<(), String> {
        tokio::fs::create_dir_all(&self.folder)
            .await
            .map_err(|e| e.to_string())?;
        let name = format!(
            "{}-{}.json",
            Utc::now().format("%Y%m%d%H%M%S%3f"),
            Uuid::new_v4().simple()
        );
        let path = self.folder.join(name);
        let body = serde_json::to_string(email).map_err(|e| e.to_string())?;
        tokio::fs::write(path, body)
            .await
            .map_err(|e| e.to_string())
    }
}

pub struct BrevoEmailSender {
    client: reqwest::Client,
    key: String,
    sender: String,
    cache: Mutex<Option<(EmailState, Instant)>>,
}

impl BrevoEmailSender {
    pub fn new(key: String, sender: String) -> Self {
        let client = reqwest::Client::builder()
            .timeout(Duration::from_secs(20))
            .build()
            .expect("reqwest client builds");
        Self {
            client,
            key,
            sender,
            cache: Mutex::new(None),
        }
    }

    async fn get_json(&self, path: &str) -> Result<Option<serde_json::Value>, String> {
        let resp = self
            .client
            .get(format!("https://api.brevo.com/v3/{path}"))
            .header("api-key", &self.key)
            .timeout(Duration::from_secs(8))
            .send()
            .await
            .map_err(|e| e.to_string())?;
        let status = resp.status();
        let body = resp.text().await.map_err(|e| e.to_string())?;
        if status.as_u16() == 401 || status.as_u16() == 403 {
            tracing::warn!("Brevo refused the key in Email__BrevoApiKey: {body}");
            return Ok(None);
        }
        if !status.is_success() {
            return Err(format!("Brevo answered {}: {body}", status.as_u16()));
        }
        serde_json::from_str(&body)
            .map(Some)
            .map_err(|e| e.to_string())
    }

    async fn lists(&self, path: &str, list: &str, name: &str, value: &str, mark: &str) -> Result<bool, String> {
        let Some(doc) = self.get_json(path).await? else {
            return Ok(false);
        };
        let Some(items) = doc.get(list).and_then(|v| v.as_array()) else {
            return Ok(false);
        };
        Ok(items.iter().any(|x| {
            x.get(name)
                .and_then(|v| v.as_str())
                .is_some_and(|s| s.eq_ignore_ascii_case(value))
                && x.get(mark).and_then(|v| v.as_bool()) == Some(true)
        }))
    }

    async fn ask_brevo(&self) -> Result<EmailState, String> {
        let Some(account) = self.get_json("account").await? else {
            return Ok(EmailState::KeyRefused);
        };
        if account
            .get("relay")
            .and_then(|r| r.get("enabled"))
            .and_then(|e| e.as_bool())
            == Some(false)
        {
            tracing::warn!("Brevo hasn't turned on sending for this account (Transactional emails).");
            return Ok(EmailState::AccountOff);
        }
        let domain = self.sender.split('@').nth(1).unwrap_or("");
        if self.lists("senders", "senders", "email", &self.sender, "active").await?
            || self
                .lists("senders/domains", "domains", "domain_name", domain, "authenticated")
                .await?
        {
            return Ok(EmailState::Ok);
        }
        tracing::warn!("The address in Email__Sender isn't a verified sender in Brevo.");
        Ok(EmailState::SenderUnverified)
    }
}

#[async_trait]
impl EmailSender for BrevoEmailSender {
    async fn check(&self) -> EmailState {
        if self.key.is_empty() || self.sender.is_empty() {
            return EmailState::Off;
        }
        if let Some((state, until)) = *self.cache.lock().unwrap() {
            if Instant::now() < until {
                return state;
            }
        }
        let state = match self.ask_brevo().await {
            Ok(s) => s,
            Err(e) => {
                tracing::warn!("Couldn't ask Brevo whether email works: {e}");
                EmailState::Unknown
            }
        };
        let ttl = if state == EmailState::Ok {
            Duration::from_secs(600)
        } else {
            Duration::from_secs(60)
        };
        *self.cache.lock().unwrap() = Some((state, Instant::now() + ttl));
        state
    }

    async fn send(&self, email: &OutgoingEmail) -> Result<(), String> {
        if self.sender.is_empty() {
            return Err("Email__Sender must be set with Email__BrevoApiKey.".into());
        }
        let mut body = serde_json::json!({
            "sender": { "name": "Salus", "email": self.sender },
            "to": [{ "email": email.to }],
            "subject": email.subject,
            "textContent": email.text,
            "htmlContent": email.html,
        });
        if let Some(reply_to) = &email.reply_to {
            body["replyTo"] = serde_json::json!({ "email": reply_to });
        }
        let resp = self
            .client
            .post("https://api.brevo.com/v3/smtp/email")
            .header("api-key", &self.key)
            .json(&body)
            .send()
            .await
            .map_err(|e| e.to_string())?;
        if !resp.status().is_success() {
            let status = resp.status().as_u16();
            let text = resp.text().await.unwrap_or_default();
            return Err(format!("Brevo answered {status}: {text}"));
        }
        Ok(())
    }
}

pub fn html_encode(input: &str) -> String {
    input
        .replace('&', "&amp;")
        .replace('<', "&lt;")
        .replace('>', "&gt;")
        .replace('"', "&quot;")
        .replace('\'', "&#39;")
}

pub struct Emails;

impl Emails {
    pub fn contact_message(
        to: &str,
        from: &str,
        message: &str,
        at: DateTime<FixedOffset>,
    ) -> OutgoingEmail {
        let html_msg = html_encode(message).replace('\n', "<br>");
        let html_from = html_encode(from);
        let stamp = at.with_timezone(&Utc).format("%Y-%m-%d %H:%M");
        OutgoingEmail {
            to: to.to_string(),
            subject: format!("Salus contact form: message from {from}"),
            text: format!(
                "{from} wrote through the Salus contact form on {stamp} UTC:\n\n{message}\n\nReply to this email to answer them."
            ),
            html: format!(
                r#"<div style="font-family:system-ui,-apple-system,'Segoe UI',sans-serif;color:#1E2A24;line-height:1.5">
  <p style="margin:0 0 12px"><b>{html_from}</b> wrote through the Salus contact form on {stamp} UTC:</p>
  <blockquote style="margin:0 0 12px;padding:12px 16px;background:#F4EDE2;border-radius:12px">{html_msg}</blockquote>
  <p style="margin:0;color:#5E5448;font-size:13px">Reply to this email to answer them.</p>
</div>"#
            ),
            reply_to: Some(from.to_string()),
        }
    }

    pub fn password_reset(to: &str, link: &str) -> OutgoingEmail {
        let safe = html_encode(link);
        OutgoingEmail {
            to: to.to_string(),
            subject: "Reset your Salus password".into(),
            text: format!(
                "Someone, hopefully you, asked to reset the password for your Salus account.\n\nChoose a new password here. The link works once, for the next hour:\n{link}\n\nIf you didn't ask for this, you can ignore this email. Your password stays the same.\n\nSalus"
            ),
            html: format!(
                r#"<div style="font-family:system-ui,-apple-system,'Segoe UI',sans-serif;background:#F4EDE2;padding:32px 16px">
  <div style="max-width:480px;margin:0 auto;background:#FFFCF7;border-radius:20px;padding:28px;color:#1E2A24">
    <p style="margin:0 0 4px;font-size:20px;font-weight:800">Salus</p>
    <h1 style="margin:0 0 12px;font-size:22px">Reset your password</h1>
    <p style="margin:0 0 20px;line-height:1.5;color:#4A4238">Someone, hopefully you, asked to reset the password for your Salus account. The button works once, for the next hour.</p>
    <a href="{safe}" style="display:inline-block;background:#3F6B4E;color:#fff;text-decoration:none;font-weight:700;padding:14px 22px;border-radius:14px">Choose a new password</a>
    <p style="margin:20px 0 0;font-size:13px;line-height:1.5;color:#5E5448">If you didn't ask for this, you can ignore this email. Your password stays the same.</p>
  </div>
</div>"#
            ),
            reply_to: None,
        }
    }
}
