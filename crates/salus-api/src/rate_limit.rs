//! Per-visitor fixed-window rate limiting with Cloudflare proxy key verification.

use std::collections::HashMap;
use std::net::IpAddr;
use std::sync::Mutex;
use std::time::{Duration, Instant};

use http::HeaderMap;
use subtle::ConstantTimeEq;

pub fn visitor_ip(headers: &HeaderMap, proxy_key: Option<&str>, remote: Option<IpAddr>) -> String {
    if let Some(expected) = proxy_key.filter(|k| !k.is_empty()) {
        if let Some(provided) = headers
            .get("X-Salus-Proxy-Key")
            .and_then(|v| v.to_str().ok())
        {
            if expected.as_bytes().ct_eq(provided.as_bytes()).into() {
                if let Some(ip_str) = headers
                    .get("X-Salus-Client-IP")
                    .and_then(|v| v.to_str().ok())
                {
                    if let Ok(ip) = ip_str.trim().parse::<IpAddr>() {
                        return ip.to_string();
                    }
                }
            }
        }
    }
    remote
        .map(|ip| ip.to_string())
        .unwrap_or_else(|| "unknown".into())
}

pub struct FixedWindowLimiter {
    limit: usize,
    window: Duration,
    buckets: Mutex<HashMap<String, (Instant, usize)>>,
}

impl FixedWindowLimiter {
    pub fn new(limit: usize, window: Duration) -> Self {
        Self {
            limit,
            window,
            buckets: Mutex::new(HashMap::new()),
        }
    }

    pub fn allow(&self, key: &str) -> bool {
        let now = Instant::now();
        let mut map = self.buckets.lock().unwrap();
        // Opportunistically purge expired buckets if map grows large.
        if map.len() > 2048 {
            map.retain(|_, (start, _)| now.duration_since(*start) < self.window);
        }
        let entry = map.entry(key.to_string()).or_insert((now, 0));
        if now.duration_since(entry.0) >= self.window {
            *entry = (now, 0);
        }
        if entry.1 >= self.limit {
            false
        } else {
            entry.1 += 1;
            true
        }
    }
}
