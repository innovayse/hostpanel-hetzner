# Hostpanel Hetzner Cloud plugin

[Hostpanel](https://github.com/innovayse/hostpanel) |
[Documentation](https://hostpanel.innovayse.com/docs/)

A virtual server plugin for [Hostpanel](https://github.com/innovayse/hostpanel) that runs servers on Hetzner Cloud. It is owned
and published by Innovayse. It is an external plugin: a separate .NET class library that references only the published
`Hostpanel.Sdk` package and implements `IVirtualServerPlugin` and `IVirtualServerListPlugin`.

- Plugin id: `hetzner-cloud`, type `Provisioning`, capabilities `virtualServer` and `virtualServerList`, server module
  `hetzner-cloud`, manifest version 2.
- SDK: `Hostpanel.Sdk` **3.7.0** from nuget.org, pinned in `Directory.Packages.props`.
- Target: `net8.0`.
- License: proprietary, all rights reserved by Innovayse (see `LICENSE`).

## What it does

One plugin instance serves every Hetzner Cloud project. The host sends the server record with each call and the plugin keeps no
state. The provisioning reference of a virtual server is its Hetzner id. A plan is a Hetzner server type (for example `cx22`),
an image is a Hetzner system image, identified by its name (for example `ubuntu-24.04`).

| Host operation | Hetzner Cloud call | Notes |
|---|---|---|
| Create | `GET /servers?name=`, `POST /servers` | Keyed on the server name. The plugin labels the server `hostpanel-service=<service id>`. A server that holds the name with the same label is the earlier attempt: `AlreadyApplied` with its reference once it is running or off; while it is still being created the call throws so the host retries. A server of another service, or without the label, makes the name `NameInvalid`. The plan and the image are looked up first (`PackageUnknown`, `ImageUnknown`). The call waits for the create action and the start that follows it. An SSH key is authorized for root through cloud-init user data. |
| Start, stop | `poweron`, `poweroff` | The state is read first; a server already in the wanted state is `AlreadyApplied`. Stop is a hard power off. A server that is changing state makes the call throw so the host retries. |
| Reboot | `reboot` | A soft reboot. A stopped server is refused (`Other`). |
| Suspend, unsuspend | `PUT /servers/{id}` labels, `poweroff` | Hetzner Cloud has no suspension. Suspend writes the label `hostpanel-suspended=true` first, then powers the server off. Start, reboot, plan change, rebuild, password reset and console are refused with `AccessDenied` while the label is set. Unsuspend removes the label and does not start the server. All other labels are kept. |
| Terminate | `DELETE /servers/{id}` | Really deletes the server, because Hetzner Cloud bills it by the hour until it is deleted, and waits for the action. Only the platform's own `404 not_found` answer counts as already gone (`AlreadyApplied`). Delete protection is a refusal. |
| Rebuild | `rebuild` | Erases the disk. Answers the generated root password. |
| Change plan | `PUT /servers/{id}` labels, `poweroff`, `change_type`, `poweron` | The disk is upgraded to the new plan (`upgrade_disk`), which cannot be undone, so a plan with a smaller disk than the server has is refused. A resume marker label is written before the power off and removed at the end, so a retry finishes an interrupted change. The server ends in the state it was in: running stays running, off stays off. |
| Reset root password | `reset_password` | Hetzner Cloud cannot set a chosen password, so the plugin answers the generated one. Needs a running server. |
| Console | `request_console` | The address is the WebSocket address with the one time VNC password in its fragment. |
| Usage | `GET /servers/{id}` | Power state, memory and disk of the plan, outgoing traffic and the traffic the plan includes, in bytes. No processor or in use figures. |
| Plans, images | `GET /server_types`, `GET /images?type=system&status=available` | Every page is read. Deprecated server types and images are left out. |
| List servers | `GET /servers?sort=id:asc` | Pages of 50; the cursor is the next page number. |
| Test connection | `GET /servers` | Never throws for a platform that cannot be reached. The count is `meta.pagination.total_entries`; Hetzner Cloud reports no version. |

All calls go through the host's `IPanelTransport`; the plugin never creates its own `HttpClient`.

### Fail closed

A refusal is decided from the HTTP status and the error `code` only, never from the message text, which can echo what the caller
sent. Only these answers are outcomes: `404 not_found`, `401 unauthorized`, `403 forbidden`, `403 resource_limit_exceeded`,
`403 protected` and `409` or `422 uniqueness_error`. Everything else (429, 5xx, `locked`, `invalid_input`, an unknown code, a
status that does not go with its code, an answer that is not the platform's JSON or is larger than 4 MiB, an action that fails
or is still running after ninety seconds of pauses) is thrown, so the host retries. The token is only ever sent in the
authorization header over HTTPS to `api.hetzner.cloud` on port 443; a server record saved without SSL, or with another host name
or port, is treated as not configured and nothing is sent. The token, root passwords and console addresses never appear in a
log line, an exception message or a printed result.

## Credentials

The host server record supplies the **host name** `api.hetzner.cloud` (no other host is accepted), SSL on, the port empty or 443,
and the **API token**: a Hetzner Cloud project token with read and write permission. One server record is one project.

## Settings

None. Everything the plugin needs arrives with the server record. The location of a new server is chosen by Hetzner Cloud.

## Behaviour to know

- The root password a client asked for is never sent: Hetzner Cloud generates it and returns it once. If the answer of a create
  is lost and the host retries, the retry answers `AlreadyApplied` without a password; the host then resets the root password.
- A plan change writes the label `hostpanel-plan-change` before it powers the server off, recording whether the server was
  running (`was-running`) or off (`was-off`), and removes it after the server is back as it was. A change that is interrupted
  leaves the label; its retry finishes the job: it moves the server if it is not yet on the new plan, powers it on when it was
  running and removes the label. A server that was off before the change stays off.
  If the platform cleanly refuses the move after the power off (for example a protected server), the plugin powers the server
  on again when the label says it was running, removes the label and answers the refusal, so a refusal never leaves a server
  off.
- Labels are replaced as a whole by Hetzner Cloud, so a label written by someone else between the read and the write can be lost.
- A listing that runs while servers are deleted can miss a server, because the pages are numbered.

## Assumptions to verify against a real project

The tests run against a fake written from the Hetzner Cloud documentation, not against the real API. Check these in a test project
before the first release:

- `GET /servers?name=` filters by exact name; `GET /server_types?name=` and `GET /images?name=&type=system` filter by name.
- `POST /servers` accepts the image and server type by name, with the image resolved for the architecture of the server type.
- `POST /servers` answers `next_actions` with the start action, and an action's `status` is `running`, `success` or `error`.
- The error codes of the cases above, with these statuses: `not_found` 404, `unauthorized` 401, `forbidden` 403,
  `resource_limit_exceeded` and `protected` 403, `uniqueness_error` 409 or 422.
- A server type with a `deprecation` member and an image with a `deprecated` date are the ones to leave out.
- Memory and disk are in gigabytes of 1024 * 1024 * 1024 bytes.
- The IPv6 address of a server is the first address (`::1`) of the /64 network the API reports.
- `change_type` with `upgrade_disk` needs a powered off server; `reset_password` needs a running server with the guest agent.
- A `rebuild` is not idempotent when its answer is lost: the plugin cannot tell that it already ran, so the host's retry
  wipes the disk again and the platform issues a new root password.
- `request_console` answers `wss_url` and `password` at once, with no action to wait for.
- cloud-init user data that names the root user and its `ssh_authorized_keys` is applied on the system images, next to the root
  password Hetzner Cloud generates.
- Server names: the plugin accepts lower case host names only.

## Gaps in the host

The plugin is built to the SDK 3.7.0 virtual server contract, which is published on nuget.org. What is still missing is in the
host: on its `develop` branch the capability `virtualServer` is not known to the plugin activator, no `IPanelTransport` is
registered, the server module ids are not mapped to plugin ids, and the console page does not yet split the fragment of the
console address into the WebSocket address and the VNC password.

## Development

```bash
dotnet build -p:NuGetAudit=false
dotnet test --no-build
```

The marketplace pictures in `screenshots/` are rendered from the SVG sources in `design/`, which embed `assets/icon.svg`.

Read `rules/` before changing anything. Releases are described in `rules/plugin.md`.

## Brand assets

The Hetzner name and logo belong to their owner and are used here only to identify the integration. The logo comes from the
Hetzner website (https://www.hetzner.com/, the logo in the page header). Hetzner publishes no separate press kit page with
downloadable logo files, so the header logo is the official file that was available.

- `src/Innovayse.Hostpanel.Plugins.HetznerCloud/assets/icon.svg` is that header SVG, with its paths, style and colour unchanged.
  Only `role="img"` was added and the `<title>` was set to `Hetzner`.
- The cover and the screenshots show the logo in its own red on a light ground, with clear space around it, at 1600 by 1000.
