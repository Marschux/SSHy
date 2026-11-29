<div align="center">

<img src="assets/icon.png" width="96" alt="SSHy icon">

# SSHy

**A small desktop app for the SSH keys in your `~/.ssh` folder.**

See every key at a glance, create and edit keys without remembering `ssh-keygen` flags, and check that your setup is sound.

![Platform](https://img.shields.io/badge/platform-Windows-0078D4)
![.NET](https://img.shields.io/badge/.NET-10-512BD4)
![License](https://img.shields.io/badge/license-MIT-green)

</div>

<!-- Screenshot: add assets/screenshot.png and uncomment
![SSHy](assets/screenshot.png)
-->

## Features

**Keys**
- List all keys with type, fingerprint, comment, passphrase status and the hosts that use them
- Create ED25519 or RSA 4096 keys, edit name, comment and passphrase, delete with confirmation
- Copy a public key to the clipboard with one click
- Search by name, comment, group or host
- Group keys with colours

**ssh config**
- Add a host to `~/.ssh/config` while creating or editing a key
- Renaming a key updates its `IdentityFile` lines
- Test a key: log in to each of its hosts with only that key and see the host name and whether sudo works without a password

**Audit**
- Checks file permissions, weak key types, missing passphrases, unused and duplicate keys, private keys without `.pub`, broken `IdentityFile` lines and hosts without `IdentitiesOnly`
- One-click fixes where possible
- History of every change SSHy made

**Backup**
- Export all keys and groups as a ZIP, import them on another machine

SSHy uses the OpenSSH `ssh-keygen` that ships with Windows 10 and 11. Your keys never leave your machine.

## Download

Get `SSHy-win-x64.exe` from [Releases](../../releases) and run it. No installer, no .NET runtime needed.

A Linux build is published as well but has not been tested yet.

## Security notes

- Exported archives contain your private keys as they are on disk. Keep them safe.
- Import only takes key files: a `.pub` that parses as a public key, and a private key next to its `.pub`. Files such as `config` or `authorized_keys` are skipped.
- Passphrases are passed to `ssh-keygen` as arguments. On a shared Linux machine, other users can see them in the process list for a few milliseconds. There, set passphrases with `ssh-keygen -p` in a terminal instead.

## Where data is stored

| What | Where |
|---|---|
| Keys | `~/.ssh` (untouched format) |
| Groups | `%APPDATA%\SSHy\groups.json` |
| History | `%APPDATA%\SSHy\history.log` |

On Linux the app data folder is `~/.config/SSHy`.

## Building from source

Requires the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```sh
dotnet run --project src/SSHy                                # run
dotnet test                                                  # tests
dotnet publish src/SSHy -c Release -r win-x64 -o publish     # single-file exe
```

Built with C# and [Avalonia](https://avaloniaui.net/).

<details>
<summary>Releasing</summary>

Push a tag `vX.Y.Z`. GitHub Actions builds the Windows and Linux binaries and attaches them to a draft release. Run `git config core.hooksPath scripts/hooks` once to enable the changelog hook.

</details>

## License

[MIT](LICENSE)
