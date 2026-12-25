---
paths: ["**/Services/**/*.cs", "**/FitzLauncher.Windows/**/*.cs", "**/Core/**/*.cs"]
---

# Security (details: the `security-review` skill)

Downloads and archive paths are covered in `downloads-and-files.md`.

1. Arguments to a started process are quoted or passed through `ArgumentList`. Nothing downloaded is placed in a command line unchecked.
2. A generated `.cmd` script starts with `chcp 65001 >nul` so paths with accented letters work.
3. XML from mods or games is read with `XmlResolver = null`.
4. Keys and tokens are DPAPI-encrypted at rest and never written to logs or diagnostic exports.
