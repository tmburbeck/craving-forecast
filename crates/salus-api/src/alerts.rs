//! Privacy-preserving error alert aggregation (at most one email per hour).

use std::collections::HashMap;
use std::sync::{Arc, Mutex};
use std::time::{Duration, Instant};

use chrono::Utc;

use crate::email::{html_encode, EmailSender, OutgoingEmail};

const MOST_KINDS: usize = 20;

#[derive(Debug, Clone)]
pub struct AlertItem {
    pub where_from: String,
    pub what: String,
    pub times: usize,
}

#[derive(Default)]
pub struct AlertLog {
    inner: Mutex<(HashMap<(String, String), usize>, usize)>,
}

impl AlertLog {
    pub fn record(&self, where_from: &str, what: &str) {
        let mut guard = self.inner.lock().unwrap();
        let key = (where_from.to_string(), what.to_string());
        if let Some(count) = guard.0.get_mut(&key) {
            *count += 1;
        } else if guard.0.len() < MOST_KINDS {
            guard.0.insert(key, 1);
        } else {
            guard.1 += 1;
        }
    }

    pub fn take(&self) -> (Vec<AlertItem>, usize) {
        let mut guard = self.inner.lock().unwrap();
        let mut items: Vec<AlertItem> = guard
            .0
            .drain()
            .map(|((where_from, what), times)| AlertItem {
                where_from,
                what,
                times,
            })
            .collect();
        items.sort_by(|a, b| b.times.cmp(&a.times));
        let others = guard.1;
        guard.1 = 0;
        (items, others)
    }
}

pub async fn run_alert_sender(
    alerts: Arc<AlertLog>,
    email: Arc<dyn EmailSender>,
    recipient: Option<String>,
) {
    let Some(to) = recipient else {
        return;
    };
    let mut next_allowed = Instant::now();
    let mut ticker = tokio::time::interval(Duration::from_secs(60));
    ticker.tick().await;
    loop {
        ticker.tick().await;
        if Instant::now() < next_allowed {
            continue;
        }
        let (items, others) = alerts.take();
        if items.is_empty() {
            continue;
        }
        next_allowed = Instant::now() + Duration::from_secs(3600);
        let stamp = Utc::now().format("%Y-%m-%d %H:%M");
        let mut text = format!(
            "The Salus server ran into a problem. This is what it logged up to {stamp} UTC.\n"
        );
        for x in items {
            let count = if x.times == 1 {
                "Once".to_string()
            } else {
                format!("{} times", x.times)
            };
            text.push_str(&format!("\n{}\n  {count}, in {}\n", x.what, x.where_from));
        }
        if others > 0 {
            text.push_str(&format!("\nAnd {others} more of other kinds.\n"));
        }
        text.push_str("\nThe full details are in the server's log. Any more errors come together in one email, an hour from now at the earliest.\n");
        let html = format!(
            r#"<pre style="font-family:ui-monospace,Menlo,Consolas,monospace;font-size:13px;line-height:1.5;white-space:pre-wrap;color:#1E2A24">{}</pre>"#,
            html_encode(&text)
        );
        let outgoing = OutgoingEmail {
            to: to.clone(),
            subject: "Salus ran into a problem".into(),
            text,
            html,
            reply_to: None,
        };
        if let Err(e) = email.send(&outgoing).await {
            tracing::warn!("Couldn't send an error alert: {e}");
        }
    }
}
