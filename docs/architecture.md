# Architecture

How the deployed site fits together in Azure, per environment. This is the living overview: update it in the same pull request as any change to `infra/` that adds, removes or reconnects a resource. The decisions behind it are in [ADR 0004](adr/ADR-0004-azure-container-apps-hosting.md) and [ADR 0010](adr/ADR-0010-azure-environment-design.md). The trust boundaries for the lead form are in [threat model 0001](threat-models/0001-lead-form.md), and for the environment and delivery path in [threat model 0002](threat-models/0002-azure-environment.md).

## Runtime view (one environment)

Solid lines are declared in `infra/UmbracoSample.Infra` today. Dashed elements are planned but not declared yet.

```mermaid
flowchart LR
    visitor([Visitor browser])
    editor([Editor browser])

    subgraph edge["Edge (planned, Phase 5)"]
        fd["Front Door Standard<br/>WAF, HSTS, cache"]
    end

    subgraph rg["Resource group per environment (dev, prod)"]
        subgraph vnet["Virtual network"]
            subgraph cae["Apps subnet: Container Apps environment<br/>peer-to-peer TLS"]
                app["Container App: site<br/>Umbraco 17 on .NET 10<br/>image pinned by digest"]
                job["Container Apps job: database user<br/>same image, run by up (ADR 0017)"]
                stub["Container App: MAP stub (dev only)<br/>same image, internal ingress,<br/>keeps nothing (ADR 0022)"]
            end
        end
        id["User-assigned<br/>managed identity"]
        sql[("Azure SQL serverless<br/>Entra-only auth")]
        blob[("Storage: private<br/>media container, soft delete 7 / 30 days<br/>Data Protection key ring")]
        kv["Key Vault<br/>RBAC<br/>key-ring wrapping key"]
        ai["Application Insights<br/>+ Log Analytics"]
        budget["Consumption budget<br/>80% / 100% alerts"]
        uptime["Availability test and alert<br/>/health/ready, 3 regions<br/>(declared for prod, not deployed)"]
    end

    map["Marketing automation<br/>platform API (planned, D4)"]

    visitor -. HTTPS .-> fd
    editor -. HTTPS .-> fd
    fd -. "HTTPS to ingress,<br/>TLS to container" .-> app
    app -- runs as --> id
    cae -- "Microsoft.Sql service endpoint;<br/>SQL VNet rule admits only this subnet" --> sql
    id -- "Entra token" --> sql
    job -- "deployer's short-lived token;<br/>creates the site's user" --> sql
    id -- "Blob Data Contributor" --> blob
    id -- "Secrets User" --> kv
    kv -- "admin password, imaging key<br/>(Key Vault references)" --> app
    id -- "Metrics Publisher" --> ai
    app -. "HTTPS, lead form" .-> map
    app -- "dev: HTTPS, lead form" --> stub

    classDef planned stroke-dasharray: 5 5
    class fd,map planned
```

Until the edge exists, the Container App's own HTTPS ingress is the entry point. In dev, a stack can bind custom hostnames on that ingress, each with a free managed certificate, from its `hostnames` setting; their DNS records are kept by hand outside Azure (ADR 0024; threat model 0002, R5). The lead form is on in dev only, posting to the MAP stub inside the environment; the owner accepted the missing edge for dev only (ADR 0022; threat model 0001, R2).

## Delivery view

```mermaid
flowchart LR
    dev([Contributor or agent]) -- pull request --> gh["GitHub: main<br/>rulesets require CI"]
    gh -- "CI: validate, integration,<br/>image, e2e, CodeQL" --> img["Container image<br/>by digest, with SBOM"]
    gh -- "infra workflow:<br/>mock tests, preview" --> pulumi["Pulumi Cloud<br/>stack state"]
    img -- "deploy-dev: pulumi up<br/>by digest, then smoke test" --> pulumi
    owner([Owner]) -- "pulumi up<br/>(prod, owner only)" --> pulumi
    pulumi -- declares --> azure["Azure resource groups"]
```

CD deploys dev from `main` after every gate and the publish (ADR 0013); no agent runs `pulumi up` directly, and prod is deployed only by the owner. Locally, `make run` starts the same site with SQL Server in containers through Aspire (ADR 0002, ADR 0012), with no Azure resources.
