# Graceful shutdown

When a new version rolls out, or the app scales in, old copies are stopped. A graceful shutdown means each copy stops taking new requests and finishes the ones it has before it exits.

It does not help when the machine itself disappears, for example in a power cut or a hardware failure. For that you need several copies on different nodes, and clients that can handle a failed request.

## What Kubernetes does

These two things start at the same time when a pod is deleted:

| Traffic | Container |
|---|---|
| The pod is removed from the Service. Every node has to hear about it, so requests can still arrive for a few seconds. | 1. `preStop` runs. |
| | 2. When it finishes, process 1 gets `SIGTERM`. .NET stops listening and finishes its requests, for 30 seconds by default. |
| | 3. If the container is still running when `terminationGracePeriodSeconds` is over, it gets `SIGKILL`. |

The grace period includes the `preStop` time. In [`orders-api.yaml`](../k8s/orders-api.yaml) that is a 10-second pause, plus up to 30 seconds for .NET, within a limit of 45.

`SIGTERM` goes to process 1 only. Use `ENTRYPOINT ["dotnet", "Orders.Api.dll"]`, as in the [Dockerfile](../src/Orders.Api/Dockerfile). With `ENTRYPOINT dotnet Orders.Api.dll`, process 1 can be a shell that does not pass the signal on.

## Other platforms

| | Kubernetes | Azure Container Apps | ECS on Fargate, behind a load balancer |
|---|---|---|---|
| Pause before the signal | `preStop` | No `preStop` | The task leaves the load balancer first, then gets the signal |
| Signal | `SIGTERM` | `SIGTERM` | `SIGTERM`, unless the image sets another one |
| Time until `SIGKILL` | 30 seconds by default | 30 seconds by default | 30 seconds by default, 120 at most |
| Setting | `terminationGracePeriodSeconds` | `terminationGracePeriodSeconds` | `stopTimeout` |

Fargate Spot is different: a task is not guaranteed to leave the load balancer before it stops.

Sources: [Kubernetes](https://kubernetes.io/docs/concepts/workloads/pods/pod-lifecycle/#pod-termination), [Container Apps](https://learn.microsoft.com/en-us/azure/container-apps/application-lifecycle-management), [ECS task lifecycle](https://docs.aws.amazon.com/AmazonECS/latest/developerguide/task-lifecycle-explanation.html), [ECS task settings](https://docs.aws.amazon.com/AmazonECS/latest/developerguide/task_definition_parameters.html)
