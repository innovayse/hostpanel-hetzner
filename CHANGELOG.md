# Changelog

All notable changes to this plugin are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the plugin follows
[Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [1.3.0] - 2026-12-03

### Changed

- The plugin is built on `Hostpanel.Sdk` 3.19.0 from nuget.org, pinned as `[3.19.0]`, and `plugin.json` names it in `sdkPackageVersion`.
- The minimum Hostpanel version is now 0.12.0, the first host that ships SDK 3.19.0.

## [1.2.2] - 2026-11-25

### Fixed

- The minimum Hostpanel version is now 0.10.0, the first host that ships the plugin SDK this package is built on. The marketplace refused version 1.2.1 because the minimum was lower, so that version was never published.

## [1.2.1] - 2026-11-25

### Changed

- The listing icon is now the brand's official square app icon instead of a wide wordmark, so it stays readable at small sizes and on dark backgrounds.

## [1.2.0] - 2026-11-21

### Added

- Snapshots of a server (capability `virtualServerSnapshots`). A snapshot is an image made with
  `POST /servers/{id}/actions/create_image`, with the name the host chose as its description and the label
  `hostpanel-service=<service id>`. The list is `GET /images` narrowed by type and by that label, so the plugin keeps no
  record of its own. A request is answered `Pending` once it is sent and while the image is being made, then
  `AlreadyApplied`, so a repeat never makes a second image. A project at its limit is `LimitReached`. A restore rebuilds
  the server from the image of the service with the same id, erases the disk, and only for a snapshot that is ready.
  A delete removes only an image that carries the label of the service, and an image of another service or one that is
  gone is `AlreadyApplied`. Snapshots outlive the server and are billed by the gigabyte until they are deleted.
- The console is declared (capability `virtualServerConsole`) and its answer now says when the address stops working:
  the platform documents it as valid for one minute.
- Product options (`VirtualServerCreateContext.ProductOptions`): `location`, `firewallId`, `networkId` and `backups`
  (`true` or `false`). An option of the product wins over the plugin setting of the same name, and the setting stays the
  default. An option that cannot be understood refuses the create with `Other` and sends nothing. The backup is switched
  on with `POST /servers/{id}/actions/enable_backup` once the server exists, because the create call has no member for
  it, and a repeated create switches it on when the earlier attempt did not get that far. A refused backup makes the
  create throw, so the host repeats it, instead of ending in a final refusal that leaves a billed server with no
  service. The paid backup is a choice of the product only and is never a plugin wide setting.

### Changed

- A repeated create that finds the server of an earlier attempt now says the root password is lost
  (`VirtualServerInstance.PasswordUnknown`), so the host offers a root password reset.
- The plugin is built on `Hostpanel.Sdk` 3.11.0, pinned as `[3.11.0]`, and needs a host from 0.8.0 (`minHostVersion`).
- A server record carries `backup_window` now, which tells the plugin whether the backup is switched on.

### Not included

- The backup interface (capability `virtualServerBackups`) is not declared. The SDK contract does not accept
  `NotSupported` for the creation and the deletion of a backup, so the plugin ships only the product option that switches
  the automatic backup on. Making a backup image on demand needs a server whose backup is on, so a full implementation
  is possible in a later release.
- The firewall interface (capability `virtualServerFirewall`) is not declared yet. A Hetzner firewall with no rule blocks
  all inbound traffic, so an empty set of rules cannot be a firewall with no rules and needs its own removal flow.

## [1.1.0] - 2026-11-20

### Added

- Three optional settings: `location` (the location new servers are created in, for example `fsn1`), `firewallId` and
  `networkId`. They are sent on a create as `location`, `firewalls` and `networks`, and left out when empty, so the
  platform chooses the location as before. They are plugin wide until the SDK can carry options per product. A location
  that is not a lower case name, or an id that is not a positive whole number, makes a create refuse with `Other` and
  send nothing.
- The plan list and the plan lookup of a create only hold the server types that have a price in the saved location, so a
  plan the location does not sell is never offered and a create for it is refused as an unknown plan. Without a location
  nothing is filtered.
- Usage now reports the processor load of a running server, the latest sample of `GET /servers/{id}/metrics?type=cpu`
  over the last five minutes, rounded to two decimals and held between 0 and 100. A metrics answer the plugin cannot
  classify leaves the load out and the rest of the usage is still answered; a rate limit or a server error is thrown. A
  server that is off or suspended is not asked for metrics.

### Changed

- The suspended mark and the resume marker of a plan change moved out of the server labels into the plugin's own store,
  one key per service (`suspended:<service id>` and `plan-change:<service id>`). The plugin no longer replaces the labels
  of a server, so a label someone else wrote is never lost. The only label the plugin writes is `hostpanel-service`, at
  create. A server suspended by an earlier version with the `hostpanel-suspended` label is not recognised as suspended any
  more. The host did not call this plugin yet, so no such server is expected.
- The provider takes `IPluginStore` in its public constructor.
- The plugin is built on `Hostpanel.Sdk` 3.10.0, pinned as `[3.10.0]`. It uses no member newer than 3.7.0, so
  `minHostVersion` stays 0.4.0. `serverAccountIdLabel` is not needed for Hetzner Cloud: one server record is one project
  and its token, and the manifest leaves the member out on purpose.

### Fixed

- A terminate now removes the suspended mark and the plan change marker of the deleted server from the plugin's store,
  so keys of deleted services no longer pile up towards the store's key limit.
- The `firewallId` and `networkId` settings are read the way the host stores a number, so `4711` and `4711.0` both
  mean 4711. A value with a fraction other than zero is still refused.

## [1.0.1] - 2026-11-12

### Changed

- The plugin reads JSON with the plain serializer defaults, so a number in a string or a differently cased name is not read.
- An answer is trusted only when its final address, after any redirect, is the API over HTTPS; otherwise the call throws.
- `HetznerApiException` carries a `Problem` kind (`HetznerApiProblem`) for rate limits, server errors, locked servers and the other failures.
- A platform that cannot be reached, a connection that breaks while an answer is read and a call the client times out are thrown as `HetznerApiException` with the `Unreachable` or `TimedOut` kind, with no inner exception, so the host and the port never reach a message or a log.
- A plan change that the platform cleanly refuses after the power off powers the server on again when it was running, and removes the marker.
- The plugin is built on `Hostpanel.Sdk` 3.7.0, pinned as `[3.7.0]`.
- The secret mask of a printed console address and root password is `SecretMask.Text` of the SDK, and the two private copies of the text are gone.
- A call is sent, its body read and the address of the answer checked by `PluginHttp` of the SDK. The hand written bounded body reader and the final address check (`HetznerEndpoint.IsApiAddress`) are removed. The sender maps every `PluginHttpFault` to the plugin's own `HetznerApiException` in one place, so the problem kinds and messages do not change.
- A call now has a deadline of its own, `HetznerLimits.Timeout` of 30 seconds, for the headers and again for the body, where before only the timeout of the client cut a call off.
- A test proves with `PluginHttpContract.AssertRedirectIsNotFollowedAsync` that a client that does not follow redirects hands a redirect back as it is.

## [1.0.0] - 2026-11-12

### Added

- First release: the Hetzner Cloud virtual server plugin for Hostpanel, built on `Hostpanel.Sdk` 3.6.0. It creates, starts, stops, reboots, suspends, unsuspends and deletes servers, rebuilds them, changes the plan, resets the root password, opens a console, reads usage, lists plans, images and servers, and tests the connection.
- The icon, cover and screenshots use the official Hetzner logo, unchanged.
