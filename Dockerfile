# The Salus API built in Rust (Cloudflare Pages serves the web app).
# All stages use bookworm so the compiled binary's glibc matches the runtime image.
FROM rust:1-slim-bookworm AS chef
RUN cargo install cargo-chef --locked
WORKDIR /source

FROM chef AS planner
COPY Cargo.toml Cargo.lock ./
COPY crates crates
RUN cargo chef prepare --recipe-path recipe.json

FROM chef AS builder
COPY --from=planner /source/recipe.json recipe.json
RUN cargo chef cook --release --recipe-path recipe.json
COPY Cargo.toml Cargo.lock ./
COPY crates crates
RUN cargo build --release --bin salus-api

FROM debian:bookworm-slim
RUN apt-get update \
    && apt-get install -y --no-install-recommends ca-certificates \
    && rm -rf /var/lib/apt/lists/* \
    && useradd --system --uid 10001 --no-create-home salus
WORKDIR /app
COPY --from=builder /source/target/release/salus-api /app/salus-api
USER salus
ENV PORT=8080
CMD ["/app/salus-api"]
