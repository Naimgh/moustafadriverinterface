# AWS Cost Estimation — Delivery Tracker

Status: estimate for approval. Date: 2026-12-26. Region assumed: **eu-central-1 (Frankfurt)**. Currency: USD, excluding VAT.
Prices are list prices checked in December 2026 (sources at the end). Some Frankfurt prices are a little higher than us-east-1.
**Re-check them in the AWS Pricing Calculator before you approve.** Items marked [A] are assumptions.

---

## 1. Workload assumptions

| Item | Value | Basis |
| --- | --- | --- |
| Drivers | 10 | user |
| Orders per day | 300–400 (use 350) | user: 30–40 per driver |
| Staff users | ≤ 10, office hours, 6 days/week [A] | current app |
| API requests per order (create, status, views, search, settlement) | ~15–25 [A] | page flows |
| API requests per month | **~150,000–300,000** (expected 250,000) | 350 × 20 × 30 + dashboards |
| Avg Lambda duration × memory | 150 ms × 1 GB (arm64) [A] | to be measured |
| Data size | < 1 GB for several years | `DATABASE_DESIGN.md` §1 |
| PDF uploads | ~1–5 per day, < 1 MB each | sample files |
| Logs | < 1 GB/month at INFO, 30-day retention | [A] |

---

## 2. Monthly estimate — expected workload

| Service | Calculation | DSQL path | RDS MySQL path |
| --- | --- | --- | --- |
| Lambda (API) | 250k requests + 37,500 GB-s → inside the always-free 1M requests / 400k GB-s | $0.00 | $0.00 |
| API Gateway HTTP API | 0.25M × $1.00/M (Frankfurt slightly higher) | ~$0.30 | ~$0.30 |
| CloudFront + S3 (SPA) | always-free 1 TB / 10M requests; S3 storage < 50 MB | ~$0.00–0.10 | ~$0.00–0.10 |
| S3 uploads (private, 30-day lifecycle) | < 200 MB | ~$0.01 | ~$0.01 |
| Cognito user pool (Essentials/Lite) | ≤ 10 MAU (free up to 10,000) | $0.00 | $0.00 |
| **Aurora DSQL** | DPU [A: 50k–300k/month] at $8 per 1M after 100k free; storage < 1 GB free | **~$0–2** | — |
| **RDS for MySQL db.t4g.micro**, Single-AZ, on demand | ~730 h × ~$0.019/h | — | **~$14** |
| RDS storage gp3 20 GB + backups ≤ DB size | ~20 × ~$0.13 | — | **~$2.6** |
| VPC | S3 **gateway** endpoint (free); **no NAT, no interface endpoints** | — | $0.00 |
| CloudWatch Logs + metrics + ~5 alarms | 5 GB logs free; first 10 alarms free | ~$0.00–0.50 | ~$0.00–0.50 |
| Secrets Manager | not used (IAM auth) | $0.00 | $0.00 (IAM DB auth) or $0.40 |
| AWS Budgets | first 2 budgets free | $0.00 | $0.00 |
| KMS | AWS-managed keys | $0.00 | $0.00 |
| Route 53 (if the domain's DNS is hosted in AWS) | $0.50 per hosted zone + queries | ~$0.50 | ~$0.50 |
| ACM TLS certificate | free | $0.00 | $0.00 |
| **Total (expected)** | | **≈ $1–4 / month** | **≈ $18–20 / month** |

Domain registration is separate (~$10–15/year), whichever host you use.

---

## 3. Scenarios

| Scenario | Requests/month | DSQL path | RDS MySQL path |
| --- | --- | --- | --- |
| Low (quiet month) | 100k | ≈ $1 | ≈ $18 |
| **Expected** | 250k | **≈ $1–4** | **≈ $18–20** |
| 10× growth (100 drivers) | 2.5M | ≈ $10–25 (API GW ~$2.6, Lambda ~$3–6, DSQL ~$5–15) | ≈ $22–30 (may need db.t4g.small ≈ +$14) |

Free-tier note: since 15 July 2025, new AWS accounts get **$100 in credits plus up to $100 more** for completing
onboarding activities, on a **Free plan that lasts up to 6 months**. The "always free" allowances above
(Lambda, CloudFront, Cognito, CloudWatch basics, DSQL 100k DPU + 1 GB) continue after that. The RDS instance
is **not** always-free, so the RDS path costs ~$18–20/month once the credits are used up.

---

## 4. Main cost drivers and how we keep them low

| Driver | Control |
| --- | --- |
| Always-on database instance (RDS) | Choose DSQL if the spike passes; otherwise smallest Graviton instance, Single-AZ, 7-day backups |
| NAT Gateway (~$35+/month in Frankfurt) | **Not used.** No outbound internet from VPC Lambdas; Cognito calls run in a Lambda outside the VPC |
| Interface VPC endpoints (~$7–8 per AZ per month each) | Not used. S3 via a free gateway endpoint |
| Provisioned concurrency | Not used |
| Log volume | INFO level, no request/response bodies, 30-day retention |
| Runaway traffic or a bug loop | API Gateway throttling (e.g., 20 req/s burst 50), Lambda reserved concurrency cap (e.g., 10), Budgets alerts at $10 / $20 / $40 |
| Multi-AZ / read replicas | Not needed at this size; revisit if uptime requirements change |

---

## 5. Comparison with the current plan

| Hosting | Monthly | Notes |
| --- | --- | --- |
| Hetzner VPS (prepared in `DEPLOY.md`), current Blazor Server app | ≈ €6–8 incl. backups | Ready now; you manage the server (updates, backups) |
| AWS serverless, DSQL path | ≈ $1–4 | No servers; scales to zero; engine change to PostgreSQL |
| AWS serverless, RDS MySQL path | ≈ $18–20 | No engine change; one managed DB instance |

One-off migration effort (`MIGRATION_PLAN.md`): ≈ 47–64 dev-days (Blazor WASM) or ≈ 59–78 (React).
That cost is far larger than any hosting difference, so choose the platform for operations and growth,
not for monthly savings.

---

## 6. Sources (checked December 2026)

* AWS Lambda pricing — https://aws.amazon.com/lambda/pricing/
* Amazon API Gateway pricing — https://aws.amazon.com/api-gateway/pricing/
* Amazon Aurora DSQL pricing — https://aws.amazon.com/rds/aurora/dsql/pricing/
* Amazon RDS for MySQL pricing — https://aws.amazon.com/rds/mysql/pricing/
* Amazon Cognito pricing — https://aws.amazon.com/cognito/pricing/
* Amazon CloudFront pricing (always-free tier, flat-rate plans) — https://aws.amazon.com/cloudfront/pricing/
* Amazon S3 pricing — https://aws.amazon.com/s3/pricing/
* Amazon CloudWatch pricing — https://aws.amazon.com/cloudwatch/pricing/
* AWS PrivateLink (interface endpoint) pricing — https://aws.amazon.com/privatelink/pricing/
* Amazon VPC pricing (NAT Gateway) — https://aws.amazon.com/vpc/pricing/
* AWS Free Tier (credits and Free plan since July 2025) — https://aws.amazon.com/free/
* AWS Pricing Calculator — https://calculator.aws/
