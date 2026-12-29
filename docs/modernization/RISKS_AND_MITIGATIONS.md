# Risks and Mitigations — Delivery Tracker Modernization

Date: 2026-12-26. Likelihood/Impact: L = low, M = medium, H = high.

| # | Risk | L | I | Mitigation | Owner / phase |
| --- | --- | --- | --- | --- | --- |
| R1 | **Money rules change silently** during the rewrite (commission, carried balance, amount due) | M | H | Characterization tests first (P0) on every rule in `AS_IS_ARCHITECTURE.md` §4; rules move as C# code, not rewritten; exact reconciliation after migration | dev, P0/P6 |
| R2 | UI rewrite larger than estimated (9 pages, 7 dialogs, RTL, mobile) | M | M | Prefer Blazor WASM (reuse MudBlazor); module-by-module gates; legacy UI keeps working meanwhile | you (D1), P5 |
| R3 | Aurora DSQL limits break EF migrations or queries (one DDL per transaction, OCC retries, case-sensitive LIKE) | M | M | 2-day spike with clear exit criteria; RDS MySQL as fallback with zero engine change | dev, P3 |
| R4 | Data loss or mismatch at cutover | L | H | Write freeze after daily settlement; two rehearsals; exact count/sum reconciliation; legacy DB untouched as rollback | dev + you, P6/P7 |
| R5 | Authorization gaps: today settle/reopen/create-area are protected only in the UI (S1) | M | H | Enforce in the service layer (P1) and API policies (P2); automated role matrix tests | dev, P1/P2 |
| R6 | Lost updates when two staff edit the same order | L | M | Optional concurrency token (D6); 409 with a reload message | dev, P2 |
| R7 | Lambda cold starts make the first click slow (~1–3 s) | M | L | arm64, ReadyToRun, small startup; measure; SnapStart if supported; no provisioned concurrency unless you approve the cost | dev, P4 |
| R8 | Unexpected AWS bill (NAT, endpoints, loops, abuse) | L | M | Design avoids NAT/endpoints; throttling; reserved concurrency; Budgets alerts before the first deploy | dev + you, P4 |
| R9 | Credential leak (repo, logs, chat) | L | H | No keys in repo (OIDC); `appsettings.Development.json` stays git-ignored; IAM DB auth; secret scanning in CI; never share secrets in chat | all |
| R10 | Customer PII in logs or test fixtures (names, phones, addresses in Bolt Drop PDFs) | M | H | Synthetic PDFs and data in tests; log scrubbing rules; no request bodies in logs; private S3 bucket with 30-day expiry for uploads | dev, P0/P2 |
| R11 | PDF format from Bolt Drop changes | M | M | Golden-file tests; the parser already reports rows it cannot read; preview before import (kept) | dev |
| R12 | Users must reset passwords when moving to Cognito | H | L | Only ~5 users; send invitations at cutover; or keep Identity (D3) | you, P7 |
| R13 | Arabic RTL / Arabic text on Cognito managed login pages | M | L | Verify in P4; else a custom login page inside the SPA using Cognito APIs | dev, P4 |
| R14 | Vendor lock-in to AWS services | M | L | Business logic stays in plain C# libraries; the API also runs on Kestrel; the DB stays relational | design |
| R15 | Time zone mistakes (business day vs UTC) at midnight | M | M | Injected `IClock` with the settings time zone; tests around midnight and daylight-saving changes | dev, P1 |
| R16 | AWS account security (root use, no MFA) | M | H | MFA on root, IAM Identity Center admin, no root keys, CloudTrail on (free management events) | you, before P4 |
| R17 | Scope creep (new features during migration) | M | M | Parity first; new ideas go to a backlog and are approved separately | you |
| R18 | Single developer / knowledge concentration | M | M | Docs in repo, IaC, CI/CD, runbooks for deploy, restore and rollback | dev |
| R19 | Lambda/HTTP API limits (30 s timeout, 6 MB payload) | L | M | PDFs go through S3 presigned upload; Excel files are small; long work stays short (imports ≤ hundreds of rows) | design |
| R20 | Free plan restrictions or expiry interrupt service | M | M | Upgrade to the Paid plan before production; budgets in place | you, P7 |

## Biggest open uncertainties

1. Whether the app is already live with real data (Q1). This decides how strict the cutover must be.
2. Measured DSQL DPU usage and latency (P3 spike).
3. Whether drivers or customers will ever log in (Q3). This would change auth, scale and cost assumptions.
