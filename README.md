# Hostpanel Hetzner Cloud plugin

[Hostpanel](https://github.com/innovayse/hostpanel) |
[Documentation](https://hostpanel.innovayse.com/docs/)

A virtual server plugin for [Hostpanel](https://github.com/innovayse/hostpanel) that runs servers on Hetzner Cloud. It is owned
and published by Innovayse. It is an external plugin: a separate .NET class library that references only the published
`Hostpanel.Sdk` package and implements `IVirtualServerPlugin`, `IVirtualServerListPlugin` and `IVirtualServerSnapshotPlugin`.

- Plugin id: `hetzner-cloud`, type `Provisioning`, capabilities `virtualServer`, `virtualServerList`,
  `virtualServerSnapshots` and `virtualServerConsole`, server module `hetzner-cloud`, manifest version 2, host 0.12.0 or newer.
- SDK: `Hostpanel.Sdk` **3.19.0** from nuget.org, pinned in `Directory.Packages.props`.
- Target: `net8.0`.
- License: proprietary, all rights reserved by Innovayse (see `LICENSE`).

## What it does

One plugin instance serves every Hetzner Cloud project. The host sends the server record with each call and the plugin keeps no
state in memory (what it must remember about a service lives in its own store, see below). The provisioning reference of a virtual server is its Hetzner id. A plan is a Hetzner server type (for example `cx22`),
an image is a Hetzner system image, identified by its name (for example `ubuntu-24.04`).

| Host operation | Hetzner Cloud call | Notes |
|---|---|---|
| Create | `GET /servers?name=`, `GET /server_types`, `POST /servers` | Keyed on the server name. The saved location, firewall and private network are sent when set, and the plan must be priced in the location. The plugin labels the server `hostpanel-service=<service id>`. A server that holds the name with the same label is the earlier attempt: `AlreadyApplied` with its reference once it is running or off; while it is still being created the call throws so the host retries. The earlier attempt also reports the root password as lost (`PasswordUnknown`), so the host offers a reset. A server of another service, or without the label, makes the name `NameInvalid`. The product options `location`, `firewallId`, `networkId` and `backups` are read first (see Product options); with `backups` on, `enable_backup` is called once the server exists. If that call is refused the create throws, so the host repeats it, and the repeat finds the earlier server and calls `enable_backup` again. The plan and the image are looked up first (`PackageUnknown`, `ImageUnknown`). The call waits for the create action and the start that follows it. An SSH key is authorized for root through cloud-init user data. |
| Start, stop | `poweron`, `poweroff` | The state is read first; a server already in the wanted state is `AlreadyApplied`. Stop is a hard power off. A server that is changing state makes the call throw so the host retries. |
| Reboot | `reboot` | A soft reboot. A stopped server is refused (`Other`). |
| Suspend, unsuspend | the plugin's own store, `poweroff` | Hetzner Cloud has no suspension. Suspend writes the key `suspended:<service id>` in the plugin's store first, then powers the server off. Nothing is written on the server. Start, reboot, plan change, rebuild, password reset and console are refused with `AccessDenied` while the key is set. Unsuspend removes the key and does not start the server. 
| Terminate | `DELETE /servers/{id}` | Really deletes the server, because Hetzner Cloud bills it by the hour until it is deleted, and waits for the action. Only the platform's own `404 not_found` answer counts as already gone (`AlreadyApplied`). Delete protection is a refusal. |
| Rebuild | `rebuild` | Erases the disk. Answers the generated root password. |
| Change plan | ``poweroff`, `change_type`, `poweron` | The disk is upgraded to the new plan (`upgrade_disk`), which cannot be undone, so a plan with a smaller disk than the server has is refused. A resume marker is written in the plugin's store (key `plan-change:<service id>`) before the power off and removed at the end, so a retry finishes an interrupted change. The server ends in the state it was in: running stays running, off stays off. |
| Reset root password | `reset_password` | Hetzner Cloud cannot set a chosen password, so the plugin answers the generated one. Needs a running server. |
| Console | `request_console` | The address is the WebSocket address with the one time VNC password in its fragment. It stops working after one minute, as the platform documents it, and the answer carries that moment. |
| List snapshots | `GET /images?type=snapshot&label_selector=hostpanel-service=<service id>` | Every page is read. The list holds the snapshots of this service only, so an image of another service or one the plugin did not label is never listed. The id is the image id, the name is its description, the size is the stored size in bytes. |
| Create snapshot | `POST /servers/{id}/actions/create_image` | Idempotent on the name: the image is found by its description among the images of the service. A new request is sent with the type `snapshot`, the name as the description and the service label, and answers `Pending` at once, without waiting for the image. A repeat answers `Pending` while the image is `creating` and `AlreadyApplied` when it is `available`; an unusable image is `Other`. A project at its limit (`403 resource_limit_exceeded`) is `LimitReached`. A suspended server is `AccessDenied`. |
| Restore snapshot | `rebuild` with the image id | Erases the disk. Only an image of this service that is `available` is restored (`NotFound` for any other id, `Other` while it is being made). The root password the platform may generate is not returned, so the host offers a reset.|
| Delete snapshot | `DELETE /images/{id}` | Only an image that carries the label of the service is deleted; an image of another service, an id that is not a number and an image that is gone are `AlreadyApplied`. A protected image is a refusal (`Other`). |
| Usage | `GET /servers/{id}`, `GET /servers/{id}/metrics?type=cpu` | Power state, memory and disk of the plan, outgoing traffic and the traffic the plan includes, in bytes. For a running server that is not suspended also the processor load, the latest sample of the last five minutes, rounded to two decimals and held between 0 and 100. A metrics answer the plugin cannot classify (for example `invalid_input`) leaves the load out; a rate limit or a server error is thrown. No memory or disk in use. |
| Plans, images | `GET /server_types`, `GET /images?type=system&status=available` | Every page is read. Deprecated server types and images are left out. With a location saved, only the server types that have a price in that location are listed (a server type that names no prices is left out then). |
| List servers | `GET /servers?sort=id:asc` | Pages of 50; the cursor is the next page number. A server whose service label names a suspended service is listed as suspended (one read of the plugin's store per labelled server). |
| Test connection | `GET /servers` | Never throws for a platform that cannot be reached. The count is `meta.pagination.total_entries`; Hetzner Cloud reports no version. |

> **Warning:** a repeated restore rebuilds the disk again and erases it a second time. The contract of a restore
> allows this, so the plugin does not hold a repeat back; do not repeat a restore for a server whose data matters.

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

All settings are optional; the server record carries everything else.

| Key | Meaning |
|---|---|
| `location` | The name of the location new servers are created in, for example `fsn1`, `nbg1` or `hel1`. Empty lets Hetzner Cloud choose. It also narrows the plan list to the server types priced there. Only lower case letters, digits and hyphens are accepted. |
| `firewallId` | The id of a firewall every new server is put behind. Empty means none. A positive whole number. |
| `networkId` | The id of a private network every new server is attached to. Empty means none. A positive whole number. |

The settings are the default of every server. A setting that cannot be understood refuses a create (`Other`) without a request. `serverAccountIdLabel` is not needed for Hetzner Cloud: one server record is one project and its API token, so the manifest leaves it out.

## Product options

A product can carry its own choices, which the host sends with the create (`ProductOptions`). An option that is set wins over
the setting of the same name for that product's servers, an empty option is not set, and a name the plugin does not know is
ignored. An option that cannot be understood refuses the create with `Other` and sends nothing.

| Option | Meaning |
|---|---|
| `location` | As the setting. |
| `firewallId` | As the setting. |
| `networkId` | As the setting. |
| `backups` | `true` or `false`, `false` when empty. Switches the automatic daily backup on (seven slots, billed by Hetzner Cloud as an addition to the price of the server) with `enable_backup` once the server exists, because the create call has no member for it. There is no setting of this name: the paid backup is a choice of the product. A refusal of that call is not a final answer, because it would leave a billed server with no service: the create throws, the host repeats it, the repeat finds the server and tries again, and the root password is then reported as lost. |

The plan list of the catalogue is narrowed by the setting `location` only: the host asks the catalogue before a product exists, and the catalogue call carries no options.

The backup interface (`virtualServerBackups`) is not declared: the SDK allows no `NotSupported` for making or deleting a backup, so only the option above is offered.

The firewall interface (`virtualServerFirewall`) is not declared yet: a Hetzner firewall with no rule blocks all inbound traffic, so an empty set of rules needs a flow that removes the firewall of the service instead of keeping an empty one, and the `Deny` action and the any protocol rule have no equivalent.

The plugin keeps two kinds of mark in the plugin store the host provides, one key per service: `suspended:<service id>` while a service is suspended and `plan-change:<service id>` (value `was-running` or `was-off`) while a plan change is under way. Nothing but the service label `hostpanel-service=<service id>`, which lets a retried create recognise its own server, is ever written on a server. The host caps the keys of a plugin store (1000 by default), so that many services suspended or being moved at the same moment is the limit.

## Behaviour to know

- The root password a client asked for is never sent: Hetzner Cloud generates it and returns it once. If the answer of a create
  is lost and the host retries, the retry answers `AlreadyApplied` without a password and with `PasswordUnknown` set; the host then offers a reset of the root password.
- A plan change writes the key `plan-change:<service id>` in the plugin store before it powers the server off, recording
  whether the server was running (`was-running`) or off (`was-off`), and removes it after the server is back as it was. A
  change that is interrupted leaves the key; its retry finishes the job: it moves the server if it is not yet on the new
  plan, powers it on when it was running and removes the key. A server that was off before the change stays off.
  If the platform cleanly refuses the move after the power off (for example a protected server), the plugin powers the server
  on again when the key says it was running, removes the key and answers the refusal, so a refusal never leaves a server
  off.
- No state is kept in labels any more, so a label written by someone else is never touched or lost. A server suspended by an
  earlier version with the label `hostpanel-suspended` is not recognised as suspended any more; the host did not call this
  plugin yet, so none is expected.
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
- `request_console` answers `wss_url` and `password` at once, with no action to wait for, and the address is valid for one minute.
- `create_image` with the type `snapshot` takes `description` and `labels`, answers the image with the status `creating`, and
  the image becomes `available` later. `GET /images` takes `type=snapshot` and a `label_selector`, and `DELETE /images/{id}` answers 204 with no body.
- `rebuild` takes the id of a snapshot image as text in its `image` member.
- `enable_backup` switches the backup on, and a server reports its backup in `backup_window`, which is `null` while it is off.
- Hetzner Cloud keeps a snapshot after its server is deleted; the host should delete the snapshots of a service before it terminates it.
- `POST /servers` accepts `location` (a location name), `firewalls` (`[{"firewall": <id>}]`) and `networks` (`[<id>]`) as
  top level members, and `GET /server_types` lists `prices` with a `location` member for every location a type is sold in.
- `GET /servers/{id}/metrics` takes `type=cpu`, `start` and `end` (ISO 8601, UTC) and answers
  `metrics.time_series.cpu.values` as `[time, "value"]` pairs, the value being a percentage of the whole server; verify that
  it never exceeds 100 for a server with several cores, because the plugin holds it at 100.
- cloud-init user data that names the root user and its `ssh_authorized_keys` is applied on the system images, next to the root
  password Hetzner Cloud generates.
- Server names: the plugin accepts lower case host names only.

## Gaps in the host

The plugin is built to the SDK 3.19.0 virtual server contract, which is published on nuget.org. What is still missing is in the
host: on its `develop` branch the capability `virtualServer` is not known to the plugin activator, no `IPanelTransport` is
registered, the server module ids are not mapped to plugin ids, and the console page does not yet split the fragment of the
console address into the WebSocket address and the VNC password.

## Development

```bash
dotnet build -p:NuGetAudit=false
dotnet test --no-build
```

The marketplace pictures in `screenshots/` are rendered from the SVG sources in `design/`, which carry their own copy of the wide logo.

Read `rules/` before changing anything. Releases are described in `rules/plugin.md`.

## Brand assets

The Hetzner name and logo belong to their owner and are used here only to identify the integration. The icon is the
square app icon that the Hetzner website (https://www.hetzner.com/) serves. Hetzner publishes no separate press kit page
with downloadable logo files, so the icon of its own site is the official file that was available.

- `src/Innovayse.Hostpanel.Plugins.HetznerCloud/assets/icon.png` is that app icon, unchanged. The listing shows it small
  and on dark backgrounds, where a wide wordmark is not readable.
- The cover and the screenshots show the logo in its own red on a light ground, with clear space around it, at 1600 by 1000.
