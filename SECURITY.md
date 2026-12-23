# Security

Please report a vulnerability privately, through
[Report a vulnerability](https://github.com/NemesLaszlo/CommonLibraries/security/advisories/new) on the Security tab,
not in a public issue. Leave real keys and data out of the report.

Fixes go into the latest version.

What the libraries do and what they leave to you:

- Credentials in URLs and headers are recognised by the name of the parameter or header and replaced in the log. A
  credential in a path, in free text, in an exception or under a name that says nothing is not recognised.
- `Encrypt` uses AES-256-GCM with a key derived from your secret. Keeping the secret out of the database is up to you.
- `appsettings.json.backup.*` files hold the same secrets as the file they were copied from. Protect the folder.
- A long-running job is stored with its input and result. The library does not know who started it: check in your
  controller that the caller may see it.
