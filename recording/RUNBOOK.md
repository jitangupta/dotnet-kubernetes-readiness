# Recording runbook

Nine audits, in video order. The left terminal is BEFORE and the right terminal is AFTER.

| Audit | Topic | Format | Windows |
|---|---|---|---|
| 1 | Environment variables | Code | One, no cluster |
| 2 | Key Vault | Code | One, no cluster |
| 3 | Docker image | Demo | One, Docker images only |
| 4 | Health checks | Demo | Both, at the same time |
| 5 | Graceful shutdown | Demo | Both, one at a time |
| 6 | Logging | Simple output | Both |
| 7 | Sessions and login keys | Demo | Both |
| 8 | CPU and memory, OOM kill | Demo | AFTER only |
| 9 | Background jobs | Code | One |

## Before you record

Commit first. `compare-up.sh` deploys the last commit to AFTER.

```bash
./scripts/compare-up.sh
```

Then prepare each terminal and check that it shows the right version:

```bash
source scripts/use.sh before && version     # left:  step-00-before
source scripts/use.sh after && version      # right: your last commit
```

**Start every audit that uses a cluster with `version` in each window you use.** It proves on camera which code is running.

### What can run at the same time

| Demos | Both windows at once? | Why |
|---|---|---|
| 1, 2, 3, 4, 6, 7, 8 | Yes | The result does not depend on speed. In 4, the number of restarts changes from run to run. |
| 5 | No | It sends orders as fast as it can, so a second run changes the numbers |
| 9 | No | Duplicate emails depend on timing, so load changes the count |
| `oom-kill.sh` | AFTER only | BEFORE has no memory limit |

Do not run anything else while 5 or 9 is running, including the other window.

## Audit 1: Environment variables

Show the old code. The second `AddJsonFile` runs after `CreateBuilder` has loaded the environment variables, so the file wins:

```bash
git show 5041f3e:src/Orders.Api/Program.cs | head -20
```

Then open `src/Orders.Api/Program.cs`. The order is files, then environment variables, then Key Vault. The last one wins.

The same setting, passed with `docker -e`:

```bash
before=orders-api:5041f3e
after=orders-api:$(git rev-parse --short HEAD)

# The new version keeps its login keys in Redis, so it needs one. Run this part off camera.
docker network create env-demo
docker run -d --name env-redis --network env-demo redis:7-alpine

docker run -d --name env-before -p 5081:8080 -e Store__Currency=EUR $before
docker run -d --name env-after  -p 5082:8080 -e Store__Currency=EUR --network env-demo -e Redis__ConnectionString=env-redis:6379 $after
curl localhost:5081/demo/currency; echo    # USD, ignored
curl localhost:5082/demo/currency; echo    # EUR, used
docker rm -f env-before env-after env-redis && docker network rm env-demo
```

Wait about 10 seconds before the `curl` commands. There is no database here, so do not show the container logs.

In Kubernetes, show `env` and `envFrom` in `k8s/orders-api.yaml`. A `:` in a setting name becomes `__`.

## Audit 2: Key Vault

| Show | Say |
|---|---|
| `src/Shop.Defaults/KeyVaultConfiguration.cs` | Added last, so its secrets win. Skipped in Development. |
| `src/Shop.Defaults/PrefixSecretManager.cs` | `shared--ConnectionStrings--Shop` becomes `ConnectionStrings:Shop` |
| `src/Orders.Api/appsettings.Development.json` | Local defaults. Kept out of the image. |

The same pattern works on AWS with another configuration provider. Local defaults plus a vault for deployed environments is a preference, and teams differ.

Be clear on camera that the clusters use a Kubernetes Secret. The Key Vault code has unit tests but has not run against a live vault.

## Audit 3: Docker image

Docker images only, no cluster. Open the old and the new Dockerfile:

```bash
git show 5041f3e:src/Orders.Api/Dockerfile
cat src/Orders.Api/Dockerfile
```

Set `before` and `after` as in audit 1, then compare:

```bash
docker images orders-api                                          # size
docker image inspect -f 'user: {{.Config.User}}' $before $after   # empty means root
docker run --rm --entrypoint dotnet $before --list-sdks           # prints the SDK
docker run --rm --entrypoint dotnet $after --list-sdks            # prints nothing
docker run --rm --entrypoint sh $after                            # fails: there is no shell
```

`docker images` can show a larger size than the 963 MB and 174 MB in the README, which are the unpacked files. Use one or the other on screen.

Point to [docs/docker-images.md](../docs/docker-images.md) for more: chiseled images, Alpine and Debian, private NuGet feeds, and credentials in CI.

## Audit 4: Health checks

Both windows, at the same time:

```bash
version
./demo/04-health-checks.sh
```

- BEFORE: Kubernetes restarts healthy containers, because the liveness probe checks the database.
- AFTER: 0 restarts, and `/health/deep` names SQL Server.

Where health checks are used:

| Platform | Is the app stuck? | Can it take traffic? |
|---|---|---|
| Kubernetes | Liveness probe, restarts the container | Readiness probe, stops traffic to the pod |
| Azure Container Apps | Liveness probe | Readiness probe |
| ECS on Fargate | `healthCheck` in the task definition | Load balancer health check |
| A load balancer in front of VMs | Not its job | Health check, stops traffic to the VM |

More: [docs/health-checks.md](../docs/health-checks.md)

## Audit 5: Graceful shutdown

BEFORE first. When it has finished, AFTER:

```bash
version
./demo/05-graceful-shutdown.sh
```

- BEFORE: some orders fail.
- AFTER: 0 fail.

Show `preStop` and `terminationGracePeriodSeconds` in `k8s/orders-api.yaml`, then the platform table in [docs/graceful-shutdown.md](../docs/graceful-shutdown.md).

## Audit 6: Logging

Both windows:

```bash
version
./demo/06-logging.sh
kc logs deployment/orders-api --tail=3
```

- BEFORE: `kubectl logs` is empty, because the app writes to a file inside the container.
- AFTER: JSON lines, and one trace ID finds the order in both services.

## Audit 7: Sessions and login keys

Both windows:

```bash
version
./demo/07-shared-state.sh
```

To show it by hand, log in and then make 10 requests. `mktemp` gives each window its own cookie file. This matters because cookies ignore the port, so both clusters count as the same site, `localhost`. For the same reason, do not use two tabs of one browser.

```bash
cookies=$(mktemp)
curl -s -c "$cookies" -H 'Content-Type: application/json' -d '{"userName":"asha"}' "$URL/login"
for i in 1 2 3 4 5 6 7 8 9 10; do curl -s -o /dev/null -w '%{http_code} ' -b "$cookies" "$URL/me"; done; echo
rm "$cookies"
```

- BEFORE: a mix of 200 and 401.
- AFTER: only 200.

Open `src/Orders.Api/SharedState.cs`. The session and the keys that protect the login cookie are both in Redis. Without the keys, users would still be logged out.

## Audit 8: CPU, memory and an OOM kill

AFTER only:

```bash
version
./demo/08-resources.sh
./demo/oom-kill.sh
```

`oom-kill.sh` lowers the memory limit of `orders-api` to 20Mi, so the new pod cannot start. It shows `OOMKilled` and exit code 137, places an order to show that the old pods still work, and puts the limit back.

Worth saying: a limit that is only a little too low is worse. At 40Mi the new pods passed their readiness check, replaced the old ones, and then died, so orders failed.

Show `resources` in `k8s/orders-api.yaml`: a CPU request, no CPU limit, and a memory request and limit.

## Audit 9: Background jobs

Code only. Show the old version, where every pod reads the same list:

```bash
git show 5041f3e:src/Orders.Api/ConfirmationEmailJob.cs
```

Then open `ClaimNextUnconfirmedAsync` in `src/Orders.Api/OrderStore.cs`. It finds and claims an order in one statement.

| Where the work comes from | What stops two pods taking the same item | You still need |
|---|---|---|
| A SQL table, or a timer in every pod | Your code: an atomic claim with a time limit | An idempotent handler |
| Azure Service Bus | The broker: a message lock | An idempotent handler |
| Amazon SQS | The broker: a visibility timeout | An idempotent handler |

If you want numbers as well, run `./demo/09-background-jobs.sh` in one window at a time.

## With one cluster

If two clusters are too much for the machine, record all the BEFORE clips first, then all the AFTER clips. Do not source `use.sh`. Without it, the scripts use the `k8s-readiness` cluster on port 8080.

```bash
./scripts/compare-down.sh                # frees the memory and port 8080
./scripts/setup.sh
./scripts/deploy.sh step-00-before       # then record BEFORE: audits 4, 5, 6 and 7
./scripts/deploy.sh                      # then record AFTER: audits 4 to 8
```

`version`, `kc` and `$URL` come from `use.sh`, so use these instead:

```bash
URL=http://localhost:8080
kubectl --context kind-k8s-readiness get deployments -o wide    # shows the image tags
kubectl --context kind-k8s-readiness logs deployment/orders-api --tail=3
```

## When you are done

```bash
./scripts/compare-down.sh                # deletes shop-before and shop-after only
```
