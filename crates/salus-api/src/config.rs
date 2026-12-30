//! Environment-based configuration matching the existing .NET server's env var names.

use std::env;

#[derive(Debug, Clone)]
pub struct AppConfig {
    pub connection_string: Option<String>,
    pub web_address: Option<String>,
    pub base_url: Option<String>,
    pub proxy_key: Option<String>,
    pub email_brevo_api_key: Option<String>,
    pub email_sender: Option<String>,
    pub email_pickup_dir: Option<String>,
    pub contact_forward_to: Option<String>,
    pub alerts_to: Option<String>,
    pub premium_testers: Vec<String>,
    pub auth_requests_per_minute: usize,
    pub contact_messages_per_hour: usize,
    pub push_subject: String,
    pub push_dispatch_enabled: bool,
    pub keep_awake_url: Option<String>,
    pub port: u16,
    pub static_dir: Option<String>,
}

impl AppConfig {
    pub fn from_env() -> Self {
        let get = |k: &str| {
            env::var(k)
                .ok()
                .map(|v| v.trim().to_string())
                .filter(|v| !v.is_empty())
        };
        let testers = get("Premium__Testers")
            .or_else(|| get("PREMIUM_TESTERS"))
            .map(|raw| {
                raw.split(',')
                    .map(|s| s.trim().to_lowercase())
                    .filter(|s| !s.is_empty())
                    .collect()
            })
            .unwrap_or_default();

        let port = get("PORT")
            .and_then(|v| v.parse::<u16>().ok())
            .unwrap_or(5077);

        let push_dispatch_enabled = get("Push__DispatchEnabled")
            .or_else(|| get("PUSH_DISPATCH_ENABLED"))
            .map(|v| !matches!(v.to_ascii_lowercase().as_str(), "false" | "0" | "no"))
            .unwrap_or(true);

        Self {
            connection_string: get("ConnectionStrings__Salus").or_else(|| get("DATABASE_URL")),
            web_address: get("App__WebAddress").or_else(|| get("APP_WEB_ADDRESS")),
            base_url: get("App__BaseUrl").or_else(|| get("APP_BASE_URL")),
            proxy_key: get("Proxy__Key").or_else(|| get("PROXY_KEY")),
            email_brevo_api_key: get("Email__BrevoApiKey").or_else(|| get("EMAIL_BREVO_API_KEY")),
            email_sender: get("Email__Sender").or_else(|| get("EMAIL_SENDER")),
            email_pickup_dir: get("Email__PickupDirectory").or_else(|| get("EMAIL_PICKUP_DIR")),
            contact_forward_to: get("Contact__ForwardTo").or_else(|| get("CONTACT_FORWARD_TO")),
            alerts_to: get("Alerts__To").or_else(|| get("ALERTS_TO")),
            premium_testers: testers,
            auth_requests_per_minute: get("Auth__RequestsPerMinute")
                .and_then(|v| v.parse().ok())
                .unwrap_or(10),
            contact_messages_per_hour: get("Contact__MessagesPerHour")
                .and_then(|v| v.parse().ok())
                .unwrap_or(3),
            push_subject: get("Push__Subject")
                .unwrap_or_else(|| "https://salus-tmburbeck.pages.dev".into()),
            push_dispatch_enabled,
            keep_awake_url: get("Push__KeepAwakeUrl").or_else(|| get("RENDER_EXTERNAL_URL")),
            port,
            static_dir: get("STATIC_DIR"),
        }
    }

    pub fn site(&self) -> String {
        self.web_address
            .as_deref()
            .or(self.base_url.as_deref())
            .unwrap_or("http://localhost:5077")
            .trim_end_matches('/')
            .to_string()
    }

    pub fn is_tester(&self, email: &str) -> bool {
        let lower = email.to_lowercase();
        self.premium_testers.iter().any(|t| t == &lower)
    }

    pub fn alert_recipient(&self) -> Option<&str> {
        self.alerts_to
            .as_deref()
            .or(self.contact_forward_to.as_deref())
    }
}
