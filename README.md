# SSHy

Small desktop tool to manage the SSH keys in your `~/.ssh` folder. Runs on Windows and Linux.

- List all keys with type, fingerprint and comment
- Create, edit (comment, passphrase, name) and delete keys
- Group keys
- Copy a public key to the clipboard with one click
- Import and export keys as a ZIP archive

SSHy uses the OpenSSH `ssh-keygen` that ships with Windows 10/11 and every Linux distro. Keys never leave your machine.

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

How it works: C# + [Avalonia](https://avaloniaui.net/) (Fluent theme). Keys stay in `~/.ssh`, groups are stored in `groups.json` in the app data folder (`%APPDATA%\SSHy` / `~/.config/SSHy`). Export is a ZIP with key files and `groups.json`; private keys are exported as they are on disk.

Releases: push a tag `vX.Y.Z`, GitHub Actions builds both binaries and attaches them to a draft release. Run `git config core.hooksPath scripts/hooks` once to enable the changelog hook.

## License

MIT
