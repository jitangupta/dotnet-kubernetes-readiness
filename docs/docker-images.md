# Docker images: questions and answers

About the Dockerfiles in [`src/Orders.Api`](../src/Orders.Api/Dockerfile) and [`src/Payments.Api`](../src/Payments.Api/Dockerfile). The final image is `mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled-extra`.

- [What is chiseled?](#what-is-chiseled)
- [What is user 1654?](#what-is-user-1654)
- [Is a non-root image smaller?](#is-a-non-root-image-smaller)
- [What is ICU?](#what-is-icu)
- [Can it reach a database, another service and Amazon Bedrock?](#can-it-reach-a-database-another-service-and-amazon-bedrock)
- [Why not Alpine or Debian?](#why-not-alpine-or-debian)
- [What changes for a private NuGet feed?](#what-changes-for-a-private-nuget-feed)
- [Where do the feed credentials go in CI?](#where-do-the-feed-credentials-go-in-ci)

## What is chiseled?

A stripped-down Ubuntu image that Microsoft publishes for .NET. It contains only what the app needs to run: no shell, no `apt`, no `curl`. It is smaller, has fewer packages to patch, and leaves an attacker less to use.

The catch: `kubectl exec -it <pod> -- sh` does not work. Use `kubectl debug` instead.

## What is user 1654?

The ID of the non-root user `app` that Microsoft builds into the .NET images. If someone breaks into the app, they do not have root inside the container.

The Dockerfile uses the number because `runAsNonRoot: true` makes Kubernetes check that the user is not root before it starts the container. It cannot tell that from a name like `app`, so it would refuse to start the pod. Chiseled images already default to this user. The `USER` line makes it explicit.

## Is a non-root image smaller?

No. `USER` is only metadata. The savings come from leaving the SDK out of the final image and from the chiseled base.

One trap: `RUN chown -R` on copied files stores them again in a new layer. Use `COPY --chown` if you need to change ownership.

## What is ICU?

International Components for Unicode, the library .NET uses for culture-specific sorting, text comparison, and date and currency formats.

Plain chiseled images leave it out and run .NET in "invariant" mode. `Microsoft.Data.SqlClient` does not support that mode, so database connections would fail. The `-extra` image adds ICU and time zone data.

## Can it reach a database, another service and Amazon Bedrock?

Yes. .NET makes these calls itself, without tools like `curl`.

| Dependency | What it needs | In `chiseled-extra`? |
|---|---|---|
| Database | `SqlClient` and ICU | Yes |
| Another service | DNS and HTTP | Yes |
| Amazon Bedrock | HTTPS: OpenSSL and public root certificates | Yes |

For Bedrock, add the `AWSSDK.BedrockRuntime` NuGet package. It is managed .NET code, so the image does not change. The rest is set up outside the image:

- **Credentials:** use an IAM role through IRSA or Pod Identity on EKS. On AKS, federate the workload identity to an AWS role. Avoid long-lived access keys.
- **Network:** the pod needs outbound access to port 443 on the Bedrock endpoint.
- **Slow calls:** a model response can take longer than the default 30-second shutdown limit in Kubernetes. You may need to raise `terminationGracePeriodSeconds`.

Chiseled does cause trouble with:

- **Windows/Kerberos login to SQL Server.** The Kerberos library is missing. SQL logins and Entra ID work.
- **An internal company certificate authority.** There is no `update-ca-certificates`, so copy in or mount a certificate bundle.
- **Code that runs other programs**, such as `bash`, `curl` or the AWS CLI.
- **NuGet packages that need extra system libraries**, such as some PDF and image tools.

## Why not Alpine or Debian?

| | Chiseled Ubuntu | Alpine | Debian |
|---|---|---|---|
| Size | Small | Small | Larger |
| Shell and package manager | No | Yes | Yes |
| C library | glibc | musl | glibc |
| Official .NET 10 image | Yes | Yes | No |

- **Alpine** is a reasonable choice and easier to debug, because it has a shell. The risk is musl: packages with native code need a musl build, and some do not have one. You would also have to add ICU and turn off invariant mode for `SqlClient`.
- **Debian** would work technically, but Microsoft stopped publishing Debian images with .NET 10. You would have to build and patch your own base image.

If one service needs extra system libraries, use the regular Ubuntu image (`aspnet:10.0-noble`) for that service only. It is larger, but it has `apt` and still uses glibc.

## What changes for a private NuGet feed?

This repo does not use one. These are the changes it would need.

**1. Add `src/nuget.config`** with the feed URL and no credentials. It goes in `src` because that is the Docker build context. `packageSourceMapping` stops a public package with the same name from replacing your private one.

```xml
<configuration>
  <packageSources>
    <clear />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
    <add key="MyFeed" value="https://pkgs.dev.azure.com/<org>/_packaging/<feed>/nuget/v3/index.json" />
  </packageSources>
  <packageSourceMapping>
    <packageSource key="nuget.org"><package pattern="*" /></packageSource>
    <packageSource key="MyFeed"><package pattern="MyCompany.*" /></packageSource>
  </packageSourceMapping>
</configuration>
```

Replace `<org>` and `<feed>`. The file is not valid XML until you do.

**2. Change the restore step in both Dockerfiles** to read the token from a build secret. The name after `NuGetPackageSourceCredentials_` must match the feed key. The publish step stays the same, because it uses `--no-restore`.

```dockerfile
COPY nuget.config .
RUN --mount=type=secret,id=nuget_token \
    NuGetPackageSourceCredentials_MyFeed="Username=any;Password=$(cat /run/secrets/nuget_token)" \
    dotnet restore Orders.Api/Orders.Api.csproj
```

**3. Pass the token when building.** Set `NUGET_TOKEN` in your terminal to your own read-only personal access token first.

```bash
docker build --secret id=nuget_token,env=NUGET_TOKEN -t orders-api:local -f src/Orders.Api/Dockerfile src
```

`scripts/deploy.sh` needs no change. Set `DOCKER_BUILD_FLAGS="--secret id=nuget_token,env=NUGET_TOKEN"`.

**Do not pass the token with `ARG` or `ENV`, or commit it in `nuget.config`.** Build arguments can show up in `docker history` or build metadata, and the build stage can still be cached or pushed. A secret mount exists only while that one `RUN` step is running.

## Where do the feed credentials go in CI?

In the CI platform. The repo holds only the feed URL. This is an Azure DevOps example.

**A feed in the same Azure DevOps organization** needs no stored secret. Azure DevOps creates a short-lived token for each run, `System.AccessToken`:

```yaml
- script: >
    docker build
    --secret id=nuget_token,env=NUGET_TOKEN
    -t orders-api:$(Build.BuildId)
    -f src/Orders.Api/Dockerfile src
  displayName: Build orders-api
  env:
    DOCKER_BUILDKIT: 1
    NUGET_TOKEN: $(System.AccessToken)
```

Give the pipeline's **Build Service** identity the **Feed Reader** role on the feed, or the restore fails with a 401 or 403. If the feed belongs to another project, also check the pipeline's job authorization scope.

**A feed anywhere else** (another organization, GitHub Packages, Artifactory) needs a read-only token in a secret variable, ideally in a variable group linked to Key Vault. Only the last line changes:

```yaml
    NUGET_TOKEN: $(MyFeedToken)
```

**The username is not a secret.** Azure Artifacts accepts any value. If another feed needs a real one, write it in the Dockerfile or pass it as a normal build argument.

Common mistakes:

- **Secret variables are not passed to scripts automatically.** Map them under `env:`, as above.
- **`NuGetAuthenticate@1` is not enough on its own.** It signs in the build agent, but `dotnet restore` runs inside `docker build`, which cannot see that login.
- **`Docker@2` with `buildAndPush` ignores `arguments`**, so `--secret` is silently dropped. Use separate `build` and `push` steps, or a script.
