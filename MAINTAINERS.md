# Maintenance

Bot Factory is maintained by the **Center for Public Intelligence (CPI)**. This document explains who maintains the repository and how reports about it are handled, including the reports from the automated quality and security scans that run on the code after it is published (for example, the scans of the IDB Code for Development catalog).

## Maintainers

| Name | Role | Responsibilities |
|---|---|---|
| Rainier Mallol | Maintainer | Reviews and approves pull requests, publishes releases and handles scan reports. |
| José Ant. Cid Troncoso | Maintainer | Reviews and approves pull requests, publishes releases and handles scan reports. |
| Melissa Muñoz | Contact | Receives general inquiries and security reports at `melissa@publicintelligence.ai`. |

Two maintainers share review and release duties, so maintenance does not depend on a single person.

## Response times

| Report | Who handles it | Response |
|---|---|---|
| Pull requests and issues | Maintainers | Initial review or triage within 30 days. |
| Security vulnerabilities | Contact and maintainers | Acknowledgment within 30 business days, following [SECURITY.md](SECURITY.md). |
| Reports from automated quality and security scans (for example, SonarQube Cloud and GitGuardian) | Maintainers | Triage within 30 days. An exposed secret is revoked as soon as it is confirmed. |

## How scan reports are handled

1. **Receive.** Reports arrive at the contact address or to the maintainers directly.
2. **Triage.** A maintainer classifies each finding as a security vulnerability, an exposed secret, a bug, a code-quality issue or a false positive.
3. **Fix.** Fixes are made on a branch from `development` and merged through a pull request reviewed by a maintainer, with the automated tests passing.
4. **Release.** The fix reaches `master` in the next approved release and is recorded in [CHANGELOG.md](CHANGELOG.md).
5. **Reply.** The maintainers reply to whoever sent the report with the fix, or with the reason a finding is a false positive.

## Contact

- General inquiries: Melissa Muñoz, `melissa@publicintelligence.ai`
- Security reports: see [SECURITY.md](SECURITY.md)
- Contributions: see [CONTRIBUTING.md](CONTRIBUTING.md)
