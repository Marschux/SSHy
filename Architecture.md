# Architecture

Tauri 2 app: Rust backend, vanilla TypeScript frontend (Vite).

```
src/            Frontend (UI, calls backend via invoke)
src-tauri/src/  Backend (Tauri commands)
```

## Data

- **Keys** stay where they are: `%USERPROFILE%\.ssh`. SSHy reads and writes the files directly, it keeps no copy.
- **Groups** are stored in `%APPDATA%\SSHy\groups.json`, mapping key file names to group names. Keys without an entry are ungrouped.
- **Export** is a ZIP with the selected key files and a `groups.json`. Private keys are exported as they are on disk (encrypted if they have a passphrase).

## Key operations

All crypto work goes through `ssh-keygen.exe` (`C:\Windows\System32\OpenSSH`):

| Action | Command |
|---|---|
| Info | `ssh-keygen -l -f <key>` |
| Create | `ssh-keygen -t ed25519 -f <path> -C <comment> -N <passphrase>` |
| Change comment | `ssh-keygen -c -f <key>` |
| Change passphrase | `ssh-keygen -p -f <key>` |

Rename, delete, copy and import/export are plain file operations in Rust.
