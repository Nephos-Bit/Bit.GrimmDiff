# Threat model

| Asset / boundary | Primary threat | Control | Verification |
|---|---|---|---|
| Opened Git repository | Malicious Git config, external diff helpers, hooks | Shell-free argument lists; external helpers disabled; `core.hooksPath` empty for commits | Negative Git-command tests and manual hostile-repository test |
| Remote Git operation | Unsafe protocol handler | `protocol.ext.allow=never`; user-initiated network operation | Command-construction test |
| AI data boundary | Secrets, binary data, oversized diff, prompt injection | Repository approval; safety policy; read-only CLI; disabled web search; structured output | Filter tests and provider prompt inspection |
| Dashboard source scan | New or changed files expose more source than diff review; symlink escape; prompt injection; unsupported findings | Separate repository approval, protected paths and credential-content exclusion, bounded UTF-8 files, symlink checks, isolated read-only Codex process, verified file-and-line references, visible coverage | Inventory, approval, and evidence-validation tests; hostile-repository review |
| Local dashboard result cache | Analysis findings reveal repository structure or are mistaken for current findings | Per-repository cache under local application data, no transferred source contents, no writes below the repository root, snapshot comparison before declaring a restored result current | Cache round-trip, repository isolation, corrupt-file and outside-repository tests |
| Codex CLI process | Credential exposure or filesystem modification | Credential environment removal, ephemeral read-only process, timeout and cancellation | Process-request test |
| Release artifact | Tampering or unknown components | Code signing, SHA-256 checksum, CycloneDX SBOM, CI release gate | Signature and hash validation |

The security owner reviews this model before a material architecture change and at least once per supported major release.
