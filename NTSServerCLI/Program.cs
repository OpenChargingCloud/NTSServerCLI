/*
 * Copyright (c) 2026 GraphDefined GmbH <achim.friedland@graphdefined.com>
 * This file is part of NTSServerCLI <https://github.com/OpenChargingCloud/NTSServerCLI>
 *
 * Licensed under the Affero GPL license, Version 3.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 *     http://www.gnu.org/licenses/agpl.html
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 */

#region Usings

using org.GraphDefined.Vanaheimr.Hermod;
using org.GraphDefined.Vanaheimr.Norn.NTP;
using org.GraphDefined.Vanaheimr.Norn.NTS;

using cloud.charging.open.protocols.WWCP.Node;
using cloud.charging.open.protocols.WWCP.Node.CommandLine;
using cloud.charging.open.protocols.WWCP.Node.Configuration;
using cloud.charging.open.protocols.WWCP.Node.Systemd;

using cloud.charging.open.NTSServer.CommandLine;

#endregion

namespace cloud.charging.open.NTSServer
{

    /// <summary>
    /// One NTS server, with its web interface and a prompt, until 'quit',
    /// Ctrl+C or SIGTERM.
    /// </summary>
    /// <remarks>
    /// What every kind of node's program does is the node's: the switches and
    /// the words -h explains them with, why it could not be set up or could not
    /// start, what goes into the certificate store, the banner and the prompt.
    /// What is left here is the time server's: the switches that say for one
    /// start what the "ntsServer" section says for every start, and what the
    /// banner says of NTS-KE, NTP and the time source.
    /// </remarks>
    public class Program
    {

        #region (internal static) Usage

        /// <summary>
        /// What -h shows: every node's switches, in an NTS server's words, and
        /// the time server's own.
        /// </summary>
        internal static readonly NodeUsage Usage = new (

            Program:               "NTSServerCLI",
            Kind:                  NTSServerNode.NTSServerKind,
            DefaultPort:           NTSServerNode.DefaultHTTPPort,
            FrontendSources:       "libs/NTSServer/NTSServer/Frontend",
            ConfigurationSays:     "where the time server, its NTS clients, the name servers and the groups of time servers of this " +
                                  $"NTS server live (default: {WWCPConfigFile.DefaultFileName} below the repository root). Without the file " +
                                   "it hands out this machine's clock on the standard ports, and follows nobody; the \"ntsServer\" section " +
                                   "says otherwise - see the README.",
            CertificateKinds:      NTSServerNode.CertificateKinds,
            Synopsis:              [ "[--local | --upstream [<group>]]", "[--ntske-port <n>]",
                                     "[--ntske-cert <file> [--ntske-key <file>]]", "[--no-ntske-tls]",
                                     "[--ntp-port <n>]", "[--no-plain-ntp]", "[--ntpv5]",
                                     "[--ntp-tls-port <n> [--ntp-tls-client-cert]]",
                                     "[--tsa-port <n> [--tsa-path <path>] [--tsa-tls] [--tsa-ordering] [--tsa-policy <oid>]]",
                                     "[--listen <address>]", "[--hostname <name>]",
                                     "[--ntske-ssh-port <n>]", "[--no-ntske-ssh]", "[--ntp-over-ssh]" ],
            AfterTheWebInterface: [
                .. NodeUsage.Wrap("The time server - each of these says for this start what the \"ntsServer\" section of the " +
                                  "configuration file says for every start:",
                                  "",
                                  ""),
                .. NodeUsage.Switch("--local",               "hand out this machine's clock, as the operating system keeps it."),
                .. NodeUsage.Switch("--upstream [<group>]",  "hand out the time of a group of upstream NTS servers, asked over NTS-KE " +
                                                             "(TLS 1.3) and NTP+NTS: one of the node's NTS groups, \"legal\" - the PTB's " +
                                                             "four, unless the \"nts\" section names others - by default. This machine's " +
                                                             "clock is measured, never set: what is handed out is corrected, and nothing " +
                                                             "is handed out before the group has given a time."),
                .. NodeUsage.Switch("--ntske-port <n>",      $"the TCP port of NTS-KE over TLS 1.3 (default: {TimeServerSettings.DefaultNTSKEPort})."),
                .. NodeUsage.Switch("--ntske-cert <file>",   "the PEM file with the TLS server certificate and its intermediates that NTS-KE over TLS 1.3 " +
                                                             "(and NTP over TLS) shows - certbot's fullchain.pem - read again when it changes or on " +
                                                             "'systemctl reload', without a restart, and the certificate before kept where the new one does not read."),
                .. NodeUsage.Switch("--ntske-key <file>",    "the private key that goes with it, where that is in a file of its own - certbot's privkey.pem."),
                .. NodeUsage.Switch("--no-ntske-tls",        "do not serve NTS-KE over TLS 1.3 (key exchanges over SSH alone)."),
                .. NodeUsage.Switch("--ntp-port <n>",        $"the UDP port of NTP and NTP+NTS (default: {TimeServerSettings.DefaultNTPPort}). " +
                                                             "On Windows the Windows Time service keeps 123 while it runs; on Linux a port " +
                                                             "below 1024 takes CAP_NET_BIND_SERVICE. With another port, give --hostname too, " +
                                                             "so that the key exchange can tell clients where NTP is."),
                .. NodeUsage.Switch("--no-plain-ntp",        "ignore unauthenticated UDP NTP requests and answer NTS-authenticated NTP alone."),
                .. NodeUsage.Switch("--ntpv5",               "answer draft NTPv5 requests alongside NTPv4."),
                .. NodeUsage.Switch("--ntp-tls-port <n>",    "serve length-prefixed NTPv4 over TLS 1.3 (BSI TR-03109-5 § 7, ALPN ntp) on this TCP port."),
                .. NodeUsage.Switch("--ntp-tls-client-cert", "require NTP-over-TLS clients to present a client certificate chaining to a clientRoot of the store."),
                .. NodeUsage.Switch("--tsa-port <n>",        "serve an RFC 3161 Time Stamp Authority (Urdr) over HTTP/HTTPS on this TCP port."),
                .. NodeUsage.Switch("--tsa-path <path>",     $"HTTP path of the RFC 3161 TSA endpoint (default: {TSASettings.DefaultPath})."),
                .. NodeUsage.Switch("--tsa-tls",             "serve the RFC 3161 TSA endpoint over HTTPS using this server's TLS identity."),
                .. NodeUsage.Switch("--tsa-ordering",        "set RFC 3161 ordering=true and guarantee strictly monotonic genTime values."),
                .. NodeUsage.Switch("--tsa-policy <oid>",    "default TSA policy OID issued when a request names none."),
                .. NodeUsage.Switch("--listen <address>",    "the address NTS-KE (TLS and SSH), NTP, NTP over TLS and TSA listen on (default: 0.0.0.0, every IPv4 address; " +
                                                             "\"any\" for IPv6 as well). Not --any or --ssh-listen, which are the web interface's and admin SSH's."),
                .. NodeUsage.Switch("--hostname <name>",     "the name clients reach this server by: what the self-signed TLS identity " +
                                                             "of NTS-KE is made out to."),
                .. NodeUsage.Switch("--ntske-ssh-port <n>",  $"the TCP port of the dedicated time-service SSH listener for NTS-KE and NTP over SSH (default: {TimeServerSettings.DefaultNTSSSHPort})."),
                .. NodeUsage.Switch("--no-ntske-ssh",        $"do not serve NTS-KE over SSH (the subsystem {NTSKE_SSH.SubsystemName} of " +
                                                             "the dedicated time-service SSH listener)."),
                .. NodeUsage.Switch("--ntp-over-ssh",        $"serve NTP over SSH (the subsystem {NTPOverSSH.SubsystemName} of the dedicated time-service SSH listener) " +
                                                             "to NTS clients and accounts allowed to run 'ntske'."),
                ""
            ]

        );

        #endregion

        #region (internal static) WhatToDoAbout(Problem) / SwitchOf(Problem)

        /// <summary>
        /// The way past a port of the time server, in the words of whoever
        /// started it; null for the web interface's, which is every node's.
        /// Port 123 is held by the Windows Time service on Windows, and by a
        /// time server serving clients elsewhere - w32time was named on Linux
        /// as well (found running the NTS server under systemd).
        /// </summary>
        internal static String? WhatToDoAbout(PortUnavailableException Problem)

            => Problem.Whose == TimeServerHost.NTPPort
                   ? OperatingSystem.IsWindows()
                         ? "Stop whatever has it - on Windows that is usually the Windows Time service, 'net stop w32time' as an " +
                           "administrator - or give NTP another port with --ntp-port <number>."
                         : "Stop whatever has it - usually a time server serving clients, ntpd, ntpsec or chrony - or give NTP " +
                           "another port with --ntp-port <number>."
                   : Problem.Whose == TimeServerHost.NTSKEPort
                         ? "Stop whatever has it - another NTS server, chrony with ntsserverkey - or give NTS-KE another port with " +
                           "--ntske-port <number>."
                         : Problem.Whose == TimeServerHost.NTPOverTLSPort
                               ? "Stop whatever has it, or give NTP over TLS another port with --ntp-tls-port <number>."
                               : Problem.Whose == TimeServerHost.NTSSSHPort
                                     ? "Stop whatever has it, or give NTS-KE over SSH another port with --ntske-ssh-port <number>."
                                     : Problem.Whose == TimeServerHost.TSAPort
                                           ? "Stop whatever has it, or give the RFC 3161 TSA another port with --tsa-port <number>."
                                           : null;

        internal static String? SwitchOf(PortUnavailableException Problem)

            => Problem.Whose == TimeServerHost.NTPPort
                   ? "--ntp-port"
                   : Problem.Whose == TimeServerHost.NTSKEPort
                         ? "--ntske-port"
                         : Problem.Whose == TimeServerHost.NTPOverTLSPort
                               ? "--ntp-tls-port"
                               : Problem.Whose == TimeServerHost.NTSSSHPort
                                     ? "--ntske-ssh-port"
                                     : Problem.Whose == TimeServerHost.TSAPort
                                           ? "--tsa-port"
                                           : null;

        #endregion

        #region (internal static) ListenOn(Address, Port)

        /// <summary>
        /// The address and port of a ListenDatagram= or ListenStream= line of
        /// the .socket unit: the port alone for "any", which systemd binds for
        /// IPv6 and IPv4 at once.
        /// </summary>
        internal static String ListenOn(IPAddress  Address,
                                        IPPort     Port)

            => Address is IPvXAddress
                   ? $"{Port}"
                   : Address.ToDotNet() is var address && address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6
                         ? $"[{address}]:{Port}"
                         : $"{address}:{Port}";

        #endregion

        #region (private static) ServiceSettings(Arguments, Error, DefaultServiceConfigPath, out Source)

        /// <summary>
        /// What the "ntsServer" section of the configuration file the service
        /// reads says, for the units --systemd-unit and --systemd-socket write:
        /// the file --config names, or configuration.json in the state
        /// directory systemd makes for the service (/var/lib/ntsservercli).
        /// The defaults while it is not there yet - before the first start, or
        /// on a machine the unit is not for. Null, after saying why, where it
        /// is there and cannot be read: kept for the service alone (0700), it
        /// is read by root.
        /// </summary>
        private static TimeServerSettings? ServiceSettings(NodeArguments  Arguments,
                                                           TextWriter     Error,
                                                           String?        DefaultServiceConfigPath,
                                                           out String     Source)
        {

            var path = Arguments.ConfigFilePath
                           ?? DefaultServiceConfigPath
                           ?? $"/var/lib/{SystemdUnit.NameOf(Usage)}/{WWCPConfigFile.DefaultFileName}";

            // File.Exists says "no" for a file behind a directory this process
            // may not enter, as /var/lib/private is: opened, it says which.
            try
            {
                using var _ = File.OpenRead(path);
            }
            catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
            {
                Source = $"the defaults and the command line, '{path}' is not there";
                return new TimeServerSettings();
            }
            catch (UnauthorizedAccessException)
            {
                Source = "";
                NodeProgram.Say(Error, $"'{path}' cannot be read, which says the ports of NTP and NTS-KE of the service: " +
                                       $"it is kept for the service alone, and read by root:");
                NodeProgram.Say(Error, $"  sudo {Environment.ProcessPath ?? Usage.Program} " +
                                       $"{(Arguments.WantsSystemdSocket ? "--systemd-socket" : "--systemd-unit")} ...");
                return null;
            }
            catch (IOException e)
            {
                Source = "";
                NodeProgram.Say(Error, $"'{path}' cannot be read: {e.Message}");
                return null;
            }

            if (!new WWCPConfigFile(path).TryLoadDocument(out var document, out var loadError))
            {
                Source = "";
                NodeProgram.Say(Error, $"'{path}': {loadError}");
                return null;
            }

            if (!TimeServerSettings.TryParse(document[TimeServerSettings.SectionName], out var settings, out var settingsError))
            {
                Source = "";
                NodeProgram.Say(Error, $"'{path}': {settingsError}");
                return null;
            }

            Source = $"as '{path}' says, and the command line over it";
            return settings;

        }

        #endregion

        #region (private static) BesideTheWebInterface(Node) / OfTheKind(Node)

        /// <summary>
        /// What the time server listens on, beside the web interface.
        /// </summary>
        private static IEnumerable<(String Label, String Value)> BesideTheWebInterface(NTSServerNode Node)
        {

            var settings  = Node.Settings;
            var identity  = Node.Host.Identity;
            var listen    = TimeServerSettings.TextOf(settings.Listen);

            if (settings.NTSKEOverTLS)
                yield return ("NTS-KE (TLS)",  $"tcp://{listen}:{settings.NTSKEPort}, TLS 1.3, ALPN ntske/1\n" +
                                               $"{identity.Subject}, until {identity.NotAfter:yyyy-MM-dd}" +
                                               (identity.Chain.Count > 0 ? $" (+{identity.Chain.Count} intermediate(s))" : "") + "\n" +
                                               $"SHA-256 {identity.Fingerprint}\n" +
                                               $"{identity.Source}");
            else
                yield return ("NTS-KE (TLS)",  "switched off");

            var ntpProtocols = (settings.PlainNTP ? "NTPv4 and NTP+NTS" : "NTP+NTS alone") +
                               (settings.NTPv5    ? ", NTPv5 (draft)"   : "");

            yield return ("NTP",           $"udp://{listen}:{settings.NTPPort}, {ntpProtocols}" +
                                           (Node.Host.AdvertisedNTP is not null ? $"\nthe key exchange names {Node.Host.AdvertisedNTP}" : ""));

            if (settings.NTPOverTLS.Port is IPPort ntpOverTLSPort)
                yield return ("NTP (TLS)", $"tcp://{listen}:{ntpOverTLSPort}, TLS 1.3, ALPN ntp" +
                                           (settings.NTPOverTLS.ClientCertificates ? " (client certificate required)" : ""));

            yield return ("NTS-KE (SSH)",  settings.SSHEnabled
                                               ? Node.Host.IsServingNTSSSH && Node.NTSSSHURL is not null
                                                     ? $"{Node.NTSSSHURL}, subsystem {NTSKE_SSH.SubsystemName}\n" +
                                                       (Node.NTSSSHHostKey is not null ? $"{Node.NTSSSHHostKey}\n" : "") +
                                                       $"{Node.SSHClients.Clients.Count} NTS client(s); accounts allowed to run '{NTSServerAccess.KeyExchange}'"
                                                     : $"tcp://{listen}:{settings.SSHPort}, subsystem {NTSKE_SSH.SubsystemName} (waiting for time)"
                                               : "switched off");

            if (settings.SSHNTP)
                yield return ("NTP (SSH)", Node.Host.IsServingNTSSSH && Node.NTSSSHURL is not null
                                               ? $"{Node.NTSSSHURL}, subsystem {NTPOverSSH.SubsystemName}"
                                               : $"tcp://{listen}:{settings.SSHPort}, subsystem {NTPOverSSH.SubsystemName} (waiting for time)");

            if (settings.TSA.Port is IPPort tsaPort)
            {
                var scheme   = settings.TSA.TLS ? "https" : "http";
                var urlHost  = listen.Contains(':') ? $"[{listen}]" : listen;
                var signing  = Node.Host.TSAIdentity;
                yield return ("TSA (RFC 3161)",
                              $"{scheme}://{urlHost}:{tsaPort}{settings.TSA.EffectivePath}" +
                              (Node.Host.IsServingTSA ? "" : " (waiting for time)") + "\n" +
                              $"policy {settings.TSA.EffectivePolicy}" +
                              (settings.TSA.Ordering ? ", ordering" : "") +
                              (signing is not null
                                   ? $"\n{signing.Subject}, until {signing.NotAfter:yyyy-MM-dd}\nSHA-256 {signing.Fingerprint}\n{signing.Source}"
                                   : ""));
            }

        }

        /// <summary>
        /// Where the time comes from.
        /// </summary>
        private static IEnumerable<(String Label, String Value)> OfTheKind(NTSServerNode Node)
        {

            var settings = Node.Settings;

            if (settings.TimeSource == TimeSource.Local)
                yield return ("time source",  $"this machine's clock, {ClockDescription.Local(settings.Local)}");

            else
            {

                var group = Node.NTSGroups.FirstOrDefault(group => group.Id == settings.Upstream.Group);

                yield return ("time source",  $"upstream, NTS group '{settings.Upstream.Group}', every {settings.Upstream.Poll.TotalSeconds:F0} s\n" +
                                              (group is not null
                                                   ? $"{group.Sources.Describe()}, at least {group.Sources.MinServers} of which must answer\n"
                                                   : "a group this node does not have - see the \"nts\" section\n") +
                                              "nothing is answered before they gave a time");

            }

        }

        #endregion


        public static Task<Int32> Main(String[] Arguments)
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;
            return RunAsync(Arguments);
        }


        /// <summary>
        /// Run the NTS server command line against the given writers and
        /// optional stop signal (used directly by <see cref="Main"/> and by
        /// integration tests).
        /// </summary>
        internal static async Task<Int32> RunAsync(String[]     Arguments,
                                                   TextWriter?  Out                       = null,
                                                   TextWriter?  Error                     = null,
                                                   String?      DefaultServiceConfigPath  = null,
                                                   Task?        StopWhen                  = null)
        {

            var outWriter    = Out   ?? Console.Out;
            var errorWriter  = Error ?? Console.Error;

            #region Arguments

            // Every node's switches first. What is left is the time server's
            // own, as it was typed.
            var arguments = NodeArguments.Parse(Arguments);

            // -h / --help and malformed node switches are answered at once,
            // even alongside --systemd-unit or --systemd-socket, before any
            // service configuration file is touched.
            if ((arguments.WantsHelp ||
                 arguments.Problem is not null ||
                 (!arguments.WantsSystemdUnit && !arguments.WantsSystemdSocket)) &&
                arguments.Refused(Usage, outWriter, errorWriter) is Int32 refused)
                return refused;

            TimeSource?  timeSource           = null;
            String?      upstreamGroup        = null;
            IPPort?      ntsKEPort            = null;
            String?      ntskeCertRaw         = null;
            String?      ntskeKeyRaw          = null;
            String?      ntskeCert            = null;
            String?      ntskeKey             = null;
            var          noNTSKEOverTLS       = false;
            IPPort?      ntpPort              = null;
            var          noPlainNTP           = false;
            var          ntpv5                = false;
            IPPort?      ntpOverTLSPort       = null;
            var          ntpOverTLSClientCert = false;
            IPPort?      tsaPort              = null;
            String?      tsaPath              = null;
            var          tsaTLS               = false;
            var          tsaOrdering          = false;
            String?      tsaPolicy            = null;
            IPAddress?   listen               = null;
            String?      hostname             = null;
            IPPort?      ntskeSSHPort         = null;
            var          noNTSKEOverSSH       = false;
            var          ntpOverSSH           = false;

            var rest = arguments.Rest;

            for (var i = 0; i < rest.Count; i++)
            {
                switch (rest[i])
                {

                    case "--local":
                        timeSource = TimeSource.Local;
                        break;

                    case "--upstream":
                        timeSource = TimeSource.Upstream;
                        if (NodeArguments.TryTakeValue(rest, ref i, out var group))
                            upstreamGroup = group;
                        break;

                    case "--ntske-port":
                        if (i + 1 < rest.Count && UInt16.TryParse(rest[i + 1], out var parsedNTSKEPort) && parsedNTSKEPort > 0)
                        {
                            ntsKEPort = IPPort.Parse(parsedNTSKEPort);
                            i++;
                        }
                        else
                        {
                            NodeProgram.Say(errorWriter, "Missing or invalid port number after --ntske-port!");
                            return 2;
                        }
                        break;

                    case "--ntske-cert":
                        if (!NodeArguments.TryTakeValue(rest, ref i, out var rawCertPath))
                        {
                            NodeProgram.Say(errorWriter, "Missing PEM file after --ntske-cert!");
                            return 2;
                        }
                        ntskeCertRaw = rawCertPath;
                        break;

                    case "--ntske-key":
                        if (!NodeArguments.TryTakeValue(rest, ref i, out var rawKeyPath))
                        {
                            NodeProgram.Say(errorWriter, "Missing PEM file after --ntske-key!");
                            return 2;
                        }
                        ntskeKeyRaw = rawKeyPath;
                        break;

                    case "--no-ntske-tls":
                        noNTSKEOverTLS = true;
                        break;

                    case "--ntp-port":
                        if (i + 1 < rest.Count && UInt16.TryParse(rest[i + 1], out var parsedNTPPort) && parsedNTPPort > 0)
                        {
                            ntpPort = IPPort.Parse(parsedNTPPort);
                            i++;
                        }
                        else
                        {
                            NodeProgram.Say(errorWriter, "Missing or invalid port number after --ntp-port!");
                            return 2;
                        }
                        break;

                    case "--no-plain-ntp":
                        noPlainNTP = true;
                        break;

                    case "--ntpv5":
                        ntpv5 = true;
                        break;

                    case "--ntp-tls-port":
                        if (i + 1 < rest.Count && UInt16.TryParse(rest[i + 1], out var parsedNTPTLSPort) && parsedNTPTLSPort > 0)
                        {
                            ntpOverTLSPort = IPPort.Parse(parsedNTPTLSPort);
                            i++;
                        }
                        else
                        {
                            NodeProgram.Say(errorWriter, "Missing or invalid port number after --ntp-tls-port!");
                            return 2;
                        }
                        break;

                    case "--ntp-tls-client-cert":
                        ntpOverTLSClientCert = true;
                        break;

                    case "--tsa-port":
                        if (i + 1 < rest.Count && UInt16.TryParse(rest[i + 1], out var parsedTSAPort) && parsedTSAPort > 0)
                        {
                            tsaPort = IPPort.Parse(parsedTSAPort);
                            i++;
                        }
                        else
                        {
                            NodeProgram.Say(errorWriter, "Missing or invalid port number after --tsa-port!");
                            return 2;
                        }
                        break;

                    case "--tsa-path":
                        if (!NodeArguments.TryTakeValue(rest, ref i, out var parsedTSAPath) ||
                            !TimeServerSettings.IsValidTSAPath(parsedTSAPath))
                        {
                            NodeProgram.Say(errorWriter, "Missing or invalid HTTP path after --tsa-path (must start with '/')!");
                            return 2;
                        }
                        tsaPath = parsedTSAPath;
                        break;

                    case "--tsa-tls":
                        tsaTLS = true;
                        break;

                    case "--tsa-ordering":
                        tsaOrdering = true;
                        break;

                    case "--tsa-policy":
                        if (!NodeArguments.TryTakeValue(rest, ref i, out var parsedTSAPolicy) ||
                            !TimeServerSettings.IsValidOid(parsedTSAPolicy))
                        {
                            NodeProgram.Say(errorWriter, "Missing or invalid OID after --tsa-policy!");
                            return 2;
                        }
                        tsaPolicy = parsedTSAPolicy;
                        break;

                    case "--listen":
                        if (!NodeArguments.TryTakeValue(rest, ref i, out var listenText) ||
                            !TimeServerSettings.TryParseListen(listenText, out var listenAddress))
                        {
                            NodeProgram.Say(errorWriter, "Missing or invalid address after --listen: an IPv4 or IPv6 address, or \"any\"!");
                            return 2;
                        }
                        listen = listenAddress;
                        break;

                    case "--hostname":
                        if (!NodeArguments.TryTakeValue(rest, ref i, out hostname) ||
                            !TimeServerSettings.IsHostname(hostname))
                        {
                            NodeProgram.Say(errorWriter, "Missing or invalid host name after --hostname!");
                            return 2;
                        }
                        break;

                    case "--ntske-ssh-port":
                        if (i + 1 < rest.Count && UInt16.TryParse(rest[i + 1], out var parsedNTSKESSHPort) && parsedNTSKESSHPort > 0)
                        {
                            ntskeSSHPort = IPPort.Parse(parsedNTSKESSHPort);
                            i++;
                        }
                        else
                        {
                            NodeProgram.Say(errorWriter, "Missing or invalid port number after --ntske-ssh-port!");
                            return 2;
                        }
                        break;

                    case "--no-ntske-ssh":
                        noNTSKEOverSSH = true;
                        break;

                    case "--ntp-over-ssh":
                        ntpOverSSH = true;
                        break;

                    default:
                        return NodeArguments.Unknown(rest[i], Usage, outWriter, errorWriter);

                }
            }

            if (ntskeKeyRaw is not null && ntskeCertRaw is null)
            {
                NodeProgram.Say(errorWriter, "--ntske-key is the key of the certificate --ntske-cert names: give that as well.");
                return 2;
            }

            var forAUnit = arguments.WantsSystemdUnit || arguments.WantsSystemdSocket;

            if (!forAUnit && ntskeCertRaw is not null)
            {

                ntskeCert = Path.GetFullPath(ntskeCertRaw);

                if (!File.Exists(ntskeCert))
                {
                    NodeProgram.Say(errorWriter, $"--ntske-cert: there is no file '{ntskeCertRaw}'.");
                    return 2;
                }

                if (ntskeKeyRaw is not null)
                {

                    ntskeKey = Path.GetFullPath(ntskeKeyRaw);

                    if (!File.Exists(ntskeKey))
                    {
                        NodeProgram.Say(errorWriter, $"--ntske-key: there is no file '{ntskeKeyRaw}'.");
                        return 2;
                    }

                }
                else if (IsPemWithoutPrivateKey(ntskeCert))
                {
                    NodeProgram.Say(errorWriter, $"--ntske-cert: '{ntskeCert}' holds no private key. Give the file of its key with --ntske-key.");
                    return 2;
                }

                if (!NTSKETLSIdentity.TryFromFiles(ntskeCert, ntskeKey, out _, out var certProblem))
                {
                    NodeProgram.Say(errorWriter, $"--ntske-cert: {certProblem}.");
                    return 2;
                }

            }

            if (!noNTSKEOverTLS && ntsKEPort is not null && ntpOverTLSPort is not null && ntsKEPort == ntpOverTLSPort)
            {
                NodeProgram.Say(errorWriter, $"--ntp-tls-port and --ntske-port cannot name the same TCP port ({ntpOverTLSPort})!");
                return 2;
            }

            if ((!noNTSKEOverSSH || ntpOverSSH) && ntskeSSHPort is not null)
            {
                if (!noNTSKEOverTLS && ntsKEPort is not null && ntskeSSHPort == ntsKEPort)
                {
                    NodeProgram.Say(errorWriter, $"--ntske-ssh-port and --ntske-port cannot name the same TCP port ({ntskeSSHPort})!");
                    return 2;
                }
                if (ntpOverTLSPort is not null && ntskeSSHPort == ntpOverTLSPort)
                {
                    NodeProgram.Say(errorWriter, $"--ntske-ssh-port and --ntp-tls-port cannot name the same TCP port ({ntskeSSHPort})!");
                    return 2;
                }
            }

            TimeServerSettings ApplySwitches(TimeServerSettings Settings)
            {

                var updated = Settings with {
                                  TimeSource    = timeSource ?? Settings.TimeSource,
                                  Upstream      = upstreamGroup is not null
                                                      ? Settings.Upstream with { Group = upstreamGroup }
                                                      : Settings.Upstream,
                                  NTSKEOverTLS  = !noNTSKEOverTLS && Settings.NTSKEOverTLS,
                                  NTSKEPort     = ntsKEPort ?? Settings.NTSKEPort,
                                  TLS           = ntskeCert is not null
                                                      ? new TLSCertificateFiles(ntskeCert, ntskeKey)
                                                      : Settings.TLS,
                                  NTPPort       = ntpPort   ?? Settings.NTPPort,
                                  PlainNTP      = !noPlainNTP && Settings.PlainNTP,
                                  NTPv5         = ntpv5 || Settings.NTPv5,
                                  NTPOverTLS    = Settings.NTPOverTLS with {
                                                      Port                = ntpOverTLSPort ?? Settings.NTPOverTLS.Port,
                                                      ClientCertificates  = ntpOverTLSClientCert || Settings.NTPOverTLS.ClientCertificates
                                                  },
                                  TSA           = Settings.TSA with {
                                                      Port      = tsaPort     ?? Settings.TSA.Port,
                                                      Path      = tsaPath     ?? Settings.TSA.Path,
                                                      TLS       = tsaTLS      || Settings.TSA.TLS,
                                                      Ordering  = tsaOrdering || Settings.TSA.Ordering,
                                                      Policy    = tsaPolicy   ?? Settings.TSA.Policy
                                                  },
                                  Listen        = listen   ?? Settings.Listen,
                                  Hostname      = hostname ?? Settings.Hostname,
                                  SSHEnabled    = !noNTSKEOverSSH && Settings.SSHEnabled,
                                  SSHPort       = ntskeSSHPort ?? Settings.SSHPort,
                                  SSHNTP        = ntpOverSSH || Settings.SSHNTP
                              };

                if (updated.NTPOverTLS.Port is IPPort tlsPort &&
                    updated.NTSKEOverTLS &&
                    tlsPort == updated.NTSKEPort)
                    throw new InvalidOperationException($"NTP over TLS and NTS-KE over TLS cannot share the same TCP port ({tlsPort}).");

                if (updated.SSHEnabled || updated.SSHNTP)
                {
                    if (updated.NTSKEOverTLS && updated.SSHPort == updated.NTSKEPort)
                        throw new InvalidOperationException($"NTS-KE over SSH and NTS-KE over TLS cannot share the same TCP port ({updated.SSHPort}).");
                    if (updated.NTPOverTLS.Port is IPPort ntpTlsPort && updated.SSHPort == ntpTlsPort)
                        throw new InvalidOperationException($"NTS-KE over SSH and NTP over TLS cannot share the same TCP port ({updated.SSHPort}).");
                }

                if (updated.TSA.Port is IPPort effectiveTSAPort)
                {
                    if (updated.NTSKEOverTLS && effectiveTSAPort == updated.NTSKEPort)
                        throw new InvalidOperationException($"RFC 3161 TSA and NTS-KE over TLS cannot share the same TCP port ({effectiveTSAPort}).");
                    if (updated.NTPOverTLS.Port is IPPort ntpTlsPort && effectiveTSAPort == ntpTlsPort)
                        throw new InvalidOperationException($"RFC 3161 TSA and NTP over TLS cannot share the same TCP port ({effectiveTSAPort}).");
                    if ((updated.SSHEnabled || updated.SSHNTP) && effectiveTSAPort == updated.SSHPort)
                        throw new InvalidOperationException($"RFC 3161 TSA and NTS-KE over SSH cannot share the same TCP port ({effectiveTSAPort}).");
                }

                return updated;

            }

            // The ports of this command line, over what the configuration file
            // the service reads says: a port below 1024 - NTP's 123 - gets the
            // unit CAP_NET_BIND_SERVICE.
            if (arguments.WantsSystemdUnit)
            {

                if (ServiceSettings(arguments, errorWriter, DefaultServiceConfigPath, out _) is not TimeServerSettings service)
                    return 1;

                var effectiveNTSKEOverTLS = !noNTSKEOverTLS && service.NTSKEOverTLS;
                var effectiveNTSKEPort    = effectiveNTSKEOverTLS ? (ntsKEPort ?? service.NTSKEPort) : (IPPort?) null;
                var effectiveNTPPort      = ntpPort ?? service.NTPPort;
                var effectiveNTPTLSPort   = ntpOverTLSPort ?? service.NTPOverTLS.Port;
                var effectiveSSHEnabled   = !noNTSKEOverSSH && service.SSHEnabled;
                var effectiveSSHNTP       = ntpOverSSH || service.SSHNTP;
                var effectiveNTSSSHPort   = (effectiveSSHEnabled || effectiveSSHNTP) ? (ntskeSSHPort ?? service.SSHPort) : (IPPort?) null;
                var effectiveTSAPort      = tsaPort ?? service.TSA.Port;

                if (arguments.Refused(Usage,
                                      outWriter,
                                      errorWriter,
                                      MorePorts: [ effectiveNTSKEPort,
                                                   effectiveNTPPort,
                                                   effectiveNTPTLSPort,
                                                   effectiveNTSSSHPort,
                                                   effectiveTSAPort ]) is Int32 unit)
                    return unit;

            }

            // So are the address and the ports the .socket unit holds for NTP
            // and NTS-KE: systemd binds them, and the time server answers on
            // what it hands over, port 123 without a capability of its own.
            if (arguments.WantsSystemdSocket)
            {

                if (ServiceSettings(arguments, errorWriter, DefaultServiceConfigPath, out var source) is not TimeServerSettings service)
                    return 1;

                var effectiveListen       = listen ?? service.Listen;
                var effectiveNTSKEOverTLS = !noNTSKEOverTLS && service.NTSKEOverTLS;
                var effectiveSSHEnabled   = !noNTSKEOverSSH && service.SSHEnabled;
                var effectiveSSHNTP       = ntpOverSSH || service.SSHNTP;
                var moreListens           = new List<String> {
                                                $"# NTP and NTS-KE: {source}",
                                                "ListenDatagram=" + ListenOn(effectiveListen, ntpPort ?? service.NTPPort)
                                            };

                if (effectiveNTSKEOverTLS)
                    moreListens.Add("ListenStream=" + ListenOn(effectiveListen, ntsKEPort ?? service.NTSKEPort));

                if ((ntpOverTLSPort ?? service.NTPOverTLS.Port) is IPPort effectiveNTPTLSPort)
                    moreListens.Add("ListenStream=" + ListenOn(effectiveListen, effectiveNTPTLSPort));

                if (effectiveSSHEnabled || effectiveSSHNTP)
                    moreListens.Add("ListenStream=" + ListenOn(effectiveListen, ntskeSSHPort ?? service.SSHPort));

                if ((tsaPort ?? service.TSA.Port) is IPPort effectiveSocketTSAPort)
                    moreListens.Add("ListenStream=" + ListenOn(effectiveListen, effectiveSocketTSAPort));

                // When "listen" is "any", ListenOn emits bare port numbers, which
                // systemd binds as IPv6 sockets: BindIPv6Only=both ensures IPv4
                // traffic reaches them too even when --any (or --ssh-listen any)
                // was not given.
                if (effectiveListen is IPvXAddress && !arguments.AnyAddress && arguments.SSHListen is not IPvXAddress)
                    moreListens.Add("BindIPv6Only=both");

                if (arguments.Refused(Usage,
                                      outWriter,
                                      errorWriter,
                                      MoreListens: moreListens) is Int32 socketUnit)
                    return socketUnit;

            }

            var root = NodeProgram.RepositoryRoot("NTSServerCLI.slnx");

            #endregion

            #region The NTS server

            NTSServerNode node;

            try
            {
                node = new NTSServerNode(
                           HTTPHostname:      arguments.HTTPHostname,
                           HTTPPort:          arguments.Port,
                           AccountsPath:      arguments.AccountsPathBelow(root),
                           ConfigFile:        new WWCPConfigFile(arguments.ConfigFilePathBelow(root)),
                           Frontend:          arguments.Frontend,
                           CertificatesPath:  arguments.CertificatesPath,
                           ConsoleLogLevel:   arguments.ConsoleLogLevel,
                           LogPath:           arguments.LogPathBelow(root),
                           BridgeDebugLog:    !arguments.NoTrace,
                           SSH:               arguments.SSH,
                           Web:               arguments.Web,

                           // The switches of this start, over the "ntsServer"
                           // section: for this start only, never written back.
                           CommandLine:       ApplySwitches
                       );
            }
            catch (Exception e)
            {
                return NodeProgram.CouldNotBeSetUp(NTSServerNode.NTSServerKind, e, arguments.Verbose, errorWriter);
            }

            await using (node)
            {

                if (node.ImportCertificates(arguments, out _, outWriter, errorWriter) is Int32 notImported)
                    return notImported;

                if (arguments.ListCertificates)
                    node.ListCertificates(Out: outWriter);

                if (await node.Started(arguments.Verbose, WhatToDoAbout, errorWriter, SwitchOf) is Int32 notStarted)
                    return notStarted;

                #region What somebody who just started this needs to know

                foreach (var line in node.Banner(BesideTheInterfaces:  BesideTheWebInterface(node),
                                                 OfTheKind:            OfTheKind(node)))
                    outWriter.WriteLine(line);

                #endregion

                #region The command line, until 'quit', Ctrl+C or SIGTERM

                // The node's: a prompt where somebody can type, and waiting
                // where nobody can, with the log sharing the screen.
                await new NTSServerCLI(node).RunUntilStopped(StopWhen);

                #endregion

            }

            #endregion

            return 0;

        }

        private static Boolean IsPemWithoutPrivateKey(String FilePath)
        {
            try
            {
                var text = File.ReadAllText(FilePath);
                return text.Contains("-----BEGIN ", StringComparison.Ordinal) &&
                       !text.Contains("PRIVATE KEY-----", StringComparison.Ordinal);
            }
            catch
            {
                return false;
            }
        }

    }

}
