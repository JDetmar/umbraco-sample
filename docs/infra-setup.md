# Infrastructure setup (owner checklist)

These steps need the owner: they create cloud identities, store a secret and change repository settings, which agents may not do (CLAUDE.md). Nothing here directly deploys anything. After the owner enables CD, eligible `main` revisions deploy to dev; prod deployment remains an explicit owner action.

## Prerequisite: the Pulumi CLI

The `pulumi` commands below, `make infra-preview`, `make infra-dns-records` and `make infra-stack-init` need the Pulumi CLI 3.275.0, the version every Pulumi job in CI pins with `pulumi-version`.
`make infra-preview` also needs the Azure CLI, signed in with `az login` (section 5).
`make infra-test` does not: it runs the program against mocks with the .NET SDK alone.
Install that version with Pulumi's script, then check it:

```sh
curl -fsSL https://get.pulumi.com | sh -s -- --version 3.275.0
pulumi version   # v3.275.0
```

When CI moves to a new version, the workflows, this page, CLAUDE.md and the dependency register change together; a policy test fails while they differ.

## 1. Pulumi Cloud

**OIDC subjects in this guide.** This repository uses GitHub's immutable OIDC subjects (`gh api repos/<owner>/umbraco-sample/actions/oidc/customization/sub` shows `use_immutable_subject: true`), so tokens carry numeric IDs: `repo:<owner>@<owner id>/umbraco-sample@<repository id>:environment:<name>`. Get the two IDs with `gh api repos/<owner>/umbraco-sample --jq '"\(.owner.id) \(.id)"'`. A federated credential or Pulumi policy written as `repo:<owner>/umbraco-sample:...` never matches, and Azure's sign-in fails with AADSTS700213, which quotes the subject GitHub actually sent.

1. Create the stacks from `infra/UmbracoSample.Infra`: `pulumi stack init <org>/umbraco-sample/dev` (and `prod` later).
2. Set the stack's values. **This repository is public**, and `pulumi config set` writes to the committed `Pulumi.<stack>.yaml`. So everything that is a credential or identifies you or your tenant is set with `--secret`: the file then holds only ciphertext that only your Pulumi Cloud stack can decrypt, and a policy test fails if a plain email or group lands there.
   ```sh
   cd infra/UmbracoSample.Infra
   pulumi config set --secret budgetContactEmail <your address> --stack dev
   pulumi config set --secret adminEmail <your address> --stack dev            # first back-office login
   pulumi config set --secret umbracoAdminPassword --stack dev                 # prompts; changed after first sign-in
   openssl rand -base64 64 | tr -d '\n' | pulumi config set --secret imagingHmacKey --stack dev
   ```
   Lifetimes: the admin password is used only by the first install; change it in the back office after first sign-in and treat the Key Vault copy as stale (rotate it with `config set` and `up` if it may have leaked). Rotate the imaging key yearly or on suspected exposure; rotating it invalidates cached image URLs. Rotate the key-ring wrapping key (`dataprotection` in Key Vault) on the same cadence by making a new version in Key Vault; on suspected exposure, follow ADR 0021, which also revokes the existing Data Protection keys.
   Set the day content governance starts on the stack, in the form yyyy-MM-dd; it is plain configuration, not a secret: `pulumi config set governanceStartDate <yyyy-MM-dd> --stack prod`.
   Until it is set, the Content governance health check reports an error for every site and gives no page a due date (ADR 0018).
   The dev stacks have theirs committed.
3. Create an Entra security group for SQL administration (you, and later anyone else who administers the database), and set it, also as secrets:
   ```sh
   pulumi config set --secret sqlAdminGroupName <group display name> --stack dev
   pulumi config set --secret sqlAdminGroupObjectId <group object id> --stack dev
   ```
4. Check before committing: `git diff infra/UmbracoSample.Infra/Pulumi.dev.yaml` should show only `secure:` values for these keys. Commit the file through a pull request so CI previews use the same config.
5. Make the GHCR package public once CI first publishes it from main (GitHub, your profile, Packages, umbraco-sample, Package settings, Change visibility). New packages start private, and a public package lets Container Apps pull without a stored registry credential. Dev takes its image from CD (section 4); for prod, set the digest from the main CI run's summary: `pulumi config set image ghcr.io/<owner>/umbraco-sample@sha256:<digest> --stack prod`.
6. Let CI sign in with OIDC instead of a stored token. In Pulumi Cloud, Settings, OIDC Issuers, register `https://token.actions.githubusercontent.com`; `pulumi/auth-actions` requests the audience `urn:pulumi:org:<your Pulumi organization>`, so the issuer must accept that audience and add one policy: allow **personal** tokens for your Pulumi user when `sub` equals `repo:<owner>@<owner id>/umbraco-sample@<repository id>:environment:infra-preview`. Until section 4 adds a second policy, nothing else can get a token; each token lasts about two hours. The workflows ask for a personal token because organization and team tokens need a paid organization plan (an individual account fails with "Org tokens are not supported for non enterprise organizations"); on an individual account `PULUMI_ORG` is your Pulumi user name. With a paid plan, a team token for a team with access to only this project's stacks is narrower: switch `requested-token-type` and `scope` in `infra.yml` and `ci.yml` to match.

## 2. Azure

1. Create an app registration (or user-assigned identity) for CI previews.
2. Add a federated credential for GitHub Actions: issuer `https://token.actions.githubusercontent.com`, subject `repo:<owner>@<owner id>/umbraco-sample@<repository id>:environment:infra-preview`.
3. Grant it **Reader** on the subscription (or on the resource group once it exists). Preview needs only read access: the stack reads no keys. Do not grant Contributor until deploys are designed.

## 3. GitHub repository

1. Create an environment named `infra-preview`, restricted to the `main` branch, with yourself as a required reviewer. The workflow previews only `main` or a manual run, because preview decrypts stack secrets; the environment rules enforce that even if the workflow changes.
2. Add repository secrets `AZURE_TENANT_ID` and `AZURE_SUBSCRIPTION_ID`, then repository variables `AZURE_CLIENT_ID`, `PULUMI_ORG`, and finally `PULUMI_PREVIEW_ENABLED=true`.
   The two IDs are not credentials, but they are secrets here because Actions logs are public.
   GitHub masks a secret everywhere in a log, while a variable's value is printed in step headers, and a tenant ID resolves to the tenant's name and default domain.
   Store both in lowercase, as Azure prints them, because masking matches exact text.
   A policy test keeps them out of `vars`.
   The client IDs stay variables: `azure/login` masks its client ID, and an app's client ID does not name its tenant.

## 4. CD for dev (once; ADR 0013)

After this, a `main` revision that passes all gates deploys dev by digest and is smoke-tested, provided it is still the head of `main` when the deploy job runs. You no longer run `up` for dev. Read threat model 0002, R4, first: these steps create the standing deploy identity it describes, and its rights reach any prod stack in the same subscription and Pulumi organization.

Do not set `CD_DEV_ENABLED` until the owner-approved amendment to the `CLAUDE.md` delegation envelope, allowing merges to `main` to deploy dev, has been merged to `main`.

1. **Deploy identity.** Create a second app registration (separate from the preview's Reader identity), with a federated credential: issuer `https://token.actions.githubusercontent.com`, subject `repo:<owner>@<owner id>/umbraco-sample@<repository id>:environment:dev`.
2. **Its Azure roles**, on the subscription: **Contributor**, and **Role Based Access Control Administrator** with the condition "allow assigning only" Key Vault Secrets User, Storage Blob Data Contributor, Monitoring Metrics Publisher and Key Vault Crypto Service Encryption User (the four roles the stack grants the site; the last wraps the shared Data Protection key ring, ADR 0021). An existing deploy identity needs the fourth role added to its condition before the first deploy that includes the key ring.
3. **SQL.** Add the deploy identity to the SQL administrator group, so the database user step can run. Use a group that administers dev only.
4. **Pulumi Cloud.** In the OIDC issuer from section 1, step 6, add a second policy: personal tokens for your Pulumi user when `sub` equals `repo:<owner>@<owner id>/umbraco-sample@<repository id>:environment:dev`.
5. **GitHub.** Create an environment named `dev`, restricted to the `main` branch, with no required reviewer (merging to `main` is the approval).
   Add the repository secrets `AZURE_TENANT_ID` and `AZURE_SUBSCRIPTION_ID` if section 3 has not, in lowercase (see section 3, step 2 for why they are secrets).
   Add the repository variable `AZURE_DEPLOY_CLIENT_ID` (the deploy identity's client ID), then `CD_DEV_ENABLED=true`.
6. **Check.** The next push to `main` runs `deploy (dev, pulumi up)` after `publish`; its log shows the operations Pulumi ran (not a property diff, because Actions logs are public and a diff prints the sign-in name of whoever created or last changed a resource; ADR 0014), a wait of up to 10 minutes until the revision running the new image is ready and the only active one, and then the smoke test against it. For a full diff, open the update in Pulumi Cloud, or run `make infra-preview STACK=dev` locally.
7. **Daily dev check (accepted by the owner on 2026-11-26 under DEV-017).** `dev-check.yml` runs every day at 06:23 UTC, and on demand, once you set the repository variable `DEV_CHECK_ENABLED=true` as well as `CD_DEV_ENABLED`. It uses the same `dev` environment and identity, but only reads: it gets the stack's outputs, refreshes a preview against the image dev runs (`siteImage`) with `expect-no-changes`, so a change made outside Pulumi fails the run, and smoke-tests `siteUrl`. It needs one successful deploy after the `siteImage` output was added. GitHub emails a scheduled run's failure to the user who last changed the schedule, which after a merge may not be you, so run it once by hand (Actions, dev-check, Run workflow) and check that you are notified. If a run overlaps a deploy it can report changes; re-run it.
8. **Weekly restore test (ADR 0019).** `restore-test.yml` runs every Monday at 07:17 UTC, and on demand, once `CD_DEV_ENABLED` is set. It restores the dev database as of an hour earlier to `umbraco-restore-test`, checks the copy from the database user job inside the network, deletes it and writes the restore time to the run summary. It needs one deploy after the `database` and `databaseUserJob` stack outputs were added. Run it once by hand (Actions, restore-test, Run workflow) so GitHub sends you its failure emails. If a run fails before cleanup, the next run deletes the copy first.

**Dev content.** Dev imports every uSync group at each start, including the seed home page shipped in the image, so content edited in the dev backoffice is replaced at the next restart. Change dev content by committing it under `src/UmbracoSample.Flagship/uSync/v17`. Other environments import settings only.

**If the smoke test fails**, the new revision stays; nothing rolls back by itself. Fix forward with a new pull request, or open the last good run in Actions and re-run its `deploy (dev, pulumi up)` job. A re-run deploys only while its commit is the head of `main`, so to roll back past a newer commit, revert that commit instead.

Dev's stack file pins no image: CD passes the digest it just published as `SITE_IMAGE`. To run `up` locally anyway, set `SITE_IMAGE="$(scripts/published-image.sh)"` first.

## 5. Check

- Run the `infra` workflow manually (Actions, infra, Run workflow). The preview job should sign in with OIDC and show the planned resources for `dev`.
- Locally: `make infra-preview STACK=dev` after `az login` and `pulumi login`.

## Before the first `pulumi up`

- Read [threat model 0002](threat-models/0002-azure-environment.md) and decide its open risks.

- Accept ADR 0010, or record the changes you want.
- Merge the site's Blob storage and Application Insights wiring (pull request 29) and let main publish an image that includes it.

## The first `pulumi up` (owner only; dev's later deploys come from CD)

1. `pulumi up --stack dev`. The first run waits two minutes after granting the site's Key Vault access, so the app's first revision can read its secrets.
2. `up` creates the site's database user itself (resource `site-database-user`, script `infra/UmbracoSample.Infra/scripts/run-database-user-job.sh`, ADR 0017). Azure has no API for contained database users, and SQL admits only the apps subnet, so the script starts the `<name>-db-user` Container Apps job in that subnet with a short-lived SQL token of yours, and the job runs the `UmbracoSample.Infra.DatabaseUser` tool from the site image. Run `up` signed in to `az` as a member of the SQL administrator group. No firewall rule is opened. It is idempotent, rebinds the user if the site identity was replaced, and runs again only if the database, the identity or the job is replaced. It and the one-time Key Vault wait are bash commands, so run `up` from macOS, Linux or WSL. If it fails, the job's console logs are in Log Analytics; fix the cause and run `up` again. The site keeps restarting until the user exists; if the revision gave up meanwhile, restart it: `az containerapp revision restart -n <app> -g <resource group> --revision <latest revision>`.
   Under CD the deploy identity does this step; it needs only its SQL administrator group membership.
   Manual fallback, as a member of the SQL administrator group in the portal query editor (accept its offer to add your IP, and delete that rule afterwards), with the `siteIdentity` output as the name:
   ```sql
   CREATE USER [umbraco-sample-dev-id] FROM EXTERNAL PROVIDER;
   ALTER ROLE db_owner ADD MEMBER [umbraco-sample-dev-id];
   ```
3. Open the `siteUrl` output, sign in with `adminEmail` and the admin password, and change the password.


## Custom hostnames in dev (ADR 0024)

Dev has no edge, so a site's hostnames are bound on its Container App, each with a free managed certificate. The DNS records are added by hand in the owner's DNS zone (threat model 0002, R5). Everything else is in the deploy.

1. Set the stack's hostnames as a config secret, so the domain stays out of committed files, and commit the encrypted value: `pulumi config set --secret hostnames www.sample.example.org --stack dev` (comma-separated; subdomains only, at most five, each with its own first label). Pulumi warns on each run that it reads this secret as plain text: the hostnames decide how many resources are declared, and they are public once live.
2. `make infra-dns-records STACK=dev` prints the two records per hostname: a CNAME to the app's own address and an `asuid.<hostname>` TXT record holding the environment's verification ID. It needs the stack to have been deployed once with this version of the infrastructure. In Cloudflare, set each CNAME to **DNS only (grey cloud)**: the proxy blocks the managed certificate and would put a shared cache in front of the sites.
3. Deploy (CD does on merge). The deploy checks both records of every hostname against a public resolver and stops, naming each missing record, before it changes the app. Then it adds each hostname with binding disabled, issues its managed certificate, and binds it (scripts `check-dns-records.sh`, `certificate-state.sh` and `bind-hostname.sh` under `infra/UmbracoSample.Infra/scripts`). Later deploys declare the binding on the app themselves.

With hostnames set, the app's host filter (`AllowedHosts`) admits only those hostnames and the app's own address, and the health probes send the app's own address as their `Host`. The host reads the hostnames as `Site__Hostnames__0`, `Site__Hostnames__1` and so on. The records stay valid unless the Container Apps environment is recreated. To retire a hostname, remove it from the config, deploy, then delete both of its records. If a certificate fails to issue (the deploy says so), fix its CNAME, delete the certificate (`az containerapp env certificate delete -g <resource group> -n <environment> --certificate <name>`), run `pulumi refresh --stack dev`, and deploy again.

**A second dev stack** for the multi-site host: `make infra-stack-init STACK=sites-dev` creates it in Pulumi Cloud with the slug `sites`, copies the shared settings from `dev` as config secrets, and generates its admin password and imaging key. Review and commit `Pulumi.sites-dev.yaml`. It never runs `up`: CD deploys the stack only after the owner names it in the `CLAUDE.md` delegation envelope and ADR 0013, re-checks R4 in threat model 0002, and gives the go for its first `up` (ADR 0024).

To turn on its CD once you give that go, set the repository variable `CD_SITES_DEV_ENABLED=true`, then re-run the latest `main` CI run (or merge). Its first `sites-dev` leg creates the stack's resources and then stops at the DNS check, as designed, because the stack sets `hostnames` and their records cannot exist before the app does; the dev leg is not affected. Run `make infra-dns-records STACK=sites-dev`, add the records in Cloudflare (DNS only), and re-run the leg: it binds the hostnames and smoke-tests the app's own address. From then on every merge deploys both stacks. The daily dev check reports `sites-dev` as failed ("no siteImage output") until that leg has passed once.
