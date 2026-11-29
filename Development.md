# Development

## Prerequisites

- Node.js 20+
- Rust (stable) via `rustup`
- Microsoft C++ Build Tools (Desktop development with C++)
- WebView2 (preinstalled on Windows 11)

```powershell
winget install Rustlang.Rustup
winget install Microsoft.VisualStudio.2022.BuildTools --override "--wait --passive --add Microsoft.VisualStudio.Workload.VCTools --includeRecommended"
```

## Run

```powershell
npm install
npm run tauri dev
```

## Check

```powershell
cd src-tauri
cargo fmt --check
cargo clippy -- -D warnings
cargo test
```

## Build

```powershell
npm run tauri build
```

Installers land in `src-tauri/target/release/bundle/`.

## Release

Push a tag `vX.Y.Z`. GitHub Actions (`.github/workflows/release.yml`) builds the Windows installers and attaches them to a draft release.

Version lives in `package.json`, `src-tauri/Cargo.toml` and `src-tauri/tauri.conf.json`. Keep all three in sync.

## Git hooks

```powershell
git config core.hooksPath scripts/hooks
```

`scripts/hooks/pre-push` prepends the commit subjects since the last push to `CHANGELOG.md`.
