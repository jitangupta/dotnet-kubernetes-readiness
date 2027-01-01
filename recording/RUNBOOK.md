# Recording runbook

Nine audits, in video order. Everything on camera is a normal `git`, `docker`, `kubectl`, `curl` or SQL command.

| | BEFORE | AFTER |
|---|---|---|
| Cluster | `shop-before` | `shop-after` |
| Address | `localhost:8090` | `localhost:8080` |
| Code | First commit, `5041f3e` | Latest commit |

The port decides which cluster gets a request. 8090 always goes to BEFORE and 8080 always goes to AFTER, so one request never reaches both.

## Setup, off camera

Use WSL. Create both clusters. This takes about 6 minutes the first time:

```bash
./scripts/compare-up.sh
```

Open two terminals and give each one a short name for its own cluster:

```bash
alias k='kubectl --context kind-shop-before'     # left terminal, BEFORE
alias k='kubectl --context kind-shop-after'      # right terminal, AFTER
```

Check what is running in each:

```bash
k get deployments -o wide
```

From here on, "both" means: run it in the left terminal and in the right terminal.

To deploy a new commit to AFTER without creating the clusters again:

```bash
TAG=$(git rev-parse --short HEAD)
docker build -t orders-api:$TAG -f src/Orders.Api/Dockerfile src
docker build -t payments-api:$TAG -f src/Payments.Api/Dockerfile src
kind load docker-image orders-api:$TAG payments-api:$TAG --name shop-after

sed "s/IMAGE_TAG/$TAG/" k8s/payments-api.yaml | kubectl --context kind-shop-after apply -f -
sed "s/IMAGE_TAG/$TAG/" k8s/orders-api.yaml | kubectl --context kind-shop-after apply -f -
```

After a rollout, wait about 15 seconds before you call the app. Old pods keep answering while they shut down.

## Audit 1: Environment variables

Show the old and the new code:

```bash
git diff 5041f3e HEAD -- src/Orders.Api/Program.cs
```

In the old code, `appsettings.json` is loaded again after `CreateBuilder`, so the file wins over environment variables. The new order is files, then environment variables, then Key Vault. The last one wins.

How a value is passed with Docker, to show only:

```bash
docker run -e Store__Currency=EUR ...
```

In Kubernetes, in both:

```bash
k set env deployment/orders-api Store__Currency=EUR
k rollout status deployment/orders-api
```

```bash
curl localhost:8090/demo/currency     # BEFORE: USD, ignored
curl localhost:8080/demo/currency     # AFTER:  EUR, used
```

Undo it in both:

```bash
k set env deployment/orders-api Store__Currency-
```

## Audit 2: Key Vault

### Once, off camera

Create the dummy secrets:

```bash
az login
VAULT=kv-dotnet-audit
RG=rg-dotnet-audit
VAULT_ID=$(az keyvault show --name $VAULT --resource-group $RG --query id -o tsv)

# Lets you write secrets. Wait a few minutes for it to take effect.
az role assignment create --role "Key Vault Secrets Officer" \
  --assignee "$(az ad signed-in-user show --query id -o tsv)" --scope "$VAULT_ID"

az keyvault secret set --vault-name $VAULT --name shared--Demo--ApiKey --value "key-from-key-vault" -o none
az keyvault secret set --vault-name $VAULT --name orders-api--Demo--Message --value "message from Key Vault" -o none
az keyvault secret set --vault-name $VAULT --name payments-api--Demo--Message --value "only for payments-api" -o none
```

A kind cluster has no Azure identity, so create one that can only read secrets, and store it in AFTER:

```bash
read -r -d '' APP_ID APP_SECRET TENANT_ID <<< "$(az ad sp create-for-rbac --name sp-dotnet-audit \
  --role 'Key Vault Secrets User' --scopes "$VAULT_ID" --query '[appId,password,tenant]' -o tsv)"

kubectl --context kind-shop-after create secret generic azure-identity \
  --from-literal=AZURE_CLIENT_ID="$APP_ID" \
  --from-literal=AZURE_CLIENT_SECRET="$APP_SECRET" \
  --from-literal=AZURE_TENANT_ID="$TENANT_ID"
unset APP_SECRET
```

### On camera, in AFTER

Show the line that adds Key Vault, then the code behind it:

```bash
git diff 5041f3e HEAD -- src/Orders.Api/Program.cs
cat src/Shop.Defaults/KeyVaultConfiguration.cs
```

First, the values from the file:

```bash
curl localhost:8080/demo/secret
```

```json
[{"setting":"Demo:ApiKey","value":"default-key","source":"appsettings.json"},
 {"setting":"Demo:Message","value":"default message","source":"appsettings.json"}]
```

Now turn on Key Vault. In `k8s/orders-api.yaml`, change one value:

```yaml
            - name: KeyVault__Uri
              value: "https://kv-dotnet-audit.vault.azure.net/"
```

Deploy the file. `IMAGE_TAG` in it is replaced with the latest commit:

```bash
sed "s/IMAGE_TAG/$(git rev-parse --short HEAD)/" k8s/orders-api.yaml | k apply -f -
k rollout status deployment/orders-api
curl localhost:8080/demo/secret
```

```json
[{"setting":"Demo:ApiKey","value":"key-from-key-vault","source":"Key Vault"},
 {"setting":"Demo:Message","value":"message from Key Vault","source":"Key Vault"}]
```

- `shared--` secrets go to every service, `orders-api--` secrets only to `orders-api`. The `payments-api--` secret is not loaded here.
- Secrets are read when the app starts. After changing one, run `k rollout restart deployment/orders-api`.
- If the rollout hangs, run `k logs -l app=orders-api --tail=20`. The old pods keep serving.
- The old image does not have `/demo/secret`, so this audit runs in AFTER only.
- The database password in these clusters still comes from a Kubernetes Secret. Say so.

Turn it off again:

```bash
git restore k8s/orders-api.yaml
sed "s/IMAGE_TAG/$(git rev-parse --short HEAD)/" k8s/orders-api.yaml | k apply -f -
```

## Audit 3: Docker image

```bash
git diff 5041f3e HEAD -- src/Orders.Api/Dockerfile
docker images orders-api
```

About 1.4 GB before and 255 MB after. The README says 963 MB and 174 MB, because it counts the unpacked files. Use one or the other.

```bash
before=orders-api:5041f3e
after=orders-api:$(git rev-parse --short HEAD)

docker image inspect -f 'user: {{.Config.User}}' $before $after    # empty means root
docker run --rm --entrypoint dotnet $before --list-sdks            # prints the SDK
docker run --rm --entrypoint dotnet $after --list-sdks             # prints nothing
```

Show that both are running, in both:

```bash
k get pods
k exec deployment/orders-api -- whoami     # BEFORE: root. AFTER: fails, there is no such program
```

More examples: [docs/docker-images.md](../docs/docker-images.md)

## Audit 4: Health checks

Both versions have a health check. The old one also checks the database, and Kubernetes uses it as the liveness probe:

```bash
git show 5041f3e:src/Orders.Api/Program.cs | grep -A 12 'MapGet("/health"'
```

Stop the database, in both, and watch:

```bash
k scale statefulset/sqlserver --replicas=0
k get pods -w
```

- BEFORE: after about 50 seconds every API pod restarts, and keeps restarting.
- AFTER: 0 restarts.

Press Ctrl+C, then show the reason in BEFORE:

```bash
k describe pod -l app=orders-api | grep -i liveness
```

In AFTER, the deep check names the broken dependency. No probe uses it. It is for people, and the same result goes to metrics:

```bash
k port-forward deployment/orders-api 8081:8081     # AFTER, leave it running
curl localhost:8081/health/deep                    # from another terminal
```

Start the database again, in both. Wait until all pods are ready before the next audit:

```bash
k scale statefulset/sqlserver --replicas=1
k get pods -w
```

More: [docs/health-checks.md](../docs/health-checks.md)

## Audit 5: Graceful shutdown

The idea: send orders without a break, and restart the app while they are arriving. That is what every deployment does.

Do one cluster at a time, because the load changes the numbers. You need two terminals for the same cluster.

**BEFORE.** In a spare terminal, send 400 orders, 8 at a time, to port 8090:

```bash
seq 400 | xargs -P8 -I{} curl -s -m 15 -o /dev/null -w '%{http_code}\n' \
  -H 'Content-Type: application/json' -d '{"product":"book","amount":10}' \
  localhost:8090/orders | sort | uniq -c
```

About 3 seconds later, in the left terminal:

```bash
k rollout restart deployment/orders-api deployment/payments-api
```

The restart goes to BEFORE only, because `k` in this terminal is `shop-before`. The counts appear when all orders are done, in under a minute.

**AFTER.** The same, with port 8080 and the right terminal:

```bash
seq 400 | xargs -P8 -I{} curl -s -m 15 -o /dev/null -w '%{http_code}\n' \
  -H 'Content-Type: application/json' -d '{"product":"book","amount":10}' \
  localhost:8080/orders | sort | uniq -c
```

```bash
k rollout restart deployment/orders-api deployment/payments-api
```

| | Tested result |
|---|---|
| BEFORE | 389 × `200`, 11 × `000` |
| AFTER | 400 × `200` |

`000` means the connection failed, so that customer got no answer. The number changes from run to run. If BEFORE shows no failures, run it again.

Then show the fix. `preStop` keeps the pod serving for 10 seconds while Kubernetes stops sending it traffic:

```bash
git diff 5041f3e HEAD -- k8s/orders-api.yaml
```

Other platforms: [docs/graceful-shutdown.md](../docs/graceful-shutdown.md)

## Audit 6: Logging

Place one order in each:

```bash
curl -i -H 'Content-Type: application/json' -d '{"product":"book","amount":10}' localhost:8090/orders
curl -i -H 'Content-Type: application/json' -d '{"product":"book","amount":10}' localhost:8080/orders
```

Read the logs, in both:

```bash
k logs -l app=orders-api --tail=3
```

- BEFORE: nothing. The log is a file inside the container, and it is gone when the container is replaced:

  ```bash
  k exec deployment/orders-api -- ls -l logs
  ```

- AFTER: JSON lines. Copy the `X-Trace-Id` from the order response, and find the same order in both services:

  ```bash
  k logs -l app=orders-api --tail=-1 | grep <trace-id>
  k logs -l app=payments-api --tail=-1 | grep <trace-id>
  ```

## Audit 7: Sessions and login keys

"Log in" is one API call, `POST /login`. The app answers with a login cookie, and `curl -c` saves it to a file. `GET /me` with that cookie returns your name, or 401 if the pod does not accept the cookie. Each cluster gets its own cookie file.

**BEFORE.** Log in once, then ask "who am I?" 10 times:

```bash
curl -c before.txt -H 'Content-Type: application/json' -d '{"userName":"asha"}' localhost:8090/login

for i in $(seq 10); do curl -s -o /dev/null -w '%{http_code} ' -b before.txt localhost:8090/me; done; echo
```

A mix of `200` and `401`: logged in on one pod, logged out on the others.

**AFTER.** The same on port 8080:

```bash
curl -c after.txt -H 'Content-Type: application/json' -d '{"userName":"asha"}' localhost:8080/login

for i in $(seq 10); do curl -s -o /dev/null -w '%{http_code} ' -b after.txt localhost:8080/me; done; echo
```

Only `200`.

**Optional, and it explains the problem well:** in BEFORE, use one pod, as on a single server.

```bash
k scale deployment/orders-api --replicas=1
k get pods -l app=orders-api      # wait until one is left
```

Log in and run the loop again: only `200`. Then scale up and run only the loop. The `401`s are back:

```bash
k scale deployment/orders-api --replicas=3
k rollout status deployment/orders-api
```

Each old pod protects the cookie with its own key, so the other pods cannot read it. Now the keys and the session are in Redis:

```bash
cat src/Orders.Api/SharedState.cs
rm before.txt after.txt
```

## Audit 8: CPU and memory

Show `resources` in `k8s/orders-api.yaml`: a CPU request, no CPU limit, and a memory request and limit. Then compare, in both:

```bash
k describe pod -l app=orders-api | grep -E 'QoS|memory:'
```

BEFORE has no limit (`BestEffort`). AFTER has one (`Burstable`).

In AFTER, give the app less memory than it needs:

```bash
k set resources deployment/orders-api --limits=memory=20Mi --requests=memory=20Mi
k get pods -l app=orders-api -w
```

The new pod shows `OOMKilled`, then `CrashLoopBackOff`. Press Ctrl+C and show the reason:

```bash
k describe pod -l app=orders-api | grep -A 2 'Last State'      # OOMKilled, exit code 137
```

The three old pods still run, because `maxUnavailable: 0` keeps them until the new one is ready. Orders still work:

```bash
curl -H 'Content-Type: application/json' -d '{"product":"book","amount":10}' localhost:8080/orders
```

Give the memory back:

```bash
k set resources deployment/orders-api --limits=memory=256Mi --requests=memory=128Mi
k rollout status deployment/orders-api
```

Say that in real life the limit is usually fine at first, and the app grows into it, for example through a memory leak. The result is the same: Kubernetes kills the container and restarts it.

Use 20Mi. At 40Mi the new pods started, replaced the old ones, and then died, so orders failed.

## Audit 9: Background jobs

There is no message queue in this repo. The `Orders` table is the queue: a job in every pod looks for paid orders that have no confirmation email yet.

No real email is sent. The app waits 300 ms, adds a row to the `SentEmails` table and writes a log line. In AFTER the log line goes to the console. In BEFORE it goes to the file inside the container. So count the rows, which works the same in both.

Place 10 orders at the same moment in each cluster:

```bash
seq 10 | xargs -P10 -I{} curl -s -H 'Content-Type: application/json' -d '{"product":"queue-demo","amount":10}' localhost:8090/orders
seq 10 | xargs -P10 -I{} curl -s -H 'Content-Type: application/json' -d '{"product":"queue-demo","amount":10}' localhost:8080/orders
```

Open a SQL prompt, in both:

```bash
k exec -it sqlserver-0 -- bash -c '/opt/mssql-tools18/bin/sqlcmd -C -S localhost -U sa -P "$MSSQL_SA_PASSWORD" -d Shop'
```

Count the emails for each order. `GO` runs the query, and `exit` leaves the prompt:

```sql
SELECT o.Id, COUNT(e.Id) AS Emails FROM Orders o LEFT JOIN SentEmails e ON e.OrderId = o.Id WHERE o.Product = 'queue-demo' GROUP BY o.Id;
GO
```

Right after ordering, the counts are 0. After about 20 seconds:

- BEFORE: most orders have 2 or 3 emails, because several pods took the same order.
- AFTER: every order has exactly 1.

In AFTER, show when each order was claimed and when its email was sent:

```sql
SELECT Id, PaidAt, ConfirmationClaimedAt, ConfirmationSentAt FROM Orders WHERE Product = 'queue-demo';
GO
```

And which pod sent which email:

```bash
k logs -l app=orders-api --prefix --tail=-1 | grep 'Confirmation email sent' | tail -10 | cut -c1-60
```

To record it again, use another product name, so old orders are not counted.

Then show the fix. The new code finds and claims an order in one SQL statement:

```bash
git diff 5041f3e HEAD -- src/Orders.Api/OrderStore.cs
```

| Where the work comes from | What stops two pods taking the same item | You still need |
|---|---|---|
| A SQL table, or a timer in every pod | Your code: an atomic claim with a time limit | An idempotent handler |
| Azure Service Bus | The broker: a message lock | An idempotent handler |
| Amazon SQS | The broker: a visibility timeout | An idempotent handler |

## Clean up

```bash
./scripts/compare-down.sh                                        # deletes shop-before and shop-after only
az ad sp delete --id "$(az ad sp list --display-name sp-dotnet-audit --query '[0].appId' -o tsv)"
```
