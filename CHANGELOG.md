# Changelog

All notable changes to this plugin are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the plugin follows
[Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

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
