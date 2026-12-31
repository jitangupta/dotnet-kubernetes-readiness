# Is your .NET app ready for Kubernetes?

This repo takes two small .NET 10 services that work fine on one server, runs three copies of each on Kubernetes, and shows what breaks. Then it fixes the problems one commit at a time.

Every "before" and "after" below was measured by a script in [`demo/`](demo), and you can run them yourself.

| | Check | Before | After | Fix |
|---|---|---|---|---|
| 1 | Change a setting with an environment variable | Ignored | Used | [commit](https://github.com/jitangupta/dotnet-kubernetes-readiness/commit/61e236ade46d) |
| 2 | Look for the database password in the image | Found | Not there | [commit](https://github.com/jitangupta/dotnet-kubernetes-readiness/commit/eaebb02fab1c) |
| 3 | Inspect the image | 963 MB, root, includes the SDK | 174 MB, non-root, no SDK | [commit](https://github.com/jitangupta/dotnet-kubernetes-readiness/commit/ca6e8e004c96) |
| 4 | Stop the database for 60 seconds | 13 container restarts | 0 restarts, and the deep check names SQL Server | [commit](https://github.com/jitangupta/dotnet-kubernetes-readiness/commit/909f125cef1e) |
| 5 | Deploy while customers are ordering | 8 of 200 orders failed | 0 of 244 failed | [commit](https://github.com/jitangupta/dotnet-kubernetes-readiness/commit/d73c0a2d1e4b) |
| 6 | Find one order in the logs of both services | No logs at all | One trace ID finds it | [commit](https://github.com/jitangupta/dotnet-kubernetes-readiness/commit/6f9ea26a0e67) |
| 7 | Log in, then make 30 requests | Logged out 20 times | 0 times | [commit](https://github.com/jitangupta/dotnet-kubernetes-readiness/commit/c1d952ff6e80) |
| 8 | Ask .NET how much memory it can use | 6,017 MB, the whole node | 192 MB, its real share | [commit](https://github.com/jitangupta/dotnet-kubernetes-readiness/commit/32d271fe72ef) |
| 9 | Place 30 orders, count the emails | 89 emails | 30 emails | [commit](https://github.com/jitangupta/dotnet-kubernetes-readiness/commit/91a7466b9ef2) |

The numbers for checks 4, 5, 7 and 9 change a little from run to run.

- **[Recording runbook](recording/RUNBOOK.md):** the nine audits in video order, with every command
- **[Audit checklist](docs/audit-checklist.md):** 17 checks you can use on your own app, and which ones also apply outside .NET

## Run it

You need Docker with about 6 GB of memory, [kind](https://kind.sigs.k8s.io), kubectl, git and bash. On Windows, use WSL or Git Bash. You do not need the .NET SDK or a cloud account.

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
./scripts/deploy.sh step-05-logging && ./demo/07-shared-state.sh       # fails
./scripts/deploy.sh step-06-shared-state && ./demo/07-shared-state.sh  # passes
```

The numbers in step names follow the commit history. The numbers in `demo/` follow the table above and the video, so from 5 on they differ.

`deploy.sh` accepts any step name from [`scripts/steps.txt`](scripts/steps.txt), or any commit, and leaves your working files alone. The scripts only touch the `kind-k8s-readiness` cluster, never the one you have selected in kubectl.

## Compare before and after

To show both versions side by side, run them in two clusters. Docker needs about 6 GB of memory, and ports 8080 and 8090 must be free.

```bash
./scripts/compare-up.sh               # shop-before (step-00-before) and shop-after (current commit)

source scripts/use.sh before          # in the first terminal, http://localhost:8090
source scripts/use.sh after           # in the second terminal, http://localhost:8080
version                               # what is running in this terminal's cluster

./scripts/compare-down.sh             # deletes both, and no other cluster
```

`use.sh` works in bash and zsh and adds a BEFORE or AFTER label to the prompt. Every script you run in that terminal then uses that cluster, and `kc` is `kubectl` for it. For the single-cluster steps above, open a new terminal.

## How it fits together

```mermaid
flowchart LR
    customer([Customer]) --> orders[orders-api<br/>3 pods]
    orders --> payments[payments-api<br/>3 pods]
    orders --> sql[(SQL Server)]
    payments --> sql
    orders -. "sessions and cookie keys<br/>(from step-06-shared-state)" .-> redis[(Redis)]
```

`orders-api` handles login, the cart, orders and a background job that emails confirmations. The code that both services share, such as Key Vault, health checks and logging, is in `src/Shop.Defaults`.

## Three details that are easy to miss

**The deep health check must not be a liveness probe.** If it is, Kubernetes answers a database outage by restarting your app over and over. The deep check is for people and dashboards. It is only served on port 8081, next to `/metrics`, and no Service exposes that port. Every 30 seconds the same checks are also published as the Prometheus metric `aspnetcore_healthcheck_status`.

**A `preStop` pause was not enough for zero failed orders.** `orders-api` kept a pooled connection to `payments-api` pods that were about to stop, and 1 of 5,593 orders failed when I restarted it six times under load. Limiting how long a connection lives (`PooledConnectionLifetime`) fixed it: 0 of 10,653 orders failed in the same test.

**A Key Vault prefix is not a security boundary.** Secrets are named `shared--...` and `orders-api--...` so that each service loads only its own. But an identity that can read the vault can read all of it. Services that must not see each other's secrets need separate vaults.

## Settings and environment variables

Empty values in `appsettings.json` are the ones each environment has to supply. In an environment variable, `:` becomes `__`.

| Setting | Environment variable | Used by |
|---|---|---|
| `KeyVault:Uri` | `KeyVault__Uri` | both, optional |
| `ConnectionStrings:Shop` | `ConnectionStrings__Shop` | both |
| `Redis:ConnectionString` | `Redis__ConnectionString` | `orders-api` |
| `Payments:BaseUrl` | `Payments__BaseUrl` | `orders-api`, only if `payments-api` has another address |
| `Payments:TimeoutSeconds` | `Payments__TimeoutSeconds` | `orders-api`, 5 by default. Keep it well under 30. |
| `LogOutput` | `LogOutput` | both. Keep it `Console` in containers. Set it to `File` on a VM for daily files. |
| `LogFilePath` | `LogFilePath` | both, only when `LogOutput` is `File`. For example `/var/log/shop/orders-api-.log`. |

To run the images with Docker Desktop and without Key Vault, first make SQL Server and Redis reachable. With the kind cluster running, use one terminal for each:

```bash
kubectl --context kind-k8s-readiness port-forward svc/sqlserver 1433:1433
kubectl --context kind-k8s-readiness port-forward svc/redis 6379:6379
```

Then build and start both services. Replace `<password>` with the `MSSQL_SA_PASSWORD` value from `infra/dependencies.yaml`:

```bash
docker build -t payments-api:local -f src/Payments.Api/Dockerfile src
docker build -t orders-api:local -f src/Orders.Api/Dockerfile src
docker network create shop

docker run -d --name payments-api --network shop -e "ConnectionStrings__Shop=Server=host.docker.internal,1433;Database=Shop;User Id=sa;Password=<password>;TrustServerCertificate=true;Connect Timeout=3" payments-api:local

docker run -d --name orders-api --network shop -p 5080:8080 -e "ConnectionStrings__Shop=Server=host.docker.internal,1433;Database=Shop;User Id=sa;Password=<password>;TrustServerCertificate=true;Connect Timeout=3" -e "Redis__ConnectionString=host.docker.internal:6379" -e "Payments__BaseUrl=http://payments-api:8080" orders-api:local
```

To use Key Vault instead, store the connection strings there and pass the vault address. A container has no workload identity, so it also needs a service principal. `-e` without a value copies the variable from your terminal, which keeps the secret out of the command:

```bash
docker run -d --name payments-api --network shop -e "KeyVault__Uri=https://<vault-name>.vault.azure.net/" -e AZURE_TENANT_ID -e AZURE_CLIENT_ID -e AZURE_CLIENT_SECRET payments-api:local
```

## Using Key Vault on AKS

The kind demo uses a Kubernetes Secret, because there is no Key Vault to connect to. On AKS:

1. Create one vault per environment and add secrets such as `shared--ConnectionStrings--Shop`.
2. Give each service's workload identity the **Key Vault Secrets User** role.
3. Set `KeyVault__Uri` on the Deployment and remove `envFrom`.

The last source wins: `appsettings.json` and `appsettings.{Environment}.json`, then environment variables, then shared secrets, then the service's own secrets.

Key Vault is never used in Development. `dotnet run` uses that environment and reads local values from `appsettings.Development.json`, which is kept out of the image.

The loading order is covered by [unit tests](tests/Shop.Defaults.Tests) that run the real Azure configuration provider against a fake vault. It has **not** been tested against a live vault yet.

## What this does not cover

- CI pipeline and container registry
- Ingress, TLS, network policies, autoscaling and backups
- .NET Framework apps, which have to move to modern .NET before they can use these Linux images

The passwords in this repo are throwaway demo values. The `/demo/*` endpoints and the login without a password exist only so the scripts can measure the app.

---

Built by [Jitan Gupta](https://jitangupta.com).
