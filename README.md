# SSHy

Small Windows tool to manage the SSH keys in your `~/.ssh` folder.

- List all keys with type, fingerprint and comment
- Create, edit (comment, passphrase, name) and delete keys
- Group keys
- Copy a public key to the clipboard with one click
- Import and export keys as a ZIP archive

SSHy uses the OpenSSH client that ships with Windows (`ssh-keygen.exe`) and never sends keys anywhere.

## Install

Download the installer from [Releases](../../releases). Requires Windows 10/11 with the OpenSSH client (installed by default on Windows 11).

## Development

See [Development.md](Development.md).

## License

MIT
