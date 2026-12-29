# Working on NTSServerCLI

This repository is the command line of an NTS and NTP time server: the switches
it is started with, and what the console says at a start. The time server itself
and everything below it are submodules in `libs/`. Use English for code,
comments, documentation and commit messages.

## Start here

- Check `git status` and `git diff` before editing, in the submodule you are
  going to change as well. Keep changes you did not make.
- Decide first which repository the change belongs to. Most of them do not
  belong into this one.
- Search [README.md](README.md) for your topic. It describes every switch, every
  key of the `ntsServer` section and why things are the way they are.

## Find the right place

| Area | Where |
| --- | --- |
| Switches of the time server, `--systemd-unit` and `--systemd-socket`, advice on a port in use | `NTSServerCLI/Program.cs` |
| Tests of these | `NTSServerCLITests/` |
| Settings, the `ntsServer` section of the configuration file | `libs/NTSServer/NTSServer/Settings/` |
| The clock handed out, following upstream servers, leap seconds | `libs/NTSServer/NTSServer/Clock/` |
| Commands of the prompt (`timeServer`, `ntsClients`, `masterKeys`, `signingKeys`) | `libs/NTSServer/NTSServer/CommandLine/` |
| JSON API of the time server | `libs/NTSServer/NTSServer/HTTPAPI/` |
| NTS-KE and NTP over SSH | `libs/NTSServer/NTSServer/SecureShell/` |
| Web interface of the time server (TypeScript, SCSS) | `libs/NTSServer/NTSServer/Frontend/` |
| What every kind of node has: common switches, banner, log, accounts, certificates, DNS, SSH, systemd | `libs/WWCP_Node/WWCP_Node/`, its web interface in `libs/WWCP_Node/Frontend/` |
| The NTS and NTP protocols, server and client | `libs/Norn/` |
| RFC 3161 time stamps | `libs/Urdr/` |
| HTTP, TLS, SSH, DNS, sockets | `libs/Hermod/` |
| Basic data types and helpers | `libs/Styx/` |
| Installing it as a systemd service | [docs/systemd.md](docs/systemd.md) |

Of `libs/WWCP_Core` only `WWCP_CoreData` is used here. `libs/WWCP_POI` is there
because the other projects and the tests of WWCP_Core need it. Neither those
tests nor WWCP_POI are part of `NTSServerCLI.slnx`.

## Rules to keep

- **The libraries are shared.** WWCP_Node, Hermod, Norn, Urdr, Styx and WWCP_Core
  are used by many other programs. Do not put anything specific to the NTS server
  into them, and do not change a public signature without need.
- **A switch says for one start what the configuration file says for every
  start.** It wins over the file and is never written back to it. A new switch
  also needs its line in `Usage`, in the table of README.md and in the tests.
- **A new port** also needs its advice in `WhatToDoAbout` and `SwitchOf`, and its
  place in `--systemd-unit` (a port below 1024 needs `CAP_NET_BIND_SERVICE`) and
  `--systemd-socket`.
- **The program is called `cloud.charging.open.NTSServer`**, its unit and
  directories `ntsservercli`. The latter comes from `Usage.Program`: changing that
  renames `/var/lib/ntsservercli` for everybody who has it installed.
- **Exit codes have a meaning.** 1 is a start that failed, 2 a command line that
  was refused. The systemd unit restarts after neither.
- **No secrets in output.** Passwords, private keys and the values of master keys
  do not belong into the log, the journal, the JSON API or a CI log. Name keys by
  their id or fingerprint.
- **Windows and Linux are both supported.** What is said about ports, services and
  permissions has to be right on the system it is said on.

## Build and test

You need the .NET 11 SDK, Node 22 or newer, and the submodules:
`git submodule update --init --recursive`.

```sh
dotnet build NTSServerCLI.slnx --configuration Release
dotnet test NTSServerCLITests/NTSServerCLITests.csproj --configuration Release --no-build
dotnet test libs/NTSServer/NTSServerTests/NTSServerTests.csproj --configuration Release --no-build
dotnet test libs/WWCP_Node/WWCP_Node_Tests/WWCP_Node_Tests.csproj --configuration Release --no-build
```

- These three test projects are what the CI runs. Run the tests of a library as
  well when you change it. Those of Hermod and WWCP_Node take minutes.
- Run one test class with `--filter FullyQualifiedName~ProgramTests`.
- Tests of the categories `LiveDNS`, `External` and `LiveNetwork` ask real servers
  on the Internet. Leave them out as the nightly run does:
  `--filter "TestCategory!=LiveDNS&TestCategory!=External&TestCategory!=LiveNetwork"`.
- Build with `Release` before you are done: warnings are errors there in Styx, and
  always in Urdr.
- The build runs `npm ci` and `npm run build` for the web interface when its inputs
  changed. `-p:SkipFrontendBuild=true` skips that and embeds what is in `dist/`.
- For a change of the web interface, run in `libs/NTSServer/NTSServer/Frontend`:

  ```sh
  npm run typecheck
  npm run typecheck:test
  npm test
  ```

- `run.sh` starts what was built last and does not build. The banner names the
  commit of every assembly; `-dirty` means uncommitted changes.
- To try it out, use ports and directories of its own, as the last step of
  [ci.yml](.github/workflows/ci.yml) does (`--port`, `--ssh-port`, `--ntske-port`,
  `--ntske-ssh-port`, `--ntp-port`, `--config`, `--accounts`, `--log-file`). UDP 123
  is usually taken on Windows.
- The tests check the text of the systemd units, not systemd. Try a change of them
  under a real systemd, or say that you did not.

## Submodules

- Commit and push a change in the library first, and move the pin here afterwards.
  A pin to a commit that was not pushed breaks every other checkout.
- A submodule may be on a detached HEAD after an update. Check out its `master`
  before you commit in it, and fetch first: the libraries move quickly.
- `ci.yml` and `nightly.yml` build the pins. A second job of the nightly run builds
  the newest commit of every library and only reports.

## Style

Follow the code around you: block-scoped namespaces, `#region` sections, framework
type names (`String`, `Int32`, `Boolean`), aligned declarations, parameters of
methods in PascalCase, and XML documentation. New source files start with the
license header of the existing ones. A comment says why, not what.

Keep the line endings a file has. They are not the same everywhere, and `sed -i`
in Git Bash turns CRLF into LF.

## Prepare the change

- Add a test that fails without the change.
- Update README.md and docs/systemd.md where they describe what you changed.
- Do not commit, push or open a pull request unless you are asked to. Never
  force-push.
- Commit messages here start with `NTSServerCLI: `. In the libraries, follow
  their history.
- When asked to push, push to every remote that is configured, in the submodules
  as well.
- Follow [SECURITY.md](SECURITY.md) for vulnerabilities. Ask before a commit
  reveals one that is not fixed yet.
- State which checks you ran and which you left out.
