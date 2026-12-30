# Health checks: questions and answers

The code is in [`HealthEndpoints.cs`](../src/Shop.Defaults/HealthEndpoints.cs). Both services use it.

**In short:** restart a pod only when a restart can fix the problem. A broken database is not fixed by restarting the app, so no probe checks the database.

- [What is required, and what is optional?](#what-is-required-and-what-is-optional)
- [Are health checks only for Kubernetes?](#are-health-checks-only-for-kubernetes)
- [Why both live and ready?](#why-both-live-and-ready)
- [Should a service restart when an upstream fails?](#should-a-service-restart-when-an-upstream-fails)
- [What should the app do instead?](#what-should-the-app-do-instead)
- [What is the deep check for?](#what-is-the-deep-check-for)
- [How often do the dependency checks run?](#how-often-do-the-dependency-checks-run)
- [Failures are already logged. Why publish them as well?](#failures-are-already-logged-why-publish-them-as-well)
- [Why is the deep check on a private port?](#why-is-the-deep-check-on-a-private-port)
- [Why do health checks run before the session code?](#why-do-health-checks-run-before-the-session-code)

## What is required, and what is optional?

| Part | Port | Used by | Needed? |
|---|---|---|---|
| `/health/live` | 8080 | Startup and liveness probes | Yes |
| `/health/ready` | 8080 | Readiness probe | Yes |
| `/health/deep` | 8081 | A person who wants a live answer | Optional |
| `/metrics` | 8081 | Prometheus | Only if you have Prometheus and alerts |

For a small app, `live` and `ready` are enough. The rest pays off when several teams or services share dependencies and someone is on call.

## Are health checks only for Kubernetes?

No. Load balancers, Azure App Service, Docker `HEALTHCHECK` and uptime monitors use them too.

Kubernetes does not strictly require them, but without them it only notices when the process exits. It would miss a frozen app, and could send traffic before the app is ready.

## Why both live and ready?

Kubernetes reacts differently when each one fails:

| Endpoint | Question | If it fails |
|---|---|---|
| `/health/live` | Is the process stuck? | Restarts the container |
| `/health/ready` | Can this pod take traffic now? | Stops sending traffic, no restart |

In this repo both run the same empty check, so one would work today. Keeping both means you can later add something like "cache still loading" to `ready` without causing restarts.

## Should a service restart when an upstream fails?

No. Restarting `orders-api` does not fix SQL Server, and it can make things worse:

1. SQL Server goes down, so the liveness check fails on every pod at once.
2. Kubernetes restarts them all. Requests in progress are dropped, and features that did not need SQL go down too.
3. The pods keep failing and go into `CrashLoopBackOff`, where the wait between restarts grows to as long as 5 minutes. The app can stay down after SQL is back.
4. When SQL recovers, all the pods reconnect at once and can overload it again.

| Term | Meaning |
|---|---|
| **Cascading failure** | One failure spreads to healthy services |
| **Restart storm** | Many pods restart at once, over and over (steps 2 and 3) |
| **Thundering herd** | Many clients hit a recovering service at the same moment (step 4) |

A shared dependency does not belong in the readiness check either. It would take every pod out of traffic at once.

A restart does help when the process itself is broken, such as a deadlock.

## What should the app do instead?

Stay up and handle the failure:

- **Timeouts**, so requests fail quickly instead of piling up
- **Retries with increasing, randomized delays**, for short glitches
- **A circuit breaker**, which stops calling a failing service for a while
- **A fallback or a clear error**, such as a 503, while everything else keeps working
- **An alert**, so a person fixes the real cause

**In this repo**, the call from `orders-api` to `payments-api` has a 5-second timeout, set in `Payments:TimeoutSeconds`. The `HttpClient` default is 100 seconds, longer than the 45 seconds a pod gets to shut down, so a deployment could cut an order off halfway.

A circuit breaker is a good next step with high traffic or many upstream services. This demo has one such call, so the timeout is enough.

**Do not simply add retries to payments:** if a payment succeeded but the reply was lost, a retry could charge the customer twice. That needs an idempotency key, which lets `payments-api` recognize a repeated request.

## What is the deep check for?

It names the dependency that is down. It returns 503 if any check is unhealthy:

```json
{"sql":"Unhealthy","redis":"Unhealthy","payments-api":"Healthy"}
```

In the cluster, forward the port and open `http://localhost:8081/health/deep`:

```bash
kubectl --context kind-k8s-readiness port-forward deployment/orders-api 8081:8081
```

With `dotnet run`, use port 5090 for `orders-api` and 5091 for `payments-api`.

## How often do the dependency checks run?

Every 30 seconds in each pod. Prometheus does not call `/health/deep`:

1. Each pod runs the checks and stores the results in the metric `aspnetcore_healthcheck_status`: 1 is healthy, 0.5 is degraded, 0 is unhealthy.
2. Prometheus reads `/metrics` on its own schedule.
3. Prometheus evaluates the alert rules, and Alertmanager sends the notifications.

The manifests carry `prometheus.io/scrape` annotations, which work only if your Prometheus is configured to read them. The Prometheus Operator needs a `PodMonitor` instead.

## Failures are already logged. Why publish them as well?

Logs can be collected and alerted on too. The metric gives a simple up or down state per dependency, which is easier to graph and alert on. It still leaves gaps:

- **Short or partial failures.** A check every 30 seconds can miss a 10-second outage, or 5% of requests failing. Alert on real request error rate and latency first, and use dependency status to find the cause.
- **A dead app reports nothing.** Also alert when Prometheus cannot reach the pods (`up == 0`) or the metric is missing (`absent(...)`).
- **Shallow checks.** `SELECT 1` can pass while real queries fail, and the payments check only shows that `payments-api` is running.
- **Duplicate alerts.** Every pod reports the same outage, so group them. If services share one Prometheus, also group by your service label:

```
max by (name) (aspnetcore_healthcheck_status) == 0     # for: 2m
```

## Why is the deep check on a private port?

It shows your dependencies, and each call puts load on them. Port 8081 is not in any Kubernetes Service, so it cannot be reached from outside the cluster by accident. Other pods can still reach it by pod IP. Add a NetworkPolicy to block that.

The code compares the port of the connection. `RequireHost` would compare the `Host` header, which a caller can fake.

## Why do health checks run before the session code?

The session and login cookie code needs encryption keys from Redis. When it ran first, `/health/live` on `orders-api` returned 500 while Redis was down, although the endpoint itself checks nothing. A pod that started during a Redis outage could have been restarted over and over.

Check the order of the middleware in your own app: an empty liveness check can still fail because of code that runs before it. [`HealthEndpointsTests.cs`](../tests/Shop.Defaults.Tests/HealthEndpointsTests.cs) covers this case.
