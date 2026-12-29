# Sample audit report

What a client receives after an audit. This one describes the `step-00-before` version of the sample app. The measurements come from running the scripts in [`demo/`](../demo).

**Application:** `orders-api` and `payments-api`, .NET 10, SQL Server
**Question:** can this run on Kubernetes with three copies of each service?

## Answer

**Not yet.** It starts and looks healthy, but customers would be logged out at random and get duplicate emails, and a short database outage would restart every pod. None of the fixes needs a redesign.

## Findings, in the order to fix them

| Priority | Finding | Evidence | Fix | Step |
|---|---|---|---|---|
| **Critical** | Database password is inside the image | Readable in `/app/appsettings.json` | Load it from Key Vault or a Secret, then **change the password** | [2](https://github.com/jitangupta/dotnet-kubernetes-readiness/commit/step-02-secrets) |
| **Critical** | Login and cart only work on one pod | 30 requests after login: logged out 20 times, cart missing 16 times | Keep sessions and Data Protection keys in Redis | [6](https://github.com/jitangupta/dotnet-kubernetes-readiness/commit/step-06-shared-state) |
| **Critical** | Every pod sends the same email | 30 orders produced 89 emails | Claim each order in the database before sending | [7](https://github.com/jitangupta/dotnet-kubernetes-readiness/commit/step-07-background-jobs) |
| **High** | A database outage restarts the app | 60 seconds without SQL Server caused 13 restarts | Separate the liveness, readiness and deep checks | [4](https://github.com/jitangupta/dotnet-kubernetes-readiness/commit/step-04-health-checks) |
| **High** | Orders fail during a deployment | 8 of 200 orders failed during one deployment | Add a readiness probe, a `preStop` pause and a short connection lifetime | [4](https://github.com/jitangupta/dotnet-kubernetes-readiness/commit/step-04-health-checks), [8](https://github.com/jitangupta/dotnet-kubernetes-readiness/commit/step-08-graceful-shutdown) |
| **High** | Environment variables are ignored | Set `EUR`, app still used `USD` | Remove the second `AddJsonFile` call | [1](https://github.com/jitangupta/dotnet-kubernetes-readiness/commit/step-01-config-order) |
| **Medium** | No usable logs | `kubectl logs` shows 0 lines | JSON logs to the console, with a trace ID | [5](https://github.com/jitangupta/dotnet-kubernetes-readiness/commit/step-05-logging) |
| **Medium** | Runs as root and ships the SDK | 963 MB image, user `root` | Multi-stage build on a chiseled image | [3](https://github.com/jitangupta/dotnet-kubernetes-readiness/commit/step-03-dockerfile) |
| **Medium** | No resource requests or limits | Each pod assumed it could use the node's full 6 GB | Set requests and a memory limit | [9](https://github.com/jitangupta/dotnet-kubernetes-readiness/commit/step-09-resources) |

## Not fixed, and worth knowing

- **The app signs in as `sa`.** Each service should have its own database user with only the rights it needs.
- **SQL traffic uses `TrustServerCertificate=true`.** Turn that off in production.
- **Redis is now a dependency of login.** Use a managed Redis with persistence. If the keys are lost, every user is logged out.
- **An email can still be sent twice** if a pod crashes between sending it and saving that it was sent. Giving the email provider the order ID as an idempotency key closes that gap.
- **A failed payment leaves an unpaid order behind.** That was there before, and Kubernetes does not change it, but the business should decide how to handle it.

## Not checked

CI pipeline, container registry, network policies, ingress and TLS, autoscaling, backups, and load beyond a few requests per second.
