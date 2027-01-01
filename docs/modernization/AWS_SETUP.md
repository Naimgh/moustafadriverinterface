# AWS setup (one time) and deploying

Account region: **eu-central-1 (Frankfurt)**. No access keys are created or stored anywhere: GitHub signs in to AWS
with short-lived tokens (OIDC), the Lambda signs in to the database with its own role.

## One-time steps (owner, in the AWS console)

1. **GitHub role** — CloudFormation stack `delivery-tracker-github` from `infra/bootstrap/github-deploy-role.yaml`
   (create once; *Update → Replace existing template* when this file changes). Put its `RoleArn` output in
   GitHub → Settings → Secrets and variables → Actions → Variables as `AWS_ROLE_ARN`.
2. **CDK bootstrap** — AWS CloudShell (icon `>_` at the top of the console, region Frankfurt), run once:

   ```bash
   npx --yes aws-cdk@2 bootstrap aws://$(aws sts get-caller-identity --query Account --output text)/eu-central-1
   ```

   This creates the `CDKToolkit` stack: a bucket for deploy files and the roles CloudFormation uses to deploy.
   The GitHub role may only *use* those roles; it cannot change IAM itself.

## What the GitHub role can do

| Branch | Allowed |
| --- | --- |
| `spike/*` | create, use and delete temporary Aurora DSQL clusters (P3 tests) |
| `deploy/*` | deploy the `DeliveryTracker-*` stacks through the CDK bootstrap roles, run the database setup |

## Deploy the dev environment

From the `modernization` branch (or any commit):

```bash
git push -f origin modernization:deploy/dev
```

GitHub → Actions → **Deploy dev** then: publishes the API, deploys `DeliveryTracker-dev` (Aurora DSQL, Lambda,
API Gateway, S3, CloudFront), runs `tools/DeliveryTracker.DbSetup` (tables if empty, database role `app` for the Lambda,
roles Admin/Staff) and checks the site. The address is in the run summary (`https://<id>.cloudfront.net`).

## First admin (one-time key)

A new environment has no users. To stop a stranger who finds the address from creating the first admin, the API asks
for a **one-time setup key**:

1. AWS console (Frankfurt) → **Systems Manager** → **Parameter Store** → `/delivery-tracker/dev/setup-key` →
   **Show decrypted value**. (It is created the first time the site checks whether setup is needed.)
2. Enter it on the setup screen (P5), together with the admin's name, user name and password.
3. The key is deleted as soon as the admin exists. Never share it or paste it in chat.

## What runs and what it costs (pay per use)

| Part | Idle cost |
| --- | --- |
| Aurora DSQL | storage only (< 1 GB: free tier) |
| Lambda + API Gateway | none |
| CloudFront + S3 | none (free tier) |
| CloudWatch Logs (30 days) | none at this size |

## Remove the dev environment

CloudFormation → `DeliveryTracker-dev` → Delete. Dev data is deleted with it (production will keep its database).
