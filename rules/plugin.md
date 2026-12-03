# The plugin

> **Required:** every member documented, every block braced, every change tested.
> [documentation.md](documentation.md) · [code-style.md](code-style.md) · [testing.md](testing.md)

This repository holds one Hostpanel provisioning plugin for Hetzner Cloud virtual servers, published by Innovayse. The plugin
contract is the `Hostpanel.Sdk` NuGet package, pinned to one released version in `Directory.Packages.props`. Move the pin
deliberately, with a `CHANGELOG.md` entry.

## Layout

```
src/Innovayse.Hostpanel.Plugins.HetznerCloud/
  plugin.json                  the manifest the host reads
  Domain/                      pure rules and value types: names, sizes, addresses, labels, error classification, results
    Enums/                     the enums, with explicit values
    Exceptions/                the one exception for an answer that leaves the outcome unknown
  Application/                 the entry point (HetznerCloudProvisioningProvider) and the behaviour it orchestrates
    Interfaces/                ports: the calls the plugin makes to the platform, as IHetznerApi
  Infrastructure/              everything that touches the outside world
    Configuration/             the endpoint and credentials, paths, query names, operation labels, polling limits
    Dtos/                      the platform's JSON shapes (the Wire records), mapped to Domain types before they leave
tests/Innovayse.Hostpanel.Plugins.HetznerCloud.Tests/   mirrors src/, plus Architecture/ and Support/
```

Dependencies point inward only: Infrastructure may use Application and Domain, Application may use Domain, Domain uses
nothing of ours. The entry point is the one Application class allowed to build the Infrastructure client, because the host
creates the plugin and the plugin has to compose itself. `Architecture/LayerDependencyTests` enforces this.

## The manifest (`plugin.json`)

- `id` is the plugin id: lower case, digits and single hyphens, never changed after release.
- `author` is `Innovayse`. `type` is `Provisioning`. `capabilities` lists `virtualServer`, `virtualServerList` and
  `virtualServerSnapshots`, the three interfaces the provider implements, and `virtualServerConsole`, the promise that the
  console call is supported. `serverModules` lists the module ids the plugin serves.
- `entryPoint` is the full name of the provider class and must be updated if the class moves.
- `minHostVersion` is the first host release that ships the pinned SDK (SDK 3.19.0 is first shipped by host 0.12.0); it is a host version, never an SDK version. `sdkPackageVersion` names the pinned package (3.19.0) and equals the pin in `Directory.Packages.props`.
- `version` equals `<Version>` in the project file and the release tag, without the `v`.

## What a plugin may and may not do

- **Never carry the host's assemblies.** The SDK is referenced with `ExcludeAssets="runtime"`: the host already loads it.
- **Reach the platform only through `IPanelTransport`.** The plugin never creates its own `HttpClient`.
- **Never log or report the token, a root password or a console address, and never put one in an address.**
- **Refusals, missing servers and unsupported operations are outcomes**, never exceptions. Throw only when the result is
  unknown (a transient answer, a rate limit, a locked server, a timeout), so the host retries.
- **A refusal is decided from the HTTP status and the platform's error code only**, never from its message text.
- **Every operation is idempotent**, as the SDK contract states.
- **Hetzner bills a server by the hour until it is deleted**, so terminate really deletes, and a missing server is
  recognised only from the platform's own `not_found` answer.
- **No external product names, internal system names or real server data** in code, comments, fixtures or documentation.

## Signing and release

An uploaded package carries a detached Ed25519 signature, `plugin.sig`, at its root, made by the release workflow in the
protected `release` environment. The private key never enters this repository.

1. Bump `<Version>` in the project file, `version` in `plugin.json`, and add a `CHANGELOG.md` section headed `## [X.Y.Z]`
   with at least 10 characters of notes.
2. Merge to `main`; `ci.yml` must be green.
3. Push the tag `vX.Y.Z`. `release.yml` verifies the versions, builds and tests, then stops at the `release` environment,
   signs the package and uploads it to the plugin marketplace.
