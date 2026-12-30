//! ASP.NET Core Identity v2/v3 compatible PBKDF2 password hashing and HMAC-signed session tokens.
//!
//! New passwords are hashed with Identity v3 (PBKDF2-HMAC-SHA512, 100,000 iterations, 16-byte salt,
//! 32-byte subkey) so existing users keep logging in with zero resets and accounts remain compatible
//! with the .NET server.

use base64::engine::general_purpose::{STANDARD as B64, URL_SAFE_NO_PAD as B64_URL};
use base64::Engine;
use chrono::Utc;
use hmac::{Hmac, Mac};
use pbkdf2::pbkdf2_hmac;
use rand::RngCore;
use serde::{Deserialize, Serialize};
use sha1::Sha1;
use sha2::{Sha256, Sha512};
use subtle::ConstantTimeEq;
use uuid::Uuid;

type HmacSha256 = Hmac<Sha256>;

const DEFAULT_ITERATIONS: u32 = 100_000;
const SALT_LEN: usize = 16;
const SUBKEY_LEN: usize = 32;

/// Hashes a password using the exact ASP.NET Core Identity v3 binary format.
pub fn hash_password(password: &str) -> String {
    let mut salt = [0u8; SALT_LEN];
    rand::thread_rng().fill_bytes(&mut salt);
    let mut subkey = [0u8; SUBKEY_LEN];
    pbkdf2_hmac::<Sha512>(password.as_bytes(), &salt, DEFAULT_ITERATIONS, &mut subkey);

    let mut out = Vec::with_capacity(13 + SALT_LEN + SUBKEY_LEN);
    out.push(0x01); // Format marker v3
    out.extend_from_slice(&2u32.to_be_bytes()); // PRF = KeyDerivationPrf.HMACSHA512
    out.extend_from_slice(&DEFAULT_ITERATIONS.to_be_bytes());
    out.extend_from_slice(&(SALT_LEN as u32).to_be_bytes());
    out.extend_from_slice(&salt);
    out.extend_from_slice(&subkey);
    B64.encode(out)
}

/// Verifies a password against an ASP.NET Core Identity v2 (`0x00`) or v3 (`0x01`) hash.
pub fn verify_password(hashed: &str, password: &str) -> bool {
    let Ok(bytes) = B64.decode(hashed.trim()) else {
        return false;
    };
    if bytes.is_empty() {
        return false;
    }

    match bytes[0] {
        // Identity v2: 1 byte marker | 16 byte salt | 32 byte subkey (PBKDF2-HMAC-SHA1, 1000 iter)
        0x00 if bytes.len() == 1 + 16 + 32 => {
            let salt = &bytes[1..17];
            let expected = &bytes[17..49];
            let mut derived = [0u8; 32];
            pbkdf2_hmac::<Sha1>(password.as_bytes(), salt, 1000, &mut derived);
            derived.ct_eq(expected).into()
        }
        // Identity v3: marker(1) | prf(4 BE) | iter(4 BE) | salt_len(4 BE) | salt | subkey
        0x01 if bytes.len() >= 13 => {
            let prf = u32::from_be_bytes([bytes[1], bytes[2], bytes[3], bytes[4]]);
            let iter = u32::from_be_bytes([bytes[5], bytes[6], bytes[7], bytes[8]]);
            let salt_len = u32::from_be_bytes([bytes[9], bytes[10], bytes[11], bytes[12]]) as usize;
            if salt_len < 16 || bytes.len() < 13 + salt_len + 16 {
                return false;
            }
            let salt = &bytes[13..13 + salt_len];
            let expected = &bytes[13 + salt_len..];
            let mut derived = vec![0u8; expected.len()];
            match prf {
                0 => pbkdf2_hmac::<Sha1>(password.as_bytes(), salt, iter, &mut derived),
                1 => pbkdf2_hmac::<Sha256>(password.as_bytes(), salt, iter, &mut derived),
                2 => pbkdf2_hmac::<Sha512>(password.as_bytes(), salt, iter, &mut derived),
                _ => return false,
            }
            derived.ct_eq(expected).into()
        }
        _ => false,
    }
}

#[derive(Debug, Clone, Copy, PartialEq, Eq, Serialize, Deserialize)]
pub enum TokenKind {
    Access,
    Refresh,
    Cookie,
    Reset,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
pub struct TokenClaims {
    pub sub: Uuid,
    pub stamp: String,
    pub kind: TokenKind,
    pub exp: i64,
}

pub fn sign_token(secret: &[u8], user_id: Uuid, security_stamp: &str, kind: TokenKind, ttl_secs: i64) -> String {
    let claims = TokenClaims {
        sub: user_id,
        stamp: security_stamp.to_string(),
        kind,
        exp: Utc::now().timestamp() + ttl_secs,
    };
    let payload = serde_json::to_vec(&claims).expect("token claims serialize");
    let payload_b64 = B64_URL.encode(&payload);
    let mut mac = HmacSha256::new_from_slice(secret).expect("valid hmac key");
    mac.update(payload_b64.as_bytes());
    let sig_b64 = B64_URL.encode(mac.finalize().into_bytes());
    format!("{payload_b64}.{sig_b64}")
}

pub fn verify_token(secret: &[u8], token: &str, expected_kind: TokenKind) -> Option<TokenClaims> {
    let (payload_b64, sig_b64) = token.split_once('.')?;
    let sig = B64_URL.decode(sig_b64).ok()?;
    let mut mac = HmacSha256::new_from_slice(secret).ok()?;
    mac.update(payload_b64.as_bytes());
    let expected = mac.finalize().into_bytes();
    if !bool::from(expected.as_slice().ct_eq(&sig)) {
        return None;
    }
    let payload = B64_URL.decode(payload_b64).ok()?;
    let claims: TokenClaims = serde_json::from_slice(&payload).ok()?;
    if claims.kind != expected_kind || claims.exp <= Utc::now().timestamp() {
        return None;
    }
    Some(claims)
}

pub fn new_stamp() -> String {
    Uuid::new_v4().to_string().to_uppercase()
}
