# Changelog

All notable changes to this plugin are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the plugin follows
[Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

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
