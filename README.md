# SSHy

Small desktop tool to manage the SSH keys in your `~/.ssh` folder. Made for Windows; a Linux build exists but is not tested yet.

- List all keys with type, fingerprint, comment, passphrase status and the hosts that use them
- Search by name, comment, group or host
- Create, edit (comment, passphrase, name) and delete keys; renaming updates `IdentityFile` lines in `~/.ssh/config`
- Add a host to `~/.ssh/config` while creating or editing a key
- Test a key: log in to each of its hosts with only that key and show the host name and whether sudo works without a password
- Group keys with colours
- Copy a public key to the clipboard with one click
- Audit keys and config (file permissions, weak key types, missing passphrase, unused or duplicate keys, missing `.pub`, broken `IdentityFile` lines, hosts without `IdentitiesOnly`), with one-click fixes
- History of every change SSHy made
- Import and export keys as a ZIP archive

SSHy uses the OpenSSH `ssh-keygen` that ships with Windows 10/11 and every Linux distro. Keys never leave your machine.

## Security notes

- Exported archives contain your private keys as they are on disk. Keep them safe.
- Import only takes key files: a `.pub` that parses as a public key, and a private key next to its `.pub`. Files such as `config` or `authorized_keys` are skipped.
- Passphrases are handed to `ssh-keygen` as arguments. While it runs (a few milliseconds), other users on the same Linux machine can see them in the process list. On a shared Linux host, set or change passphrases with `ssh-keygen -p` in a terminal instead.

## Install

Download the binary for your system from [Releases](../../releases) and run it. No installer, no runtime needed.

## Development

Requires the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```sh
dotnet run --project src/SSHy        # run
dotnet test                          # tests
dotnet format                        # format
dotnet publish src/SSHy -c Release -r win-x64 -o publish   # or linux-x64
```

How it works: C# + [Avalonia](https://avaloniaui.net/) (Fluent theme). Keys stay in `~/.ssh`, groups (`groups.json`) and the history (`history.log`) are stored in the app data folder (`%APPDATA%\SSHy` / `~/.config/SSHy`). Export is a ZIP with key files and `groups.json`; private keys are exported as they are on disk.

Releases: push a tag `vX.Y.Z`, GitHub Actions builds both binaries and attaches them to a draft release. Run `git config core.hooksPath scripts/hooks` once to enable the changelog hook.

## License

MIT
