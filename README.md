# Is your .NET app ready for Kubernetes?

This repo takes two small .NET 10 services that work fine on one server, runs three copies of each on Kubernetes, and shows what breaks. Then it fixes the problems one commit at a time.

Every "before" and "after" below was measured by a script in [`demo/`](demo), and you can run them yourself.

| | Check | Before | After | Fix |
|---|---|---|---|---|
| 1 | Change a setting with an environment variable | Ignored | Used | [commit](https://github.com/jitangupta/dotnet-kubernetes-readiness/commit/step-01-config-order) |
| 2 | Look for the database password in the image | Found | Not there | [commit](https://github.com/jitangupta/dotnet-kubernetes-readiness/commit/step-02-secrets) |
| 3 | Inspect the image | 963 MB, root, includes the SDK | 174 MB, non-root, no SDK | [commit](https://github.com/jitangupta/dotnet-kubernetes-readiness/commit/step-03-dockerfile) |
| 4 | Stop the database for 60 seconds | 13 container restarts | 0 restarts, and the deep check names SQL Server | [commit](https://github.com/jitangupta/dotnet-kubernetes-readiness/commit/step-04-health-checks) |
| 5 | Find one order in the logs of both services | No logs at all | One trace ID finds it | [commit](https://github.com/jitangupta/dotnet-kubernetes-readiness/commit/step-05-logging) |
| 6 | Log in, then make 30 requests | Logged out 20 times | 0 times | [commit](https://github.com/jitangupta/dotnet-kubernetes-readiness/commit/step-06-shared-state) |
| 7 | Place 30 orders, count the emails | 89 emails | 30 emails | [commit](https://github.com/jitangupta/dotnet-kubernetes-readiness/commit/step-07-background-jobs) |
| 8 | Deploy while customers are ordering | 8 of 200 orders failed | 0 of 244 failed | [commit](https://github.com/jitangupta/dotnet-kubernetes-readiness/commit/step-08-graceful-shutdown) |
| 9 | Ask .NET how much memory it can use | 6,017 MB, the whole node | 192 MB, its real share | [commit](https://github.com/jitangupta/dotnet-kubernetes-readiness/commit/step-09-resources) |

The numbers for checks 4, 6, 7 and 8 change a little from run to run.

- **[Sample audit report](docs/audit-report.md):** what I would send a client about the "before" version
- **[Audit checklist](docs/audit-checklist.md):** 16 checks you can use on your own app, and which ones also apply outside .NET

## Run it

You need Docker with about 6 GB of memory, [kind](https://kind.sigs.k8s.io), kubectl, git and bash. On Windows, use WSL. You do not need the .NET SDK or a cloud account.

```bash
git clone https://github.com/jitangupta/dotnet-kubernetes-readiness
cd dotnet-kubernetes-readiness

./scripts/setup.sh                    # cluster, SQL Server, Redis

./scripts/deploy.sh step-00-before    # the broken version
./demo/run-all.sh                     # 0 of 9

./scripts/deploy.sh                   # the fixed version
./demo/run-all.sh                     # 9 of 9

./scripts/teardown.sh
```

A full run takes about 4 minutes. To see a single fix, deploy the steps on either side of it and run one script:

```bash
./scripts/deploy.sh step-05-logging && ./demo/06-shared-state.sh       # fails
./scripts/deploy.sh step-06-shared-state && ./demo/06-shared-state.sh  # passes
```

`deploy.sh` accepts any tag or commit and leaves your working files alone. The scripts only touch the `kind-k8s-readiness` cluster, never the one you have selected in kubectl.

## How it fits together

```mermaid
flowchart LR
    customer([Customer]) --> orders[orders-api<br/>3 pods]
    orders --> payments[payments-api<br/>3 pods]
    orders --> sql[(SQL Server)]
    payments --> sql
    orders -. "sessions and cookie keys<br/>(from step 6)" .-> redis[(Redis)]
```

`orders-api` handles login, the cart, orders and a background job that emails confirmations. The code that both services share, such as Key Vault, health checks and logging, is in `src/Shop.Defaults`.

## Three details that are easy to miss

**The deep health check must not be a liveness probe.** If it is, Kubernetes answers a database outage by restarting your app over and over. The deep check is for alerts and dashboards.

**A `preStop` pause was not enough for zero failed orders.** `orders-api` kept a pooled connection to `payments-api` pods that were about to stop, and 1 of 5,593 orders failed when I restarted it six times under load. Limiting how long a connection lives (`PooledConnectionLifetime`) fixed it: 0 of 10,653 orders failed in the same test.

**A Key Vault prefix is not a security boundary.** Secrets are named `shared--...` and `orders-api--...` so that each service loads only its own. But an identity that can read the vault can read all of it. Services that must not see each other's secrets need separate vaults.

## Using Key Vault on AKS

The kind demo uses a Kubernetes Secret, because there is no Key Vault to connect to. On AKS:

1. Create one vault per environment and add secrets such as `shared--ConnectionStrings--Shop`.
2. Give each service's workload identity the **Key Vault Secrets User** role.
3. Set `KeyVault__Uri` on the Deployment and remove `envFrom`.

The last source wins: `appsettings.json`, then shared secrets, then the service's own secrets, then environment variables.

The loading order is covered by [unit tests](tests/Shop.Defaults.Tests) that run the real Azure configuration provider against a fake vault. It has **not** been tested against a live vault yet.

## What this does not cover

- CI pipeline and container registry
- Ingress, TLS, network policies, autoscaling and backups
- .NET Framework apps, which have to move to modern .NET before they can use these Linux images

The passwords in this repo are throwaway demo values. The `/demo/*` endpoints and the login without a password exist only so the scripts can measure the app.

---

Built by [Jitan Gupta](https://jitangupta.com).
