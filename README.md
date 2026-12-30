# NTSServerCLI

![The EV charging test environment, the NTS server (NTS) highlighted](docs/EVChargingTestEnvironment.svg)

[![CI](https://github.com/OpenChargingCloud/NTSServerCLI/actions/workflows/ci.yml/badge.svg)](https://github.com/OpenChargingCloud/NTSServerCLI/actions/workflows/ci.yml)
[![Nightly](https://github.com/OpenChargingCloud/NTSServerCLI/actions/workflows/nightly.yml/badge.svg)](https://github.com/OpenChargingCloud/NTSServerCLI/actions/workflows/nightly.yml)

One time server for a local network: NTS-KE over TLS 1.3 and over SSH, NTP and
NTP+NTS (NTPv4 and draft NTPv5), and optional NTP over TLS 1.3 and NTP over
SSH, with a web interface, a JSON API and a prompt, until 'quit' or Ctrl+C.

It hands out either the clock of the machine it runs on, or the time of a
group of upstream NTS servers it follows - asked over NTS-KE (TLS 1.3) and
NTP+NTS, so that the time arrives authenticated all the way from the upstream
server to the last client in the network. The key exchange is offered over
TLS, as RFC 8915 has it, and over SSH as well - the subsystem
`ntske/1@open.charging.cloud` of the white paper "NTS Key Establishment over
SSH" - so that a private network needs no PKI for NTS: a client holds the
server to its SSH host key, and the server lets a client in by its SSH key.

It is a sibling of [PKICLI](https://github.com/OpenChargingCloud/PKICLI),
[EVCLI](https://github.com/OpenChargingCloud/EVCLI) and the others, and is
built the same way. The time server itself - NTS-KE, NTP, the cookies, the
AEAD - is [Norn](https://github.com/Vanaheimr/Norn)'s; what every program of
the family has - the sign-in, the name servers (DNS), the groups of time
servers and the certificates they are held to, the SSH server with its
command line, and the log - is
[WWCP_Node](https://github.com/OpenChargingCloud/WWCP_Node); what is the NTS
server's own is in [NTSServer](https://github.com/OpenChargingCloud/NTSServer).


### Getting it

The libraries it is built from are submodules, so they have to come along:

```
git clone --recurse-submodules https://github.com/OpenChargingCloud/NTSServerCLI.git
```

If you already cloned it without them:

```
git submodule update --init --recursive
```

**On Windows**, turn long paths on first: `git config --global core.longpaths true`.


### Building and running it

.NET 11 and Node 22 or newer. The build runs `npm ci` and `npm run build` for
the web interface itself whenever its inputs changed, and embeds it into the
assembly; `-p:SkipFrontendBuild=true` builds the rest alone.

```
dotnet build NTSServerCLI.slnx
dotnet run --project NTSServerCLI
```

or `./run.sh`, which takes the same switches. `--help` lists all of them.
Without a configuration file it hands out this machine's clock on the
standard ports - NTS-KE (TLS) on TCP 4460, NTS-KE (SSH) on TCP 4462 and NTP
on UDP 123, on every IPv4 address - and serves its web interface, its JSON
API and its admin command line over SSH on 127.0.0.1 only:
http://127.0.0.1:2361/ and port 22361 (`--any` for every address, or
`--ssh-listen <address>` for the admin SSH server alone). At the first start
it makes one account, `root`, and shows its password once, on the console.

Two things stand in the way of the standard ports:

* **On Windows**, the Windows Time service holds UDP 123 while it runs. Stop
  it (`net stop w32time` as an administrator), or give NTP another port with
  `--ntp-port`.
* **On Linux**, a port below 1024 takes `CAP_NET_BIND_SERVICE`:
  `sudo setcap cap_net_bind_service=+ep $(readlink -f $(which dotnet))`, or a
  systemd unit with `AmbientCapabilities=CAP_NET_BIND_SERVICE`.
  `--systemd-unit` writes one: the rest of the command line becomes its
  `ExecStart=`, and it has that capability wherever NTP, NTS-KE, the web
  interface or SSH are on a port below 1024. Started by it the server tells
  systemd when it listens (`Type=notify`), has no prompt at the console - the
  command line is served over SSH - and keeps everything in
  `/var/lib/ntsservercli` and its log files in `/var/log/ntsservercli`.
  `--systemd-socket` writes the `.socket` unit beside it: systemd then binds
  NTP and NTS-KE - with the web interface and SSH - and hands them over, and
  the time server answers on those sockets instead of binding its own. Both
  take the address and the ports of NTP and NTS-KE from the configuration
  file the service reads - `/var/lib/ntsservercli/configuration.json`, or what
  `--config` names -, with the command line over it.
  [docs/systemd.md](docs/systemd.md) says how to install it that way, step by
  step.

Every switch of the time server says for one start what the `ntsServer`
section of the configuration file says for every start:

| switch | |
|---|---|
| `--local` | hand out this machine's clock |
| `--upstream [<group>]` | hand out the time of an NTS group of the node, `legal` by default |
| `--ntske-port <n>` | the TCP port of NTS-KE over TLS (4460) |
| `--ntske-cert <file>` | PEM file with the TLS server certificate and intermediates for NTS-KE and NTP over TLS (`fullchain.pem`), reloaded automatically on change or `systemctl reload` |
| `--ntske-key <file>` | PEM file with the matching private key where it lives separately (`privkey.pem`) |
| `--no-ntske-tls` | no NTS-KE over TLS (key exchanges over SSH alone) |
| `--ntp-port <n>` | the UDP port of NTP (123) |
| `--no-plain-ntp` | ignore unauthenticated UDP NTP requests (NTS-authenticated NTP alone) |
| `--ntpv5` | answer draft NTPv5 requests alongside NTPv4 |
| `--ntp-tls-port <n>` | serve NTPv4 over TLS 1.3 (BSI TR-03109-5 § 7, ALPN `ntp`) on this TCP port |
| `--ntp-tls-client-cert` | require NTP-over-TLS clients to present a client certificate chaining to a `clientRoot` |
| `--tsa-port <n>` | serve an RFC 3161 Time Stamp Authority (Urdr) over HTTP/HTTPS on this TCP port |
| `--tsa-path <path>` | HTTP path of the RFC 3161 TSA endpoint (`/tsa`) |
| `--tsa-tls` | serve the RFC 3161 TSA endpoint over HTTPS using the server's TLS identity |
| `--tsa-ordering` | set RFC 3161 `ordering = true` and guarantee strictly monotonic `genTime` values |
| `--tsa-policy <oid>` | default TSA policy OID issued when a request names none |
| `--listen <address>` | where NTS-KE (TLS and SSH), NTP, NTP over TLS and TSA listen (0.0.0.0; `any` for IPv6 as well) |
| `--hostname <name>` | the name clients reach this server by |
| `--ntske-ssh-port <n>` | the TCP port of the dedicated time-service SSH listener for NTS-KE and NTP over SSH (4462) |
| `--no-ntske-ssh` | no NTS-KE over SSH |
| `--ntp-over-ssh` | serve NTP over SSH (`ntp@open.charging.cloud`) on the dedicated time-service SSH listener |
| `--ssh-listen <address>` | bind address of the admin SSH server independently of the web interface (default: 127.0.0.1, or `any` with `--any`) |


### The configuration

`configuration.json` below the repository root, or what `--config` names. The
section of the time server, with every key and its default:

```json
{
  "ntsServer": {
    "listen":          "0.0.0.0",
    "ntsKEOverTLS":    true,
    "ntsKEPort":       4460,
    "tls":             { "fullchain": null, "privateKey": null },
    "ntpPort":         123,
    "plainNTP":        true,
    "ntpv5":           false,
    "interleavedMode": "everyone",
    "hostname":        "time.lan",
    "ntpServer":       null,
    "timeSource":      "local",
    "local":           { "stratum": 1, "referenceId": "LOCL", "rootDispersionMs": null },
    "upstream":        { "group": "legal", "pollSeconds": 64, "stepThresholdMs": 128,
                         "maxSlewPPM": 500, "holdoverMinutes": 60 },
    "rateLimit":       false,
    "rateLimiter":     { "minimumIntervalSeconds": 2, "burst": 8,
                         "kissIntervalSeconds": 30, "maxKissesPerSecond": 4 },
    "access":          { "allow": [], "deny": [] },
    "ntpOverTLS":      { "port": null, "clientCertificates": false, "idleTimeoutSeconds": 30 },
    "tsa":             { "port": null, "path": "/tsa", "tls": false, "policy": "1.3.6.1.4.1.99999.1.1",
                         "acceptedPolicies": [], "acceptedHashAlgorithms": [ "SHA256", "SHA384", "SHA512" ],
                         "ordering": false, "accuracyMs": null, "maxRequestBytes": 16384 },
    "ssh":             { "enabled": true, "port": 4462, "ntp": false,
                         "clients": [ { "name": "cs001", "keys": [ "ssh-ed25519 AAAA... cs001" ], "enabled": true } ] }
  }
}
```

A key nobody knows - at the top or in any nested object - or a value that
cannot be followed, stops the start with what is wrong - a typo in
`timeSource` or `upstream.group` would otherwise be a server that quietly
hands out the local clock while somebody believes it follows the PTB.

* `ntsKEOverTLS` switched off closes TCP 4460 altogether, for deployments
  where key exchanges run over SSH alone.
* `tls` (`"store"`, or `{ "fullchain": "<file>", "privateKey": "<file>" }`)
  points NTS-KE over TLS and NTP over TLS directly at PEM files on disk (such
  as certbot's `fullchain.pem` and `privkey.pem`, relative paths resolved beside
  `configuration.json`); `--ntske-cert` and `--ntske-key` override it for one
  start.
* `plainNTP` switched off silently drops unauthenticated UDP queries and
  answers NTS-authenticated NTP alone (`ntpPlainRequestsIgnored` counts what
  was dropped); `ntpv5` enables draft IETF NTPv5 alongside NTPv4;
  `interleavedMode` (`"everyone"`, `"authenticatedOnly"` or `"disabled"`)
  governs RFC 9769 interleaved transmit timestamps.
* `hostname` is what the self-signed TLS identity of NTS-KE is made out to,
  beside the machine's own name and `localhost`.
* `ntpServer` - `"host"` or `"host:port"` - is the NTP server the key exchange
  names to its clients (RFC 8915 § 4.1.7/4.1.8). Without it nothing is named
  and a client asks the host it made the key exchange with, on port 123; with
  an NTP port other than 123 and a `hostname`, that host and port are named.
* `local` is what the answers say of the clock in local mode. Stratum 1 and
  `LOCL` are Norn's defaults; a machine whose own clock is kept by an NTP
  client of the operating system from a stratum-n server is honestly
  stratum n+1.
* `rateLimit` answers a client that asks too often with a RATE kiss-o'-death
  (RFC 8633 § 5.4), tuned by `rateLimiter`; `access` restricts UDP NTP,
  NTS-KE over TLS, NTS-KE/NTP over SSH and NTP over TLS by IP/CIDR allow and
  deny lists (RFC 8633 § 5.1, longest-prefix / allow-over-broader-deny).
* `ntpOverTLS` serves length-prefixed NTPv4 over TLS 1.3 (BSI TR-03109-5 § 7,
  ALPN `ntp`) on the given TCP port, presenting the same server identity as
  NTS-KE over TLS; with `"clientCertificates": true`, clients must present a
  certificate chaining to a `clientRoot` in the node's certificate store.
* `tsa` serves a co-located RFC 3161 Time Stamp Authority ([Urdr](https://github.com/Vanaheimr/Urdr))
  over HTTP (or HTTPS with `"tls": true`, presenting the server's TLS identity)
  on the given TCP port and path, drawing its timestamps from the server's
  disciplined clock and failing closed while unsynchronized. Its signing
  certificate (carrying the critical `id-kp-timeStamping` EKU) is kept in
  `ntsServer/tsa-signing.pfx`, downloadable as PEM at `<path>/certificate.pem`
  (and `/api/v1/ntsServer/tsa/certificate.pem`), and can be replaced live with
  a CA-issued PEM chain or PKCS#12 bundle (or rotated to a new self-signed
  certificate) on the **Time server** page or via `/api/v1/ntsServer/tsa/certificate`.

Everything but `ssh` and `tls` (whose filesystem paths are named only on disk
or on the command line) can also be changed while the server runs - on the
**Settings** page of the web interface, or with `PUT /api/v1/ntsServer/settings`
- and is in effect at once:

* other ports, another address, another NTP server named or rate limiting
  switched are answered by a server made anew; a port somebody else has
  refuses the change, with nothing changed and the server that answered still
  answering;
* another `hostname` makes the self-signed identity anew, which a client that
  holds the server to its fingerprint has to be told;
* `timeSource` switched to `upstream` stops answering until the group has
  given a time; switched back to `local`, the time handed out is the
  machine's clock again at once, by as much of a jump as the two were apart;
* `local` is answered at once in local mode, by the server that runs - a
  description of the clock is handed to it, not a server made anew for it -
  and `upstream` followed from the next round in upstream mode - which is
  asked at once, not at the end of the poll interval before.

Only what changed is written into the section, and a value taken away is
taken out of it, so that it reads as the default. What a switch of this start
sets - `--ntp-port`, `--upstream`, ... - is never written back: changed here
anyway, it is in effect and saved, and the answer says that the switch wins
again at a start with it.


### Where the time comes from

**Local mode** hands out the clock of this machine, exactly as the operating
system keeps it - which is right where something else keeps that clock well:
a GPS receiver, chrony, the Windows Time service.

**Upstream mode** follows one of the node's NTS groups, the `nts` section
every program of this family has. Without one it is the PTB's four, of which
two have to answer:

```json
"nts": { "groups": {
  "legal": { "servers": [ "ptbtime1.ptb.de", "ptbtime2.ptb.de",
                          "ptbtime3.ptb.de", "ptbtime4.ptb.de" ],
             "minServers": 2 },
  "upstream": { "servers": [ "time.cloudflare.com", "nts.netnod.se" ], "minServers": 1 }
} }
```

`"upstream": { "group": "upstream" }` in the `ntsServer` section follows the
second one instead. The servers, their ports, the certificates they are held
to (`certificateFingerprints`, `rootFingerprints`, `trustOnFirstUse`) and
everything else about them are written there, as every node writes its time
servers - see the README of WWCP_Node. Their key exchange is TLS 1.3, held to
the roots the machine trusts or to a TLS root of the node's own store for
`nts`, which is how an upstream server with a self-signed certificate is
believed.

An upstream server that is an NTS server of this kind - or anything else
built on Norn - can be held to its signature as well:

```json
"upstream": { "servers": [ { "hostname": "time1.lan", "signedResponses": true } ],
              "minServers": 1 }
```

It is then asked for a signed response after every measurement (see
[Signed responses](#signed-responses)), and its answer counts only where that
signature checks against a public key its key exchange named: a server that
signs nothing, signs with a key that is not its own, or with one it did not
name, counts neither toward the quorum nor in the median, and the log says
why. Every signed response goes into the metrological log, the response
itself among it - the evidence of what the time handed out rests on. The
PTB's servers and every other NTS server sign nothing; asked to, they would
never be followed.

**This machine's clock is never set.** The time handed out runs on the
machine's stopwatch - unaffected by whatever else sets the wall clock - and a
correction on top of it:

* every poll interval the group is asked, band by band, and the median of the
  authenticated answers is taken once the quorum has answered: a single server
  that lies cannot move the clock. A server that says it is not synchronized
  itself - leap indicator 3, stratum 16 - gives no answer at all here: Norn's
  NTS client turns it away, so it counts neither toward the quorum nor in the
  median, and a band of only such servers is passed over for the next.
  Answers further apart than the group's maximum deviation are a time only
  where a majority of them - and as many as the quorum - agree within it; the
  time is then the median of that majority, and otherwise the round has no
  time and says that the servers disagree;
* the first time is **stepped** to, before anything is handed out - nothing is
  answered at all, NTS-KE included, before the group has given a time;
* from then on every difference is **slewed** away by the next round, never
  faster than 500 ppm, so that time handed out never jumps and never runs
  backwards; the rate of the machine's oscillator is estimated from the last
  sixteen rounds;
* a round further off than 128 ms is passed over as an outlier; three in a row
  are the truth, and are stepped to, with a warning in the log;
* without a usable round for longer than the holdover (one hour), the time is
  no longer handed out as synchronized: nothing is answered until the group
  gives a time again.

The answers say stratum one below the upstream server closest to the median -
always one of those the median was taken from - name it by its address as the
reference (RFC 5905 § 7.3), and add its root delay and dispersion to what the
way there and the measuring add. They say it as every round measured it: the
server that answers is told so, and goes on answering; the log says it only
where a client would see the difference - another stratum or leap indicator at
once, another server or a root delay or dispersion off by a factor of two at
most every fifteen minutes.

**Leap seconds** the upstream servers announce are passed on and made:

* a round announces one when more than half of its authenticated answers say
  so with their leap indicator (1 inserted, 2 deleted) - a single server
  cannot have one made, and a server that does not announce it counts against
  it;
* it is taken up only on the last day of a month, at whose end it is made: a
  client that hands the leap indicator to its kernel (adjtimex's `STA_INS`)
  has the second made at the end of the day it was told, whatever day that is;
* from then on the answers announce it, and at midnight - as the time handed
  out reads it - the clock repeats 23:59:59, or skips it for a deleted second,
  whether the upstream servers can be reached then or not; it is announced no
  longer from that instant on;
* a group that withdraws it before midnight has it not made. Where the
  upstream servers made a second that was not announced here, or did not make
  one that was, the clock is found a second off and stepped after three
  rounds, as it would be for any other reason.

The offsets are measured leap seconds aside, so that a leap second does not
end up in the rate of the oscillator. In local mode, leap seconds are the
business of whatever keeps the machine's clock.

The node's own check of the clock against its legal group - every 15 minutes,
in the log and in the metrological log - measures the time handed out, not
the machine's clock below it.


### NTS-KE over TLS

The certificate NTS-KE shows is a TLS server identity of the node's
certificate store where one is there - made out to the name clients reach this
server by, by the PKI next door or anybody else:

```
dotnet run --project NTSServerCLI -- --import-certificate tlsServerIdentity=time.lan.p12
```

An identity told it is for `ntske` is shown here (and on NTP over TLS) only;
one told nothing is shown on every listener. Intermediate CA certificates in
the imported PEM or PKCS#12 file are sent in order during TLS handshakes, and
ECDSA (P-256, P-384, P-521), RSA (2048 bits or wider), Ed25519 and Ed448
private keys are supported.

Alternatively, where an ACME client such as certbot or `acme.sh` renews PEM
files on disk, pass them directly with `--ntske-cert` and `--ntske-key` (or in
`"ntsServer": { "tls": { "fullchain": "...", "privateKey": "..." } }`):

```
dotnet run --project NTSServerCLI -- \
    --ntske-cert /etc/letsencrypt/live/time.example.org/fullchain.pem \
    --ntske-key  /etc/letsencrypt/live/time.example.org/privkey.pem
```

`--ntske-key` may be omitted when the private key is inside the `--ntske-cert`
file. The files are checked by SHA-256 content digest every ten seconds - and
immediately on `systemctl reload` (`SIGHUP`) - and swapped in without
restarting the listener. If half of a renewal is on disk (the certificate
replaced and the key not yet), the previous valid certificate continues to be
served and the warning is recorded in the log and on the status page.

Without external PEM files or a store identity, a **self-signed** identity is
made at the first start and kept in `ntsServer/ntske-tls.pem` beside the
configuration file, for three years. A
client has to be told to trust it: by its SHA-256 fingerprint, which the
banner, the log and `timeServer` show, or by the file - for chrony:

```
server time.lan iburst nts
ntstrustedcerts /etc/chrony/time.lan.pem
```

with only the certificate block of the file copied over - never the private
key below it.

The master keys the cookies are sealed with are kept beside it, in
`ntsServer/masterKeys.json`: a new one every day, and those of the last seven
days as well, so that the cookies a client holds outlive a restart of the
program and the server made anew for other ports, address or settings.
Whoever reads them can open every cookie, and with it the keys its client
authenticates time with - so the directory and the file are the owner's alone,
and a key is gone from the file once it is forgotten.

`masterKeys rotate` at the prompt seals the cookies with a new key from then
on; the earlier keys still open their cookies until their seven days are over,
so the clients move on with the cookies NTP hands them. `masterKeys rotate
forget` is for a key that may have been read: every earlier key is forgotten
at once, in the file as well, and every client makes a new key exchange.
`masterKeys` shows the keys kept - their ids and validity, never their values.


### Signed responses

A client may ask for a response signed as well as authenticated - signed with
a key whose public half its key exchange hands it, so that it can show a third
party what time this server gave it. The keys are kept in
`ntsServer/signingKeys.json`, the owner's alone like the master keys: whoever
reads them can sign a time in this server's name. The first start makes one
(ECDSA over P-256, SHA-256), valid at once and without end; a response that
asks for no key in particular is signed with the valid key that began last,
one that asks for a key by its id with that key.

```
signingKeys                 every key: its id, from when to when, what it is now, its public key
signingKeys new             a new key, signing a day from now on - its public key handed out until then
signingKeys new now         a new key, signing at once: for a key that may have been read
signingKeys retire 1        the key signs nothing from now on, and its public key is no longer handed out
```

A new key begins a day later, so that the clients have learnt its public key
from a key exchange before it signs; the key before it goes on signing until
then, and afterwards where a client asks for it by its id, until it is retired.
A key is never deleted, only retired, so that what a client was told keeps its
meaning. The keys are handed to every server made, one made anew for other
settings among them, and outlive a restart. A key file that cannot be read is
left as it is, with an error in the log, and nothing is signed until
it is mended.


### NTS-KE over SSH

The subsystem `ntske/1@open.charging.cloud` on the time server's **dedicated**
SSH listener (TCP 4462 by default, configurable via `ntsServer.ssh.port` or
`--ntske-ssh-port`), separate from the node's admin SSH server on 22361. It
behaves like NTS-KE over TLS: it binds `ntsServer.listen` (`0.0.0.0` by
default, or `--listen`), obeys `ntsServer.access`, only answers while the time
server is synchronized and serving, uses its own Ed25519 host key
(`ntsServer/ssh_host_ed25519_key`), runs even when admin SSH is off
(`--no-ssh`), and exposes no shell, exec, SFTP or port forwarding. Two kinds of
login may use it:

* **NTS clients** of the `ntsServer` section: a machine signs in under its name
  with one of its keys, and the node confines it to the key exchange - no
  terminal, no command line, no SFTP. Each key is an `authorized_keys` line, so
  that `from="192.168.1.0/24"` and `expiry-time="20271231"` in front of it hold
  as OpenSSH holds them. A line with `cert-authority` is the key of an SSH CA:
  the user certificates it signs let the client in where they name it - or,
  with `principals="..."` on the line, one of the names there - and what such a
  certificate confines a session to holds as well. At the prompt:

  ```
  ntsClients add cs001 ssh-ed25519 AAAA... cs001
  ntsClients add cs002 cert-authority,principals="station-2" ssh-ed25519 AAAA... station CA
  ntsClients remove cs001 [<fingerprint>]
  ntsClients disable cs001
  ntsClients ssh off
  ntsClients ntp on
  ```

  `ntsClients` lists each client with its keys, when it was last served -
  from where, with which option of the white paper and how many cookies - and
  when it was last turned away and why; so for every account that made a key
  exchange. The log says each key exchange as well.

* **Accounts** of the node with a role that may run `ntske` - the
  administrators, and the role `ntsclient`, which may do nothing else.

A client holds the server to its SSH host key, which the banner shows. The
key exchange runs as over TLS; NTP afterwards is the same, and the NTP server
cannot tell over which channel the keys were agreed. OpenSSH's `ssh -s` with
the subsystem name speaks it as well. With `"ntp": true` in `"ssh"` (or
`--ntp-over-ssh`, or `ntsClients ntp on`), the same clients and accounts may
also query time directly over SSH on the subsystem `ntp@open.charging.cloud`,
without UDP.


### The prompt

Beside every node's commands - `syncNTS` and `listNTSGroups` among them, which
ask and show the upstream servers - the NTS server has:

* `timeServer` - what it listens on, the SSH host key a client holds it to,
  where its time comes from, how far that was from the upstream servers, the
  master key the cookies are sealed with, the key the responses are signed
  with, and how much it answered - how many responses signed among it;
* `timeServer sync` - ask the upstream servers now;
* `ntsClients ...` - the machines that may make key exchanges over SSH, and
  when each was last served;
* `masterKeys [rotate [forget]]` - the master keys of the cookies, and a new
  one from now on;
* `signingKeys [new [now] | retire <id>]` - the keys the responses are signed
  with, a new one, and one retired.

Who signs in for the prompt is an account of the node on the admin SSH server
(22361 by default, bound to `127.0.0.1` unless `--ssh-listen` or `--any` is
given); an NTS client never reaches it, and the dedicated NTS-KE SSH listener
(4462) never opens a shell. Every change is logged with whoever made it.

The prompt is the console's, and every account's over SSH:
`ssh -p 22361 root@127.0.0.1`. The commands are the NTS server's and not this
program's: they live in `libs/NTSServer/NTSServer/CommandLine/`, the node hands
them to whoever signs in over SSH by itself, and `libs/NTSServer` tests them -
so that an NTS server run by another program can be told the same.


### The web interface

| | |
|---|---|
| **Time server** (`/ntsServer`) | whether it answers and since when; what it hands out - this machine's clock, or the time of an NTS group on a clock of its own, with its correction and frequency - and what the answers say of it: stratum, reference, root delay and dispersion, leap indicator; in upstream mode the last round - synchronized since, the server closest to the median, how many answered, offset, the error being slewed, jitter and spread, rounds, outliers and steps, and a leap second announced and what is made of it - and **Ask them now**; the certificate NTS-KE over TLS shows, with its SHA-256 fingerprint and its PEM to copy or download for a client to trust; where NTP answers and what the key exchange names; NTS-KE over SSH in a few lines, with how many key exchanges it served and turned away since the start; the master keys of the cookies - their ids, from when and until when each is kept, which one seals now, never their values - with **New master key** and **New key, and forget the others**; the keys the responses are signed with - their ids, their public keys, from when and until when, which one signs now and which is next - with **New signing key**, **New key, signing at once** and **Retire**; and how much it answered |
| **Settings** (`/ntsServer/settings`) | where the time comes from - this machine's clock and what the answers say of it, or an NTS group and how it is followed - what is listened on, and the names it goes by; saved whole, changed where it differs, and in effect at once, with what has to be known of it said below: a port the clients are to be told, a certificate made anew, a switch of the start that says otherwise |
| **NTS clients** (`/ntsServer/clients`) | NTS-KE over SSH - whether it is served, where, its subsystem and the host key a client holds the server to - switched on and off; the machines that may make key exchanges over SSH, each key with its fingerprint, its comment and its options, the key of an SSH CA marked as one, with the names its certificates have to be made out to; beside each client when it was last served - from where, with option A or B of the white paper, the AEAD algorithm, how many cookies - and when it was last turned away and why, since the start; the accounts of the node that made key exchanges under their own names, so too; a client added with its first key, another key of one added, a key removed, a client switched off and on, and removed |
| **Configuration** | what the NTS server is running and its `ntsServer` section as it is in effect, and below it the **DNS client**, the **Upstream time servers** (the node's NTS groups), the **SSH server**, the **Trusted certificates**, **Identities** and **Server identities** of the node itself - the TLS identity NTS-KE shows among them |
| **Logs** | the log as it happens |

Every change on the Settings and the NTS clients page is in effect at once and
written into the `ntsServer` section of the configuration file: a client
switched off or removed makes no key exchange from then on, and a session of
it that is open ends. Whoever may only read sees everything and changes
nothing; **Ask them now** takes a role that may run `nts`, a change of the
settings or of the NTS clients or a new master or signing key one that may
edit `timeserver`. A new master key that forgets the others is asked about
first: every client makes a new key exchange after it. So are a signing key
that signs at once - a client that has made no key exchange since cannot check
it - and a signing key retired. The key exchanges are counted
since the program started; what lasts is in the log.

`--frontend libs/NTSServer/NTSServer/Frontend/dist` serves the web interface
from the directory instead of the assembly, for `npm run watch` there.


### The JSON API

Every node's below `/api/v1`, and the time server's:

| | |
|---|---|
| `GET /api/v1/ntsServer` | how the time server stands, the certificate of NTS-KE in PEM among it, the master keys kept, the signing keys with their public keys and each NTS client's last key exchange |
| `GET /api/v1/ntsServer/settings` | the `ntsServer` section as it is in effect |
| `PUT /api/v1/ntsServer/settings` | the section or any part of it but `ssh` - a `null` is the default - in effect at once and saved where it changed; answered `{ "settings", "changed": [ "ntpPort", "upstream.group", ... ], "notes" }`, 400 for what is no setting, 409 for a port somebody else has, with nothing changed |
| `POST /api/v1/ntsServer/sync` | ask the upstream servers now |
| `GET /api/v1/ntsServer/ssh` | NTS-KE over SSH and the NTS clients, each key with its fingerprint, each client - and each account that made key exchanges - with its last key exchange |
| `PUT /api/v1/ntsServer/ssh` | `{ "enabled", "port", "ntp", "clients": [ { "name", "keys": [ <authorized_keys line> ], "enabled" } ] }` - what it changes, and nothing else; answered as `GET` (409 if the new port is taken) |
| `POST /api/v1/ntsServer/masterKeys/rotate` | `{ "forget" }` - seal the cookies with a new master key from now on, and with `"forget": true` forget every earlier one at once; answered with the new key and the keys kept, never a value |
| `POST /api/v1/ntsServer/signingKeys` | `{ "atOnce" }` - a new signing key, beginning a day from now, or at once; answered `{ "made", "signingKeys" }`, never a private key |
| `POST /api/v1/ntsServer/signingKeys/retire` | `{ "id" }` - the key signs nothing from now on; answered `{ "retired", "signingKeys" }`, 404 for a key nobody has or one retired already |


### Who may do what

Two resources beside the node's: `timeserver` - read, how the time server
stands; edited, its settings, its NTS clients, NTS-KE over SSH, its master keys and its signing keys - and `ntske` - run, a key
exchange over SSH by an account. Two roles beside the node's viewer and
administrators: `operator`, who reads everything and asks the name and time
servers, and `ntsclient`, who makes key exchanges and nothing else.


### Where things are

| | |
|---|---|
| `NTSServerCLI/` | the command line: the time server's own switches, and its lines of what the console says at a start |
| `NTSServerCLITests/` | tests of `NTSServerCLI` itself: switches, `--systemd-unit` and `--systemd-socket`, port conflicts and a live start and stop |
| `docs/systemd.md` | how to install it as a systemd service |
| `libs/NTSServer/` | the NTS server itself - its settings, the clock it hands out, Norn's server around it, NTS-KE over SSH, its JSON API, what can be typed at it (`timeServer`, `ntsClients`, `masterKeys` and `signingKeys`) - and its tests |
| `libs/NTSServer/NTSServer/Frontend/` | the web interface: TypeScript and SCSS, bundled by webpack |
| `libs/WWCP_Node/` | what every one of these programs shares: the configuration file, the log, name resolution and the time, the certificate store, who may sign in, the command line over SSH, and the switches, the usage and the banner every node has |
| `libs/WWCP_Core/` | of WWCP Core only WWCP_CoreData: the networking node, its connections over WebSockets and SSH, and the signed messages WWCP_Node builds on |
| `libs/Norn/` | NTS and NTP: the key exchange over TLS and over SSH, the cookies, the AEAD, the server and the client |
| `libs/Hermod/` | the network below all of them: HTTP, TLS, SSH and DNS |
| `libs/Styx/`, `libs/Urdr/` | the basics below that, and time stamps (RFC 3161), which WWCP_Node takes from Urdr |
| `libs/MetrologicalCBOR.NET/`, `libs/COSE.NET/`, `libs/TOTP.NET/` | what Styx, WWCP_Core and Hermod need beside them: CBOR with units, signatures, one-time passwords |
| `.github/workflows/` | what runs on every push, and what runs at night |

The command line is this program's vocabulary and nothing else - the switches
it is started with. What a time server *is*, what it does, and what it can be
told at its prompt, lives in `libs/NTSServer`.


### Its tests

```
dotnet test libs/NTSServer/NTSServerTests/NTSServerTests.csproj
dotnet test NTSServerCLITests/NTSServerCLITests.csproj
```

The settings, the clock and how it is slewed, leap seconds - when one counts,
and the instant it is made - NTS-KE over TLS and over SSH followed by
NTP+NTS - asked by Norn's own client - cookies that outlive a restart and a
server made anew, a server that answers described anew and showing another
certificate without being made anew, signed responses checked by a client
across a restart, the signing keys made and retired at the prompt and over the
JSON API, a second server following the first upstream - passing on and making
a leap second the first announces at the end of a month, not following it
where it says it is not synchronized itself, nor where it was asked for signed
responses and signs none, nor described by a server the others outvoted, and
servers that disagree said to disagree - the settings changed while running -
other ports answered on at once, a port somebody else has changing nothing, a
switch of the start never written back, local mode to upstream and back, and
who may change them - the commands of the prompt, typed at the console and
over SSH, where an operator may look but not change - and WWCP_Node's
conformance suite asked of an NTS server, its web interface among it. Nothing
in them leaves the machine. The web interface's own tests - its pages drawn
against a stand-in server, and the rules every page of every kind of node is
held to - are run by node, in `libs/NTSServer/NTSServer/Frontend`:

```
npm run typecheck
npm run typecheck:test
npm test
```

**CI** runs them on every push, beside the node's own tests, on Windows and on
Debian 13; on Debian it then starts the server and asks it: `/` must be the
embedded web interface, the JSON API must be shut to anybody not signed in,
SSH must answer, NTS-KE must agree to TLS 1.3 with the ALPN `ntske/1`, and NTP
must answer at stratum 1. **Nightly** runs
every test of every library at the commits pinned here - but for those that
ask real name and time servers on the Internet - and builds and tests once
more with every library at its newest commit, to say what advancing them
would cost.


## Your participation

This software is Open Source under the **Affero GPL 3.0 license**.
We appreciate your participation in this ongoing project, and your help to
improve it and the e-mobility ICT in general. If you find bugs, want to
request a feature or send us a pull request, feel free to use the normal
GitHub features to do so (for security vulnerabilities, please follow
[SECURITY.md](SECURITY.md) instead of opening a public issue). For
contributions please read the
[Contributor License Agreement](Contributor%20License%20Agreement.txt)
carefully and send us a signed copy or use a similar free and open license.
