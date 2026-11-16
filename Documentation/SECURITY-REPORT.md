# Rently — security review report

Date: 4 November 2026. Reviewer: automated build review (static analysis + targeted runtime checks). This is not a
penetration test, and it does not mean the application is free of vulnerabilities. Commission an independent
penetration test before launch and repeat reviews after every change.

## Scope and method

* Source review of authentication, session handling, authorisation, data access, uploads, payments, secrets and error handling.
* Static scans (results in `QA-REPORT.md` §2): anti-forgery on every POST form, permission attribute on every admin
  action, interpolated SQL, OS command execution, inline scripts, `Html.Raw`, link targets.
* Runtime checks on the running application (without SQL Server / with a sandbox fake data layer): security headers,
  CSRF rejection, cookie/role separation, no-store caching, logout redirect, friendly errors with no stack traces,
  webhook rejection.
* Unit tests for the security-critical pure functions: Stripe signature verification (valid, tampered, wrong secret,
  replay, rotation, malformed), HTML sanitiser (script, event handlers, `javascript:`/`data:`/protocol-relative links,
  iframes/SVG, encoding), local-URL check, password policy, tokens, file signature and polyglot detection, CSV formula injection.

## Findings

| # | Area | Finding | Severity | Status |
|---|---|---|---|---|
| 1 | Exports | Admin list exports only required View permission | Medium | **Fixed** – exports now require `Module.Export` |
| 2 | ID verification | Admin verification looked for different document names than the customer upload form, so users could never become verified | Medium (functional) | **Fixed** |
| 3 | Uploads | No image re-encoding / metadata stripping, no AV scanning | Medium | Open – mitigated by signature checks, script-marker rejection, storage outside web root, `.bin` names, `nosniff`, served via controller. Add AV on the uploads folder |
| 4 | Payments | Deposits are captured (not pre-authorised) | Low | Accepted – documented |
| 5 | Sessions | Changed staff display name not refreshed until next login | Low | Accepted |
| 6 | Setup | If SQL Server is briefly unreachable, `/setup` may show its form; creating an admin still requires the one-time code and the database | Low | Accepted |
| 7 | Dependencies | Package versions were pinned without a live vulnerability feed (NuGet blocked here) | Info | Run `dotnet list package --vulnerable --include-transitive` on first restore |

## Controls confirmed in code

| Requirement | Implementation |
|---|---|
| SQL injection | ADO.NET parameters everywhere; sorting/filtering from allow-lists; 22 interpolated SQL strings reviewed — no user input |
| XSS | Razor encoding; CMS HTML sanitised by allow-list on save and render; CSP `script-src 'self'`; no inline scripts |
| CSRF | Global `AutoValidateAntiforgeryToken`; all POST forms carry tokens (0 missing); webhook authenticated by HMAC instead |
| Broken access control / IDOR | Policies per area; `[RequirePermission]` on all 181 admin actions; portal queries filtered by the signed-in user id; private files checked per owner/booking party/permission |
| Authentication | BCrypt (12); lockout; rate limits; generic errors; hashed single-use tokens; staff password expiry and IP allow-list; no default admin |
| Sessions / Back button | Server-side sessions validated each request; revocation on logout/password change/suspension; `no-store` on signed-in pages; back-forward cache reload |
| Uploads | Magic-byte type detection; script/PDF-JS rejection; random names; outside web root; size limit; no executable types possible |
| Shell / command execution | None in the application |
| Security headers | CSP, X-Content-Type-Options, X-Frame-Options, Referrer-Policy, Permissions-Policy, COOP, HSTS (non-Development) |
| Error handling | Friendly error pages; details only in logs; database outage page renders without the database |
| Payments | Webhook HMAC + timestamp tolerance + event de-duplication; amount/currency verification; server-side session lookup; never trusts redirects; idempotent refunds; second approval for large refunds |
| Secrets | None in source or ZIP; settings secrets and IBANs encrypted with Data Protection; masked in UI; full IBAN decrypted only for the audited payout batch export |
| Audit | Append-only audit log and financial ledgers (triggers); settings history; security events |

## Recommendations before go-live

1. Independent penetration test.
2. AV scanning of uploads; consider adding image re-encoding.
3. Run the dependency vulnerability check and keep packages patched monthly.
4. Enable the admin IP allow-list and review staff roles quarterly.
5. Monitor `SecurityEvents` (failed logins, access denied, invalid webhook signatures, payment mismatches).
