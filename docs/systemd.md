# Running the NTS server under systemd

The NTS server runs as a systemd service on Linux without anything of its own
to configure: `--systemd-unit` writes the unit, and started by systemd the
server tells it when it listens, has no prompt at the console - its command
line is served over SSH alone - and keeps everything in the directories
systemd makes for it. What it does under systemd, and why, is described in
[WWCP_Node's README](../libs/WWCP_Node/README.md#running-under-systemd).


## 1. Build it

On a machine with the .NET 11 SDK and Node 22 or newer - the server, or any
other, Windows as well:

```
dotnet publish NTSServerCLI --configuration Release --runtime linux-x64 --self-contained --output publish/ntsservercli
```

`linux-arm64` for a Raspberry Pi or another ARM machine. `--self-contained`
brings the .NET runtime along, so the server needs none installed: a
framework-dependent build only finds one in the system-wide places
(`/usr/lib/dotnet`, `/usr/share/dotnet`), never one in a home directory,
which the unit hides from the service anyway (`ProtectHome=yes`). What it
does need of the system is ICU, which most installations have and a minimal
one - a container, say - has not: without it the program stops at once with
*Couldn't find a valid ICU package*.

```
sudo apt install libicu72
```

`libicu72` on Debian 12, `libicu74` on Ubuntu 24.04, `libicu` on Fedora and
RHEL.

Copy `publish/ntsservercli` to the server as `/opt/ntsservercli`:

```
sudo mkdir -p /opt/ntsservercli
sudo cp -r publish/ntsservercli/. /opt/ntsservercli/
sudo chmod +x /opt/ntsservercli/cloud.charging.open.NTSServer
```

The program is `cloud.charging.open.NTSServer`, the name of its assembly; the
unit and its directories are named `ntsservercli`.


## 2. Bring your SSH key

At its first start the server makes the account `root`. Give it your public
key, and you sign in over SSH with it from the first minute - otherwise a
private key is made up for it. Its password, for the web interface, is made
up either way. What was made up is written to
`/var/lib/ntsservercli/first-start.txt`, to be read once and deleted.

```
sudo install -D -m 0644 ~/.ssh/id_ed25519.pub /etc/ntsservercli/you.pub
```


## 3. Write the unit

`--systemd-unit` writes the unit instead of starting the server, and puts the
rest of the command line into its `ExecStart=`. Nothing is written while doing
so, and the paths are those on the server. The one file read is the
configuration the service reads, `/var/lib/ntsservercli/configuration.json` -
or what `--config` names -, for the ports of NTP and NTS-KE: kept for the
service alone, it is read by root, hence `sudo` in front. Before the first
start it is not there, and the defaults go in. Writing to a temporary file
first and installing it only once the command succeeded avoids leaving a
0-byte `/etc/systemd/system/ntsservercli.service` behind on a mistyped switch
(which systemd would treat as a masked unit):

```
tmp="$(mktemp)" && \
sudo /opt/ntsservercli/cloud.charging.open.NTSServer --systemd-unit --authorize-ssh-key root=/etc/ntsservercli/you.pub > "$tmp" && \
sudo install -m 0644 "$tmp" /etc/systemd/system/ntsservercli.service && \
rm -f "$tmp"
```

Every switch of [the README](../README.md#building-and-running-it) can go
there: `--hostname time.example.org`, `--upstream`, `--ntp-port`, ... NTS-KE
over TLS (TCP 4460), NTS-KE over SSH (TCP 4462) and NTP (UDP 123) listen on
every IPv4 address by default; the web interface (2361) and the admin command
line over SSH (22361) on 127.0.0.1 only, which is what a server on the internet
wants - `--any` opens both to every address, or `--ssh-listen <address>` binds
admin SSH alone. A port below 1024 - NTP's 123 among them - gets the unit
`CAP_NET_BIND_SERVICE`, and nothing else does; the server does not run as
root.


## 4. Start it

```
sudo systemctl daemon-reload
sudo systemctl enable --now ntsservercli
systemctl status ntsservercli
journalctl -u ntsservercli -f
```

`systemctl enable --now` returns once the server listens (`Type=notify`).
`journalctl -u ntsservercli -p warning` shows the warnings and worse only.

Already a time server on the machine - ntpd, ntpsec, chrony serving clients -
holds UDP 123, and the unit stays failed with exit code 1 and the reason in
the journal: it is not restarted, since starting again would change nothing.
Stop that server, or give the NTS server `--ntp-port`. A time *client* such as
systemd-timesyncd is no obstacle, and is still needed: the service is not
allowed to set the system clock (`ProtectClock=yes`).

Open the firewall for what clients use:

```
sudo ufw allow 4460/tcp
sudo ufw allow 4462/tcp   # if clients use NTS-KE / NTP over SSH
sudo ufw allow 123/udp
```


## Socket activation

Instead of binding its ports itself, the server can take them from systemd:
a `.socket` unit beside the service holds them, and systemd hands them over
when it starts the server. `--systemd-socket` writes that unit, with the same
switches as the service:

```
tmp="$(mktemp)" && \
sudo /opt/ntsservercli/cloud.charging.open.NTSServer --systemd-socket > "$tmp" && \
sudo install -m 0644 "$tmp" /etc/systemd/system/ntsservercli.socket && \
rm -f "$tmp"
sudo systemctl daemon-reload
sudo systemctl enable --now ntsservercli.socket ntsservercli.service
```

It holds NTP (`ListenDatagram=0.0.0.0:123`), NTS-KE over TLS
(`ListenStream=0.0.0.0:4460`, unless `--no-ntske-tls` or `"ntsKEOverTLS": false`
switched it off), NTS-KE / NTP over SSH (`ListenStream=0.0.0.0:4462`, unless
both `--no-ntske-ssh` and NTP over SSH are off) and NTP over TLS
(`ListenStream=...`, where `ntpOverTLS.port` or `--ntp-tls-port` sets one) on
the address and the ports the configuration file says - the `listen`,
`ntpPort`, `ntsKEPort`, `ssh.port` and `ntpOverTLS.port` of its `ntsServer`
section, with `--listen`, `--ntp-port`, `--ntske-port`, `--ntske-ssh-port` and
`--ntp-tls-port` over them; the port alone with `BindIPv6Only=both` for `any`,
which systemd binds for IPv6 and IPv4 at once - and the web interface and admin
SSH as the service has them. A comment above them says which file they came
from. The journal says which socket went where: *NTP answers on the socket(s)
systemd handed over*.

What it changes:

* The ports are open before the server is, and stay open while it restarts:
  a client asking meanwhile waits for its answer instead of being refused,
  and a port somebody else holds fails `systemctl start ntsservercli.socket`
  rather than the service.
* Port 123 is bound by systemd, so the server itself needs no capability for
  it. The service keeps `CAP_NET_BIND_SERVICE` all the same, so that it still
  starts without the `.socket` unit.
* Where the server hands out no time - with `--upstream`, before the upstream
  servers have given one, and after the holdover - the ports stay open with
  nobody answering: a client's request goes unanswered until it gives up,
  instead of being refused at once.
* The sockets are matched by their ports. A port changed in the
  configuration file afterwards - through the web interface, say - means a
  newly written `.socket` unit, then `sudo systemctl daemon-reload`,
  `sudo systemctl stop ntsservercli.service ntsservercli.socket` and
  `sudo systemctl start ntsservercli.socket ntsservercli.service`. Until then
  the server binds the new port itself, and from its next start on the socket
  of the old one, which no listener takes, is said as a warning in the
  journal.

The general rules of socket activation for every node are in
[WWCP_Node's README](../libs/WWCP_Node/README.md#socket-activation).


## 5. Reach it

Its command line, over SSH, through the server's own SSH:

```
ssh -J you@time.example.org -p 22361 root@127.0.0.1
```

Its web interface, through a tunnel, at http://127.0.0.1:2361/ on your own
machine:

```
ssh -L 2361:127.0.0.1:2361 you@time.example.org
```

The certificate NTS-KE shows is a self-signed one made at the first start
until the store has a TLS server identity for the server's name or direct PEM
files are configured - see [NTS-KE over TLS](../README.md#nts-ke-over-tls).
Under systemd it can either be uploaded on the **Server identities** page of
the web interface, or read directly from renewed PEM files with `--ntske-cert`
and `--ntske-key` (for example, copied into `/etc/ntsservercli/` by a certbot
deploy hook with group `ssl-cert`, mode `0640` and `SupplementaryGroups=ssl-cert`
in a `systemctl edit ntsservercli` drop-in, followed by
`systemctl reload ntsservercli` so the new certificate is served immediately
without restarting).


## Where things are

| | |
|---|---|
| `/opt/ntsservercli/` | the program, read-only to the service |
| `/etc/systemd/system/ntsservercli.service` | the unit |
| `/etc/systemd/system/ntsservercli.socket` | its ports, with socket activation |
| `/var/lib/ntsservercli/` | everything it keeps: `configuration.json`, the accounts, the certificate store, the admin SSH host key, `ntsServer/ntske-tls.pem`, `ntsServer/ssh_host_ed25519_key`, the cookie master keys in `ntsServer/masterKeys.json` and the response signing keys in `ntsServer/signingKeys.json` - the service's alone (0700) |
| `/var/log/ntsservercli/` | its log files, one per UTC day |

With `DynamicUser=yes` systemd keeps these two below `/var/lib/private/` and
`/var/log/private/` and links them; `sudo` reads them.

`configuration.json` is changed best through the web interface or the command
line, which take effect at once. Edited by hand, it takes effect at
`sudo systemctl restart ntsservercli`.


## Watchdog

The unit has `WatchdogSec=` commented out. To have systemd restart a server
that stops answering, in a drop-in that a newly written unit leaves alone:

```
sudo systemctl edit ntsservercli
```

```
[Service]
WatchdogSec=30s
```

The server then says `WATCHDOG=1` every 15 seconds.


## Updates

Build and copy again (steps 1 and the copy), then:

```
sudo systemctl restart ntsservercli
```

Everything it keeps survives in `/var/lib/ntsservercli`. Other switches mean a
newly written unit (step 3), then `sudo systemctl daemon-reload` and a restart.


## Removing it

```
sudo systemctl disable --now ntsservercli
sudo rm /etc/systemd/system/ntsservercli.service
sudo systemctl daemon-reload
```

With socket activation, the `.socket` unit first:

```
sudo systemctl disable --now ntsservercli.socket
sudo rm /etc/systemd/system/ntsservercli.socket
```

What it kept stays in `/var/lib/private/ntsservercli` and
`/var/log/private/ntsservercli` until it is deleted by hand.
