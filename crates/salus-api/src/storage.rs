//! Database persistence layer supporting both Postgres (`salus` schema on Supabase) and SQLite (dev/tests).
//!
//! Uses the exact table and column names created by EF Core (`AspNetUsers`, `States`, `PushSubscriptions`,
//! `Settings`) so existing live Supabase accounts load seamlessly without migration conflicts.

use std::collections::{HashMap, HashSet};
use std::path::Path;
use std::str::FromStr;
use std::sync::{Arc, Mutex};
use std::time::Duration;

use chrono::{DateTime, FixedOffset, NaiveDate, Utc};
use serde::{Deserialize, Serialize};
use sqlx::postgres::{PgConnectOptions, PgPoolOptions};
use sqlx::sqlite::{SqliteConnectOptions, SqlitePoolOptions};
use sqlx::{PgPool, Row, SqlitePool};
use tokio::sync::Mutex as AsyncMutex;
use uuid::Uuid;

use salus_core::glp1::GlpMode;
use salus_core::loop_state::{
    AnswerConsent, CravingLoop, Cues, FullnessAnswer, HungerAnswer, NightAnswer,
};
use salus_core::models::{
    date_key, CheckIn, DailyContext, Moved, OnboardingProfile, RuleStats,
};
use salus_core::nudges::NotificationChoices;
use salus_core::weekly::Experiment;
use salus_core::SalusLook;

#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct PremiumAccess {
    pub source: String,
    #[serde(default)]
    pub until: Option<DateTime<FixedOffset>>,
}

/// Everything the forecasting engine keeps for one user.
/// Field names and defaults match `SavedAccountTests` JSON snapshots verbatim.
#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct UserState {
    pub id: Uuid,
    pub profile: OnboardingProfile,
    #[serde(default)]
    pub check_ins: Vec<CheckIn>,
    #[serde(default)]
    pub contexts: HashMap<String, DailyContext>,
    #[serde(default)]
    pub rule_stats: HashMap<String, RuleStats>,
    #[serde(default)]
    pub feedback_given: HashSet<String>,
    #[serde(default)]
    pub nudges_sent: HashSet<String>,
    #[serde(default)]
    pub checkouts: HashSet<String>,
    #[serde(default)]
    pub checkouts_sent: HashSet<String>,
    #[serde(default)]
    pub consent: Option<AnswerConsent>,
    #[serde(default)]
    pub hunger: Vec<HungerAnswer>,
    #[serde(default)]
    pub loops: Vec<CravingLoop>,
    #[serde(default)]
    pub fullness: Vec<FullnessAnswer>,
    #[serde(default)]
    pub nights: HashMap<String, NightAnswer>,
    #[serde(default)]
    pub experiments: Vec<Experiment>,
    #[serde(default)]
    pub glp: Option<GlpMode>,
    #[serde(default)]
    pub meals_sent: HashSet<String>,
    #[serde(default)]
    pub premium: Option<PremiumAccess>,
    #[serde(default)]
    pub look: SalusLook,
    #[serde(default)]
    pub notifications: NotificationChoices,
    #[serde(default)]
    pub hours_changed_at: Option<DateTime<FixedOffset>>,
}

impl UserState {
    pub fn new(id: Uuid, profile: OnboardingProfile) -> Self {
        Self {
            id,
            profile,
            check_ins: Vec::new(),
            contexts: HashMap::new(),
            rule_stats: HashMap::new(),
            feedback_given: HashSet::new(),
            nudges_sent: HashSet::new(),
            checkouts: HashSet::new(),
            checkouts_sent: HashSet::new(),
            consent: None,
            hunger: Vec::new(),
            loops: Vec::new(),
            fullness: Vec::new(),
            nights: HashMap::new(),
            experiments: Vec::new(),
            glp: None,
            meals_sent: HashSet::new(),
            premium: None,
            look: SalusLook::Garden,
            notifications: NotificationChoices::default(),
            hours_changed_at: None,
        }
    }

    pub fn change_profile(&mut self, next: OnboardingProfile, at: DateTime<FixedOffset>) {
        if next.time_zone_id != self.profile.time_zone_id {
            self.check_ins = Moved::freeze(&self.check_ins, self.profile.time_zone());
        }
        if (next.wake_hour, next.bed_hour) != (self.profile.wake_hour, self.profile.bed_hour) {
            self.hours_changed_at = Some(at);
        }
        let moved = Moved::rules(&self.profile, &next);
        self.rule_stats.retain(|k, _| !moved.contains(k));
        if let Some(glp) = &self.glp {
            self.glp = Some(glp.forget(&moved));
        }
        self.profile = next;
    }

    pub fn set_consent(&mut self, keep: bool, at: DateTime<FixedOffset>) {
        self.consent = Some(AnswerConsent {
            keep,
            at,
            covers: AnswerConsent::LATEST,
        });
        if keep {
            return;
        }
        self.hunger.clear();
        self.loops.clear();
        self.fullness.clear();
        self.nights.clear();
        self.experiments.clear();
        for c in &mut self.check_ins {
            c.mood = None;
            if let Some(cues) = &mut c.cues {
                cues.retain(|x| !Cues::needs_permission(*x));
            }
        }
    }

    pub fn context_for(&self, date: NaiveDate) -> Option<&DailyContext> {
        self.contexts.get(&date_key(date))
    }

    pub fn consent_now(&self) -> Option<bool> {
        self.consent.as_ref().and_then(|c| c.now())
    }
}

#[derive(Debug, Clone)]
pub struct UserRow {
    pub id: Uuid,
    pub email: String,
    pub password_hash: String,
    pub security_stamp: String,
    pub email_confirmed: bool,
    pub lockout_end: Option<DateTime<Utc>>,
    pub access_failed_count: i32,
}

#[derive(Debug, Clone)]
pub struct PushSubscriptionRow {
    pub id: i32,
    pub user_id: Uuid,
    pub endpoint: String,
    pub p256dh: String,
    pub auth: String,
    pub created_utc: DateTime<Utc>,
}

#[derive(Clone)]
pub enum DbPool {
    Postgres(PgPool),
    Sqlite(SqlitePool),
}

#[derive(Clone)]
pub struct Database {
    pub pool: DbPool,
    locks: Arc<Mutex<HashMap<Uuid, Arc<AsyncMutex<()>>>>>,
}

fn parse_sqlite_path(raw: &str) -> String {
    if let Some(rest) = raw
        .strip_prefix("Data Source=")
        .or_else(|| raw.strip_prefix("data source="))
    {
        rest.split(';').next().unwrap_or("salus.db").trim().into()
    } else if let Some(rest) = raw.strip_prefix("sqlite://") {
        rest.split('?').next().unwrap_or("salus.db").trim().into()
    } else {
        raw.trim().into()
    }
}

fn parse_flexible_utc(s: &str) -> DateTime<Utc> {
    if let Ok(dt) = DateTime::parse_from_rfc3339(s) {
        return dt.with_timezone(&Utc);
    }
    if let Ok(naive) = chrono::NaiveDateTime::parse_from_str(s, "%Y-%m-%d %H:%M:%S%.f") {
        return DateTime::<Utc>::from_naive_utc_and_offset(naive, Utc);
    }
    if let Ok(naive) = chrono::NaiveDateTime::parse_from_str(s, "%Y-%m-%d %H:%M:%S") {
        return DateTime::<Utc>::from_naive_utc_and_offset(naive, Utc);
    }
    Utc::now()
}

fn parse_optional_utc(s: Option<String>) -> Option<DateTime<Utc>> {
    s.filter(|v| !v.is_empty()).map(|v| parse_flexible_utc(&v))
}

impl Database {
    pub async fn connect(connection_string: Option<&str>) -> Result<Self, sqlx::Error> {
        let conn = connection_string.unwrap_or("Data Source=salus.db");
        let is_pg = conn.starts_with("postgresql://") || conn.starts_with("postgres://");
        let pool = if is_pg {
            let opts = PgConnectOptions::from_str(conn.trim())?
                // Keep prepared-statement caching disabled so Supabase's Supavisor/PgBouncer
                // transaction pooler never trips on stale server-side statements.
                .statement_cache_capacity(0);
            let pg = PgPoolOptions::new()
                .max_connections(6)
                .acquire_timeout(Duration::from_secs(15))
                .idle_timeout(Duration::from_secs(120))
                .max_lifetime(Duration::from_secs(900))
                .test_before_acquire(true)
                .connect_with(opts)
                .await?;
            DbPool::Postgres(pg)
        } else {
            let path = parse_sqlite_path(conn);
            if path != ":memory:" {
                if let Some(parent) = Path::new(&path).parent() {
                    if !parent.as_os_str().is_empty() {
                        let _ = std::fs::create_dir_all(parent);
                    }
                }
            }
            let opts = SqliteConnectOptions::new()
                .filename(&path)
                .create_if_missing(true)
                .foreign_keys(true);
            let sq = SqlitePoolOptions::new()
                .max_connections(4)
                .connect_with(opts)
                .await?;
            DbPool::Sqlite(sq)
        };
        let db = Self {
            pool,
            locks: Arc::new(Mutex::new(HashMap::new())),
        };
        db.ensure_schema().await?;
        Ok(db)
    }

    pub async fn ensure_schema(&self) -> Result<(), sqlx::Error> {
        match &self.pool {
            DbPool::Postgres(pg) => {
                sqlx::query("CREATE SCHEMA IF NOT EXISTS salus")
                    .execute(pg)
                    .await?;
                sqlx::query(
                    r#"
                    CREATE TABLE IF NOT EXISTS salus."AspNetUsers" (
                        "Id" uuid NOT NULL PRIMARY KEY,
                        "UserName" character varying(256),
                        "NormalizedUserName" character varying(256),
                        "Email" character varying(256),
                        "NormalizedEmail" character varying(256),
                        "EmailConfirmed" boolean NOT NULL DEFAULT false,
                        "PasswordHash" text,
                        "SecurityStamp" text,
                        "ConcurrencyStamp" text,
                        "PhoneNumber" text,
                        "PhoneNumberConfirmed" boolean NOT NULL DEFAULT false,
                        "TwoFactorEnabled" boolean NOT NULL DEFAULT false,
                        "LockoutEnd" timestamp with time zone,
                        "LockoutEnabled" boolean NOT NULL DEFAULT true,
                        "AccessFailedCount" integer NOT NULL DEFAULT 0
                    )
                    "#,
                )
                .execute(pg)
                .await?;
                sqlx::query(
                    r#"CREATE UNIQUE INDEX IF NOT EXISTS "UserNameIndex" ON salus."AspNetUsers" ("NormalizedUserName")"#,
                )
                .execute(pg)
                .await?;
                sqlx::query(
                    r#"CREATE INDEX IF NOT EXISTS "EmailIndex" ON salus."AspNetUsers" ("NormalizedEmail")"#,
                )
                .execute(pg)
                .await?;
                sqlx::query(
                    r#"
                    CREATE TABLE IF NOT EXISTS salus."States" (
                        "UserId" uuid NOT NULL PRIMARY KEY REFERENCES salus."AspNetUsers"("Id") ON DELETE CASCADE,
                        "Json" text NOT NULL,
                        "UpdatedUtc" timestamp with time zone NOT NULL
                    )
                    "#,
                )
                .execute(pg)
                .await?;
                sqlx::query(
                    r#"
                    CREATE TABLE IF NOT EXISTS salus."PushSubscriptions" (
                        "Id" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY,
                        "UserId" uuid NOT NULL REFERENCES salus."AspNetUsers"("Id") ON DELETE CASCADE,
                        "Endpoint" text NOT NULL,
                        "P256dh" text NOT NULL,
                        "Auth" text NOT NULL,
                        "CreatedUtc" timestamp with time zone NOT NULL
                    )
                    "#,
                )
                .execute(pg)
                .await?;
                sqlx::query(
                    r#"CREATE UNIQUE INDEX IF NOT EXISTS "IX_PushSubscriptions_Endpoint" ON salus."PushSubscriptions" ("Endpoint")"#,
                )
                .execute(pg)
                .await?;
                sqlx::query(
                    r#"
                    CREATE TABLE IF NOT EXISTS salus."Settings" (
                        "Key" text NOT NULL PRIMARY KEY,
                        "Value" text NOT NULL
                    )
                    "#,
                )
                .execute(pg)
                .await?;
            }
            DbPool::Sqlite(sq) => {
                sqlx::query(
                    r#"
                    CREATE TABLE IF NOT EXISTS "AspNetUsers" (
                        "Id" TEXT NOT NULL PRIMARY KEY,
                        "UserName" TEXT,
                        "NormalizedUserName" TEXT,
                        "Email" TEXT,
                        "NormalizedEmail" TEXT,
                        "EmailConfirmed" INTEGER NOT NULL DEFAULT 0,
                        "PasswordHash" TEXT,
                        "SecurityStamp" TEXT,
                        "ConcurrencyStamp" TEXT,
                        "PhoneNumber" TEXT,
                        "PhoneNumberConfirmed" INTEGER NOT NULL DEFAULT 0,
                        "TwoFactorEnabled" INTEGER NOT NULL DEFAULT 0,
                        "LockoutEnd" TEXT,
                        "LockoutEnabled" INTEGER NOT NULL DEFAULT 1,
                        "AccessFailedCount" INTEGER NOT NULL DEFAULT 0
                    )
                    "#,
                )
                .execute(sq)
                .await?;
                sqlx::query(
                    r#"CREATE UNIQUE INDEX IF NOT EXISTS "UserNameIndex" ON "AspNetUsers" ("NormalizedUserName")"#,
                )
                .execute(sq)
                .await?;
                sqlx::query(
                    r#"CREATE INDEX IF NOT EXISTS "EmailIndex" ON "AspNetUsers" ("NormalizedEmail")"#,
                )
                .execute(sq)
                .await?;
                sqlx::query(
                    r#"
                    CREATE TABLE IF NOT EXISTS "States" (
                        "UserId" TEXT NOT NULL PRIMARY KEY REFERENCES "AspNetUsers"("Id") ON DELETE CASCADE,
                        "Json" TEXT NOT NULL,
                        "UpdatedUtc" TEXT NOT NULL
                    )
                    "#,
                )
                .execute(sq)
                .await?;
                sqlx::query(
                    r#"
                    CREATE TABLE IF NOT EXISTS "PushSubscriptions" (
                        "Id" INTEGER PRIMARY KEY AUTOINCREMENT,
                        "UserId" TEXT NOT NULL REFERENCES "AspNetUsers"("Id") ON DELETE CASCADE,
                        "Endpoint" TEXT NOT NULL,
                        "P256dh" TEXT NOT NULL,
                        "Auth" TEXT NOT NULL,
                        "CreatedUtc" TEXT NOT NULL
                    )
                    "#,
                )
                .execute(sq)
                .await?;
                sqlx::query(
                    r#"CREATE UNIQUE INDEX IF NOT EXISTS "IX_PushSubscriptions_Endpoint" ON "PushSubscriptions" ("Endpoint")"#,
                )
                .execute(sq)
                .await?;
                sqlx::query(
                    r#"
                    CREATE TABLE IF NOT EXISTS "Settings" (
                        "Key" TEXT NOT NULL PRIMARY KEY,
                        "Value" TEXT NOT NULL
                    )
                    "#,
                )
                .execute(sq)
                .await?;
            }
        }
        Ok(())
    }

    pub async fn ping(&self) -> bool {
        match &self.pool {
            DbPool::Postgres(pg) => sqlx::query("SELECT 1").execute(pg).await.is_ok(),
            DbPool::Sqlite(sq) => sqlx::query("SELECT 1").execute(sq).await.is_ok(),
        }
    }

    fn lock_for(&self, id: Uuid) -> Arc<AsyncMutex<()>> {
        self.locks
            .lock()
            .unwrap()
            .entry(id)
            .or_insert_with(|| Arc::new(AsyncMutex::new(())))
            .clone()
    }

    // ---------- Settings ----------

    pub async fn get_setting(&self, key: &str) -> Result<Option<String>, sqlx::Error> {
        match &self.pool {
            DbPool::Postgres(pg) => {
                sqlx::query_scalar(r#"SELECT "Value" FROM salus."Settings" WHERE "Key" = $1"#)
                    .bind(key)
                    .fetch_optional(pg)
                    .await
            }
            DbPool::Sqlite(sq) => {
                sqlx::query_scalar(r#"SELECT "Value" FROM "Settings" WHERE "Key" = ?"#)
                    .bind(key)
                    .fetch_optional(sq)
                    .await
            }
        }
    }

    pub async fn set_setting(&self, key: &str, value: &str) -> Result<(), sqlx::Error> {
        match &self.pool {
            DbPool::Postgres(pg) => {
                sqlx::query(
                    r#"INSERT INTO salus."Settings" ("Key", "Value") VALUES ($1, $2)
                       ON CONFLICT ("Key") DO UPDATE SET "Value" = EXCLUDED."Value""#,
                )
                .bind(key)
                .bind(value)
                .execute(pg)
                .await?;
            }
            DbPool::Sqlite(sq) => {
                sqlx::query(
                    r#"INSERT INTO "Settings" ("Key", "Value") VALUES (?, ?)
                       ON CONFLICT ("Key") DO UPDATE SET "Value" = excluded."Value""#,
                )
                .bind(key)
                .bind(value)
                .execute(sq)
                .await?;
            }
        }
        Ok(())
    }

    // ---------- Users ----------

    pub async fn find_user_by_email(&self, email: &str) -> Result<Option<UserRow>, sqlx::Error> {
        let norm = email.trim().to_uppercase();
        match &self.pool {
            DbPool::Postgres(pg) => {
                let row = sqlx::query(
                    r#"SELECT "Id", "Email", "PasswordHash", "SecurityStamp", "EmailConfirmed", "LockoutEnd", "AccessFailedCount"
                       FROM salus."AspNetUsers" WHERE "NormalizedEmail" = $1"#,
                )
                .bind(&norm)
                .fetch_optional(pg)
                .await?;
                Ok(row.map(|r| UserRow {
                    id: r.get("Id"),
                    email: r.get::<Option<String>, _>("Email").unwrap_or_default(),
                    password_hash: r
                        .get::<Option<String>, _>("PasswordHash")
                        .unwrap_or_default(),
                    security_stamp: r
                        .get::<Option<String>, _>("SecurityStamp")
                        .unwrap_or_default(),
                    email_confirmed: r.get("EmailConfirmed"),
                    lockout_end: r.get("LockoutEnd"),
                    access_failed_count: r.get("AccessFailedCount"),
                }))
            }
            DbPool::Sqlite(sq) => {
                let row = sqlx::query(
                    r#"SELECT "Id", "Email", "PasswordHash", "SecurityStamp", "EmailConfirmed", "LockoutEnd", "AccessFailedCount"
                       FROM "AspNetUsers" WHERE "NormalizedEmail" = ?"#,
                )
                .bind(&norm)
                .fetch_optional(sq)
                .await?;
                Ok(row.and_then(|r| {
                    let id_str: String = r.get("Id");
                    let id = Uuid::parse_str(&id_str).ok()?;
                    Some(UserRow {
                        id,
                        email: r.get::<Option<String>, _>("Email").unwrap_or_default(),
                        password_hash: r
                            .get::<Option<String>, _>("PasswordHash")
                            .unwrap_or_default(),
                        security_stamp: r
                            .get::<Option<String>, _>("SecurityStamp")
                            .unwrap_or_default(),
                        email_confirmed: r.get::<i32, _>("EmailConfirmed") != 0,
                        lockout_end: parse_optional_utc(r.get("LockoutEnd")),
                        access_failed_count: r.get("AccessFailedCount"),
                    })
                }))
            }
        }
    }

    pub async fn find_user_by_id(&self, id: Uuid) -> Result<Option<UserRow>, sqlx::Error> {
        match &self.pool {
            DbPool::Postgres(pg) => {
                let row = sqlx::query(
                    r#"SELECT "Id", "Email", "PasswordHash", "SecurityStamp", "EmailConfirmed", "LockoutEnd", "AccessFailedCount"
                       FROM salus."AspNetUsers" WHERE "Id" = $1"#,
                )
                .bind(id)
                .fetch_optional(pg)
                .await?;
                Ok(row.map(|r| UserRow {
                    id: r.get("Id"),
                    email: r.get::<Option<String>, _>("Email").unwrap_or_default(),
                    password_hash: r
                        .get::<Option<String>, _>("PasswordHash")
                        .unwrap_or_default(),
                    security_stamp: r
                        .get::<Option<String>, _>("SecurityStamp")
                        .unwrap_or_default(),
                    email_confirmed: r.get("EmailConfirmed"),
                    lockout_end: r.get("LockoutEnd"),
                    access_failed_count: r.get("AccessFailedCount"),
                }))
            }
            DbPool::Sqlite(sq) => {
                let row = sqlx::query(
                    r#"SELECT "Id", "Email", "PasswordHash", "SecurityStamp", "EmailConfirmed", "LockoutEnd", "AccessFailedCount"
                       FROM "AspNetUsers" WHERE LOWER("Id") = LOWER(?)"#,
                )
                .bind(id.to_string())
                .fetch_optional(sq)
                .await?;
                Ok(row.and_then(|r| {
                    let id_str: String = r.get("Id");
                    let uid = Uuid::parse_str(&id_str).ok()?;
                    Some(UserRow {
                        id: uid,
                        email: r.get::<Option<String>, _>("Email").unwrap_or_default(),
                        password_hash: r
                            .get::<Option<String>, _>("PasswordHash")
                            .unwrap_or_default(),
                        security_stamp: r
                            .get::<Option<String>, _>("SecurityStamp")
                            .unwrap_or_default(),
                        email_confirmed: r.get::<i32, _>("EmailConfirmed") != 0,
                        lockout_end: parse_optional_utc(r.get("LockoutEnd")),
                        access_failed_count: r.get("AccessFailedCount"),
                    })
                }))
            }
        }
    }

    pub async fn create_user(&self, user: &UserRow) -> Result<(), sqlx::Error> {
        let norm = user.email.to_uppercase();
        let concurrency = Uuid::new_v4().to_string();
        match &self.pool {
            DbPool::Postgres(pg) => {
                sqlx::query(
                    r#"INSERT INTO salus."AspNetUsers"
                       ("Id", "UserName", "NormalizedUserName", "Email", "NormalizedEmail",
                        "EmailConfirmed", "PasswordHash", "SecurityStamp", "ConcurrencyStamp",
                        "PhoneNumberConfirmed", "TwoFactorEnabled", "LockoutEnabled", "AccessFailedCount")
                       VALUES ($1, $2, $3, $4, $5, $6, $7, $8, $9, false, false, true, 0)"#,
                )
                .bind(user.id)
                .bind(&user.email)
                .bind(&norm)
                .bind(&user.email)
                .bind(&norm)
                .bind(user.email_confirmed)
                .bind(&user.password_hash)
                .bind(&user.security_stamp)
                .bind(&concurrency)
                .execute(pg)
                .await?;
            }
            DbPool::Sqlite(sq) => {
                sqlx::query(
                    r#"INSERT INTO "AspNetUsers"
                       ("Id", "UserName", "NormalizedUserName", "Email", "NormalizedEmail",
                        "EmailConfirmed", "PasswordHash", "SecurityStamp", "ConcurrencyStamp",
                        "PhoneNumberConfirmed", "TwoFactorEnabled", "LockoutEnabled", "AccessFailedCount")
                       VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, 0, 0, 1, 0)"#,
                )
                .bind(user.id.to_string())
                .bind(&user.email)
                .bind(&norm)
                .bind(&user.email)
                .bind(&norm)
                .bind(if user.email_confirmed { 1 } else { 0 })
                .bind(&user.password_hash)
                .bind(&user.security_stamp)
                .bind(&concurrency)
                .execute(sq)
                .await?;
            }
        }
        Ok(())
    }

    pub async fn update_lockout(
        &self,
        id: Uuid,
        failed: i32,
        lockout_end: Option<DateTime<Utc>>,
    ) -> Result<(), sqlx::Error> {
        match &self.pool {
            DbPool::Postgres(pg) => {
                sqlx::query(
                    r#"UPDATE salus."AspNetUsers" SET "AccessFailedCount" = $1, "LockoutEnd" = $2 WHERE "Id" = $3"#,
                )
                .bind(failed)
                .bind(lockout_end)
                .bind(id)
                .execute(pg)
                .await?;
            }
            DbPool::Sqlite(sq) => {
                sqlx::query(
                    r#"UPDATE "AspNetUsers" SET "AccessFailedCount" = ?, "LockoutEnd" = ? WHERE LOWER("Id") = LOWER(?)"#,
                )
                .bind(failed)
                .bind(lockout_end.map(|d| d.to_rfc3339()))
                .bind(id.to_string())
                .execute(sq)
                .await?;
            }
        }
        Ok(())
    }

    pub async fn update_password(
        &self,
        id: Uuid,
        password_hash: &str,
        new_stamp: &str,
        confirm_email: bool,
    ) -> Result<(), sqlx::Error> {
        match &self.pool {
            DbPool::Postgres(pg) => {
                sqlx::query(
                    r#"UPDATE salus."AspNetUsers"
                       SET "PasswordHash" = $1, "SecurityStamp" = $2,
                           "AccessFailedCount" = 0, "LockoutEnd" = NULL,
                           "EmailConfirmed" = ("EmailConfirmed" OR $3)
                       WHERE "Id" = $4"#,
                )
                .bind(password_hash)
                .bind(new_stamp)
                .bind(confirm_email)
                .bind(id)
                .execute(pg)
                .await?;
            }
            DbPool::Sqlite(sq) => {
                sqlx::query(
                    r#"UPDATE "AspNetUsers"
                       SET "PasswordHash" = ?, "SecurityStamp" = ?,
                           "AccessFailedCount" = 0, "LockoutEnd" = NULL,
                           "EmailConfirmed" = CASE WHEN ? = 1 THEN 1 ELSE "EmailConfirmed" END
                       WHERE LOWER("Id") = LOWER(?)"#,
                )
                .bind(password_hash)
                .bind(new_stamp)
                .bind(if confirm_email { 1 } else { 0 })
                .bind(id.to_string())
                .execute(sq)
                .await?;
            }
        }
        Ok(())
    }

    pub async fn delete_user(&self, id: Uuid) -> Result<(), sqlx::Error> {
        match &self.pool {
            DbPool::Postgres(pg) => {
                sqlx::query(r#"DELETE FROM salus."PushSubscriptions" WHERE "UserId" = $1"#)
                    .bind(id)
                    .execute(pg)
                    .await?;
                sqlx::query(r#"DELETE FROM salus."States" WHERE "UserId" = $1"#)
                    .bind(id)
                    .execute(pg)
                    .await?;
                sqlx::query(r#"DELETE FROM salus."AspNetUsers" WHERE "Id" = $1"#)
                    .bind(id)
                    .execute(pg)
                    .await?;
            }
            DbPool::Sqlite(sq) => {
                let s = id.to_string();
                sqlx::query(r#"DELETE FROM "PushSubscriptions" WHERE LOWER("UserId") = LOWER(?)"#)
                    .bind(&s)
                    .execute(sq)
                    .await?;
                sqlx::query(r#"DELETE FROM "States" WHERE LOWER("UserId") = LOWER(?)"#)
                    .bind(&s)
                    .execute(sq)
                    .await?;
                sqlx::query(r#"DELETE FROM "AspNetUsers" WHERE LOWER("Id") = LOWER(?)"#)
                    .bind(&s)
                    .execute(sq)
                    .await?;
            }
        }
        Ok(())
    }

    // ---------- Engine States ----------

    pub async fn get_state_raw(&self, id: Uuid) -> Result<Option<String>, sqlx::Error> {
        match &self.pool {
            DbPool::Postgres(pg) => {
                sqlx::query_scalar(r#"SELECT "Json" FROM salus."States" WHERE "UserId" = $1"#)
                    .bind(id)
                    .fetch_optional(pg)
                    .await
            }
            DbPool::Sqlite(sq) => {
                sqlx::query_scalar(r#"SELECT "Json" FROM "States" WHERE LOWER("UserId") = LOWER(?)"#)
                    .bind(id.to_string())
                    .fetch_optional(sq)
                    .await
            }
        }
    }

    pub async fn get_state(&self, id: Uuid) -> Result<Option<UserState>, sqlx::Error> {
        let Some(json) = self.get_state_raw(id).await? else {
            return Ok(None);
        };
        let state = serde_json::from_str::<UserState>(&json)
            .map_err(|e| sqlx::Error::Decode(Box::new(e)))?;
        Ok(Some(state))
    }

    pub async fn create_state(&self, state: &UserState) -> Result<(), sqlx::Error> {
        let json = serde_json::to_string(state).map_err(|e| sqlx::Error::Encode(Box::new(e)))?;
        let now = Utc::now();
        match &self.pool {
            DbPool::Postgres(pg) => {
                sqlx::query(
                    r#"INSERT INTO salus."States" ("UserId", "Json", "UpdatedUtc") VALUES ($1, $2, $3)"#,
                )
                .bind(state.id)
                .bind(&json)
                .bind(now)
                .execute(pg)
                .await?;
            }
            DbPool::Sqlite(sq) => {
                sqlx::query(
                    r#"INSERT INTO "States" ("UserId", "Json", "UpdatedUtc") VALUES (?, ?, ?)"#,
                )
                .bind(state.id.to_string())
                .bind(&json)
                .bind(now.to_rfc3339())
                .execute(sq)
                .await?;
            }
        }
        Ok(())
    }

    /// Read-modify-write under a per-user lock (and `FOR UPDATE` row lock on Postgres).
    pub async fn update_state<T, F>(&self, id: Uuid, mutate: F) -> Result<Option<T>, sqlx::Error>
    where
        F: FnOnce(&mut UserState) -> T,
    {
        let gate = self.lock_for(id);
        let _guard = gate.lock().await;
        let now = Utc::now();
        match &self.pool {
            DbPool::Postgres(pg) => {
                let mut tx = pg.begin().await?;
                let json: Option<String> = sqlx::query_scalar(
                    r#"SELECT "Json" FROM salus."States" WHERE "UserId" = $1 FOR UPDATE"#,
                )
                .bind(id)
                .fetch_optional(&mut *tx)
                .await?;
                let Some(raw) = json else {
                    tx.rollback().await?;
                    return Ok(None);
                };
                let mut state: UserState =
                    serde_json::from_str(&raw).map_err(|e| sqlx::Error::Decode(Box::new(e)))?;
                let result = mutate(&mut state);
                let next_json =
                    serde_json::to_string(&state).map_err(|e| sqlx::Error::Encode(Box::new(e)))?;
                sqlx::query(
                    r#"UPDATE salus."States" SET "Json" = $1, "UpdatedUtc" = $2 WHERE "UserId" = $3"#,
                )
                .bind(&next_json)
                .bind(now)
                .bind(id)
                .execute(&mut *tx)
                .await?;
                tx.commit().await?;
                Ok(Some(result))
            }
            DbPool::Sqlite(sq) => {
                let json: Option<String> = sqlx::query_scalar(
                    r#"SELECT "Json" FROM "States" WHERE LOWER("UserId") = LOWER(?)"#,
                )
                .bind(id.to_string())
                .fetch_optional(sq)
                .await?;
                let Some(raw) = json else {
                    return Ok(None);
                };
                let mut state: UserState =
                    serde_json::from_str(&raw).map_err(|e| sqlx::Error::Decode(Box::new(e)))?;
                let result = mutate(&mut state);
                let next_json =
                    serde_json::to_string(&state).map_err(|e| sqlx::Error::Encode(Box::new(e)))?;
                sqlx::query(
                    r#"UPDATE "States" SET "Json" = ?, "UpdatedUtc" = ? WHERE LOWER("UserId") = LOWER(?)"#,
                )
                .bind(&next_json)
                .bind(now.to_rfc3339())
                .bind(id.to_string())
                .execute(sq)
                .await?;
                Ok(Some(result))
            }
        }
    }

    pub async fn state_stamps(
        &self,
        user_ids: &[Uuid],
    ) -> Result<HashMap<Uuid, DateTime<Utc>>, sqlx::Error> {
        let mut out = HashMap::new();
        if user_ids.is_empty() {
            return Ok(out);
        }
        match &self.pool {
            DbPool::Postgres(pg) => {
                let rows = sqlx::query(
                    r#"SELECT "UserId", "UpdatedUtc" FROM salus."States" WHERE "UserId" = ANY($1)"#,
                )
                .bind(user_ids)
                .fetch_all(pg)
                .await?;
                for r in rows {
                    out.insert(r.get("UserId"), r.get("UpdatedUtc"));
                }
            }
            DbPool::Sqlite(sq) => {
                for &id in user_ids {
                    if let Some(ts) = sqlx::query_scalar::<_, String>(
                        r#"SELECT "UpdatedUtc" FROM "States" WHERE LOWER("UserId") = LOWER(?)"#,
                    )
                    .bind(id.to_string())
                    .fetch_optional(sq)
                    .await?
                    {
                        out.insert(id, parse_flexible_utc(&ts));
                    }
                }
            }
        }
        Ok(out)
    }

    // ---------- Push Subscriptions ----------

    pub async fn upsert_push_subscription(
        &self,
        user_id: Uuid,
        endpoint: &str,
        p256dh: &str,
        auth: &str,
    ) -> Result<(), sqlx::Error> {
        let now = Utc::now();
        match &self.pool {
            DbPool::Postgres(pg) => {
                sqlx::query(
                    r#"INSERT INTO salus."PushSubscriptions" ("UserId", "Endpoint", "P256dh", "Auth", "CreatedUtc")
                       VALUES ($1, $2, $3, $4, $5)
                       ON CONFLICT ("Endpoint") DO UPDATE
                       SET "UserId" = EXCLUDED."UserId", "P256dh" = EXCLUDED."P256dh",
                           "Auth" = EXCLUDED."Auth", "CreatedUtc" = EXCLUDED."CreatedUtc""#,
                )
                .bind(user_id)
                .bind(endpoint)
                .bind(p256dh)
                .bind(auth)
                .bind(now)
                .execute(pg)
                .await?;
                // Keep 10 most recent devices per person.
                sqlx::query(
                    r#"DELETE FROM salus."PushSubscriptions"
                       WHERE "Id" IN (
                           SELECT "Id" FROM salus."PushSubscriptions"
                           WHERE "UserId" = $1
                           ORDER BY "CreatedUtc" DESC
                           OFFSET 10
                       )"#,
                )
                .bind(user_id)
                .execute(pg)
                .await?;
            }
            DbPool::Sqlite(sq) => {
                sqlx::query(
                    r#"INSERT INTO "PushSubscriptions" ("UserId", "Endpoint", "P256dh", "Auth", "CreatedUtc")
                       VALUES (?, ?, ?, ?, ?)
                       ON CONFLICT ("Endpoint") DO UPDATE
                       SET "UserId" = excluded."UserId", "P256dh" = excluded."P256dh",
                           "Auth" = excluded."Auth", "CreatedUtc" = excluded."CreatedUtc""#,
                )
                .bind(user_id.to_string())
                .bind(endpoint)
                .bind(p256dh)
                .bind(auth)
                .bind(now.to_rfc3339())
                .execute(sq)
                .await?;
                sqlx::query(
                    r#"DELETE FROM "PushSubscriptions"
                       WHERE "Id" IN (
                           SELECT "Id" FROM "PushSubscriptions"
                           WHERE LOWER("UserId") = LOWER(?)
                           ORDER BY "CreatedUtc" DESC
                           LIMIT -1 OFFSET 10
                       )"#,
                )
                .bind(user_id.to_string())
                .execute(sq)
                .await?;
            }
        }
        Ok(())
    }

    pub async fn delete_push_subscription(
        &self,
        user_id: Uuid,
        endpoint: &str,
    ) -> Result<(), sqlx::Error> {
        match &self.pool {
            DbPool::Postgres(pg) => {
                sqlx::query(
                    r#"DELETE FROM salus."PushSubscriptions" WHERE "UserId" = $1 AND "Endpoint" = $2"#,
                )
                .bind(user_id)
                .bind(endpoint)
                .execute(pg)
                .await?;
            }
            DbPool::Sqlite(sq) => {
                sqlx::query(
                    r#"DELETE FROM "PushSubscriptions" WHERE LOWER("UserId") = LOWER(?) AND "Endpoint" = ?"#,
                )
                .bind(user_id.to_string())
                .bind(endpoint)
                .execute(sq)
                .await?;
            }
        }
        Ok(())
    }

    pub async fn delete_push_by_ids(&self, ids: &[i32]) -> Result<(), sqlx::Error> {
        if ids.is_empty() {
            return Ok(());
        }
        match &self.pool {
            DbPool::Postgres(pg) => {
                sqlx::query(r#"DELETE FROM salus."PushSubscriptions" WHERE "Id" = ANY($1)"#)
                    .bind(ids)
                    .execute(pg)
                    .await?;
            }
            DbPool::Sqlite(sq) => {
                for &id in ids {
                    sqlx::query(r#"DELETE FROM "PushSubscriptions" WHERE "Id" = ?"#)
                        .bind(id)
                        .execute(sq)
                        .await?;
                }
            }
        }
        Ok(())
    }

    pub async fn list_push_subscriptions(
        &self,
        user_id: Option<Uuid>,
    ) -> Result<Vec<PushSubscriptionRow>, sqlx::Error> {
        let mut out = Vec::new();
        match (&self.pool, user_id) {
            (DbPool::Postgres(pg), Some(uid)) => {
                let rows = sqlx::query(
                    r#"SELECT "Id", "UserId", "Endpoint", "P256dh", "Auth", "CreatedUtc"
                       FROM salus."PushSubscriptions" WHERE "UserId" = $1 ORDER BY "CreatedUtc" ASC"#,
                )
                .bind(uid)
                .fetch_all(pg)
                .await?;
                for r in rows {
                    out.push(PushSubscriptionRow {
                        id: r.get("Id"),
                        user_id: r.get("UserId"),
                        endpoint: r.get("Endpoint"),
                        p256dh: r.get("P256dh"),
                        auth: r.get("Auth"),
                        created_utc: r.get("CreatedUtc"),
                    });
                }
            }
            (DbPool::Postgres(pg), None) => {
                let rows = sqlx::query(
                    r#"SELECT "Id", "UserId", "Endpoint", "P256dh", "Auth", "CreatedUtc"
                       FROM salus."PushSubscriptions""#,
                )
                .fetch_all(pg)
                .await?;
                for r in rows {
                    out.push(PushSubscriptionRow {
                        id: r.get("Id"),
                        user_id: r.get("UserId"),
                        endpoint: r.get("Endpoint"),
                        p256dh: r.get("P256dh"),
                        auth: r.get("Auth"),
                        created_utc: r.get("CreatedUtc"),
                    });
                }
            }
            (DbPool::Sqlite(sq), Some(uid)) => {
                let rows = sqlx::query(
                    r#"SELECT "Id", "UserId", "Endpoint", "P256dh", "Auth", "CreatedUtc"
                       FROM "PushSubscriptions" WHERE LOWER("UserId") = LOWER(?) ORDER BY "CreatedUtc" ASC"#,
                )
                .bind(uid.to_string())
                .fetch_all(sq)
                .await?;
                for r in rows {
                    let uid_s: String = r.get("UserId");
                    if let Ok(parsed) = Uuid::parse_str(&uid_s) {
                        out.push(PushSubscriptionRow {
                            id: r.get("Id"),
                            user_id: parsed,
                            endpoint: r.get("Endpoint"),
                            p256dh: r.get("P256dh"),
                            auth: r.get("Auth"),
                            created_utc: parse_flexible_utc(&r.get::<String, _>("CreatedUtc")),
                        });
                    }
                }
            }
            (DbPool::Sqlite(sq), None) => {
                let rows = sqlx::query(
                    r#"SELECT "Id", "UserId", "Endpoint", "P256dh", "Auth", "CreatedUtc"
                       FROM "PushSubscriptions""#,
                )
                .fetch_all(sq)
                .await?;
                for r in rows {
                    let uid_s: String = r.get("UserId");
                    if let Ok(parsed) = Uuid::parse_str(&uid_s) {
                        out.push(PushSubscriptionRow {
                            id: r.get("Id"),
                            user_id: parsed,
                            endpoint: r.get("Endpoint"),
                            p256dh: r.get("P256dh"),
                            auth: r.get("Auth"),
                            created_utc: parse_flexible_utc(&r.get::<String, _>("CreatedUtc")),
                        });
                    }
                }
            }
        }
        Ok(out)
    }
}
