# Conventions

- Code, comments, README and commit messages in English.
- Rust: `cargo fmt` and `cargo clippy -- -D warnings` must pass.
- Tests: Rust unit tests (`cargo test`) for parsing, groups.json and ZIP import/export. UI is tested by hand.
- Branch: `main`. Small changes go straight to `main`, larger ones on a feature branch.
- Commits: short imperative subject (`Add key export`), they end up in `CHANGELOG.md`.
- Never log or display private key contents. Only public keys go to the clipboard.
