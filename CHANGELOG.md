# Changelog

All notable changes to this plugin are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the plugin follows
[Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Changed

- The plugin reads JSON with the plain serializer defaults, so a number in a string or a differently cased name is not read.
- An answer is trusted only when its final address, after any redirect, is the API over HTTPS; otherwise the call throws.
- `HetznerApiException` carries a `Problem` kind (`HetznerApiProblem`) for rate limits, server errors, locked servers and the other failures.
- A platform that cannot be reached, a connection that breaks while an answer is read and a call the client times out are thrown as `HetznerApiException` with the `Unreachable` or `TimedOut` kind, with no inner exception, so the host and the port never reach a message or a log.
- A plan change that the platform cleanly refuses after the power off powers the server on again when it was running, and removes the marker.

## [1.0.0] - 2026-11-12

### Added

- First release: the Hetzner Cloud virtual server plugin for Hostpanel, built on `Hostpanel.Sdk` 3.6.0. It creates, starts, stops, reboots, suspends, unsuspends and deletes servers, rebuilds them, changes the plan, resets the root password, opens a console, reads usage, lists plans, images and servers, and tests the connection.
- The icon, cover and screenshots use the official Hetzner logo, unchanged.
