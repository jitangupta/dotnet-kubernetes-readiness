# Audit checklist

How to check any .NET service before it moves to Kubernetes. Checks marked **any** apply to every language. Checks marked **.NET** depend on how .NET works.

| # | Check | Applies to | How to check | What goes wrong without it |
|---|---|---|---|---|
| 1 | Environment variables override `appsettings.json` | .NET | Look for extra `AddJsonFile` calls. Set a variable and read the setting back. | Settings on the Deployment are ignored, with no error |
| 2 | Secrets come from outside the image | any | Search the repo and the image for `Password=`, keys and tokens | Anyone who can pull the image has the password |
| 3 | Shared and service-specific secrets are separate | any | List the vault. Check which service reads which secret. | One service starts with another's secrets, or everything is copied everywhere |
| 4 | Runs on Linux | .NET | Look for `net4x` targets, IIS modules, the registry, `System.Drawing`, `C:\` paths and wrong letter case in file names | Builds on Windows, crashes in the container |
| 5 | Small, non-root image | any | `docker image inspect`, then look at user, size and contents | Slow deployments and more to attack |
| 6 | Liveness checks only the process | any | Stop the database and count restarts | A database outage restarts every healthy pod |
| 7 | Deep health check exists, and no probe uses it | any | Call it with one dependency stopped | Nobody knows which dependency is down |
| 8 | Logs go to the console as JSON | any | `kubectl logs` | Logs are lost when the pod is deleted |
| 9 | One trace ID across services | any | Follow one request through every service it touches | Each failed request takes hours to trace |
| 10 | No sessions in memory | any | Run 3 pods and refresh a logged-in page | Carts and sessions disappear at random |
| 11 | Data Protection keys are shared | .NET | Look for `PersistKeysTo...` | Users are logged out at random and after every deployment |
| 12 | Uploads do not go to the local disk | any | Search for `File.Write`, `SaveAs` and `wwwroot/uploads` | Files are missing on other pods and gone after a restart |
| 13 | Background jobs are safe with several pods | any | Run 3 pods and count emails or invoices | Customers get everything three times |
| 14 | Deployments do not fail requests | any | Restart the pods under load and count errors | A few customers see an error on every release |
| 15 | CPU and memory requests, and a memory limit | any | `kubectl describe pod`, QoS class | One pod can take down a whole node |
| 16 | Database migrations run once, before the rollout | any | Look for `Database.Migrate()` in startup | Three pods migrate the same database at the same time |
| 17 | Calls to other services have a timeout shorter than the shutdown time | any | Search for `HttpClient` without a `Timeout`. The .NET default is 100 seconds. | A slow service piles up requests, and a deployment cuts them off halfway |

This repo demonstrates checks 1 to 3, 5 to 11, 13 to 15 and 17. Checks 4, 12 and 16 are in the list because real apps often fail them, but the sample app does not include them.

A CI pipeline and a container registry are also part of a full audit. This repo leaves them out.
