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

using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

using org.GraphDefined.Vanaheimr.Hermod;
using org.GraphDefined.Vanaheimr.Hermod.DNS;
using org.GraphDefined.Vanaheimr.Norn.NTPv5;
using org.GraphDefined.Vanaheimr.Norn.NTPOverTLS;
using org.GraphDefined.Vanaheimr.Norn.NTS;

using cloud.charging.open.protocols.WWCP.Node;
using cloud.charging.open.protocols.WWCP.Node.TestKit;

#endregion

namespace cloud.charging.open.NTSServer.CLI.Tests
{

    /// <summary>
    /// Unit and live integration tests for <see cref="Program"/> in
    /// <c>NTSServerCLI</c>: switches, <c>--systemd-unit</c> and
    /// <c>--systemd-socket</c>, port conflict advice, and a complete start,
    /// protocol query and graceful stop.
    /// </summary>
    [TestFixture]
    [NonParallelizable]
    public class ProgramTests
    {

        #region Data & TearDown

        private readonly List<String> directories = [];

        [TearDown]
        public void TearDown()
        {

            foreach (var directory in directories)
            {
                try { Directory.Delete(directory, recursive: true); } catch { }
            }

            directories.Clear();

        }

        private String TempDirectory()
        {
            var directory = Path.Combine(Path.GetTempPath(), "NTSServerCLITests-" + Guid.NewGuid().ToString("N")[..12]);
            Directory.CreateDirectory(directory);
            directories.Add(directory);
            return directory;
        }

        private static async Task<(Int32 ExitCode, String StdOut, String StdErr)>
            RunCLI(String[]  Arguments,
                   String?   DefaultServiceConfigPath = null,
                   Task?     StopWhen                 = null)
        {

            using var stdOut = new StringWriter();
            using var stdErr = new StringWriter();

            var exitCode = await Program.RunAsync(Arguments,
                                                  Out:                       stdOut,
                                                  Error:                     stdErr,
                                                  DefaultServiceConfigPath:  DefaultServiceConfigPath,
                                                  StopWhen:                  StopWhen);

            return (exitCode, stdOut.ToString(), stdErr.ToString());

        }

        private static IPPort FreeUDPPort()
        {
            using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            socket.Bind(new IPEndPoint(System.Net.IPAddress.Loopback, 0));
            return IPPort.Parse(((IPEndPoint) socket.LocalEndPoint!).Port);
        }

        #endregion


        #region Help_PrintsUsageWithAllSwitches_AndExitsZero()

        [TestCase("-h")]
        [TestCase("--help")]
        public async Task Help_PrintsUsageWithAllSwitches_AndExitsZero(String Flag)
        {

            var (exitCode, stdOut, stdErr) = await RunCLI([ Flag ]);

            Assert.Multiple(() => {
                Assert.That(exitCode, Is.EqualTo(0));
                Assert.That(stdErr,   Is.Empty);
                Assert.That(stdOut,   Does.Contain("NTSServerCLI"));
                Assert.That(stdOut,   Does.Contain("--ntske-port"));
                Assert.That(stdOut,   Does.Contain("--no-ntske-tls"));
                Assert.That(stdOut,   Does.Contain("--ntp-port"));
                Assert.That(stdOut,   Does.Contain("--no-plain-ntp"));
                Assert.That(stdOut,   Does.Contain("--tsa-port"));
                Assert.That(stdOut,   Does.Contain("--tsa-path"));
                Assert.That(stdOut,   Does.Contain("--tsa-tls"));
                Assert.That(stdOut,   Does.Contain("--tsa-ordering"));
                Assert.That(stdOut,   Does.Contain("--tsa-policy"));
                Assert.That(stdOut,   Does.Contain("--ntpv5"));
                Assert.That(stdOut,   Does.Contain("--ntp-tls-port"));
                Assert.That(stdOut,   Does.Contain("--ntp-tls-client-cert"));
                Assert.That(stdOut,   Does.Contain("--ntske-ssh-port"));
                Assert.That(stdOut,   Does.Contain("--ntp-over-ssh"));
                Assert.That(stdOut,   Does.Contain("--ssh-listen"));
            });

        }

        #endregion

        #region SystemdUnitAndSocket_WithHelpOrInvalidSwitch_DoNotReadServiceConfig()

        [Test]
        public async Task SystemdUnitAndSocket_WithHelpOrInvalidSwitch_DoNotReadServiceConfig()
        {

            // Put deliberately broken JSON in the default service config path:
            // if RunAsync touched this file before checking --help or switch errors,
            // it would fail with exit code 1 complaining about invalid JSON!
            var dir        = TempDirectory();
            var brokenPath = Path.Combine(dir, "broken-configuration.json");
            File.WriteAllText(brokenPath, "{ not valid json ");

            var helpUnit   = await RunCLI([ "--systemd-unit",   "--help" ],           DefaultServiceConfigPath: brokenPath);
            var helpSocket = await RunCLI([ "--systemd-socket", "-h" ],               DefaultServiceConfigPath: brokenPath);
            var badNodeArg = await RunCLI([ "--systemd-unit",   "--port", "abc" ],    DefaultServiceConfigPath: brokenPath);
            var badTimeArg = await RunCLI([ "--systemd-socket", "--ntp-port", "0" ],  DefaultServiceConfigPath: brokenPath);
            var unknownArg = await RunCLI([ "--systemd-unit",   "--not-a-switch" ],   DefaultServiceConfigPath: brokenPath);

            Assert.Multiple(() => {
                Assert.That(helpUnit.ExitCode,   Is.EqualTo(0));
                Assert.That(helpUnit.StdOut,     Does.Contain("NTSServerCLI"));
                Assert.That(helpSocket.ExitCode, Is.EqualTo(0));
                Assert.That(badNodeArg.ExitCode, Is.EqualTo(2));
                Assert.That(badNodeArg.StdErr,   Does.Contain("--port"));
                Assert.That(badTimeArg.ExitCode, Is.EqualTo(2));
                Assert.That(badTimeArg.StdErr,   Does.Contain("--ntp-port"));
                Assert.That(unknownArg.ExitCode, Is.EqualTo(2));
                Assert.That(unknownArg.StdErr,   Does.Contain("Unknown argument '--not-a-switch'!"));
            });

        }

        #endregion

        #region InvalidCommandLineSwitches_ExitWithCodeTwo()

        [TestCase(new[] { "--ntske-port" },                                      "--ntske-port")]
        [TestCase(new[] { "--ntske-port", "0" },                                 "--ntske-port")]
        [TestCase(new[] { "--ntske-port", "70000" },                             "--ntske-port")]
        [TestCase(new[] { "--ntp-port", "abc" },                                 "--ntp-port")]
        [TestCase(new[] { "--ntp-tls-port" },                                    "--ntp-tls-port")]
        [TestCase(new[] { "--ntp-tls-port", "0" },                               "--ntp-tls-port")]
        [TestCase(new[] { "--listen" },                                          "--listen")]
        [TestCase(new[] { "--listen", "not-an-ip" },                             "--listen")]
        [TestCase(new[] { "--hostname" },                                        "--hostname")]
        [TestCase(new[] { "--hostname", "-bad..host" },                          "--hostname")]
        [TestCase(new[] { "--ntske-port", "4460", "--ntp-tls-port", "4460" },    "cannot name the same TCP port")]
        [TestCase(new[] { "--ntske-ssh-port" },                                  "--ntske-ssh-port")]
        [TestCase(new[] { "--ntske-ssh-port", "0" },                             "--ntske-ssh-port")]
        [TestCase(new[] { "--ntske-port", "4462", "--ntske-ssh-port", "4462" },  "cannot name the same TCP port")]
        [TestCase(new[] { "--ntp-tls-port", "4462", "--ntske-ssh-port", "4462" }, "cannot name the same TCP port")]
        [TestCase(new[] { "--ssh-listen", "not-an-ip" },                         "--ssh-listen")]
        [TestCase(new[] { "--bogus-switch" },                                    "Unknown argument")]
        public async Task InvalidCommandLineSwitches_ExitWithCodeTwo(String[] Arguments, String ExpectedError)
        {

            var (exitCode, _, stdErr) = await RunCLI(Arguments);

            Assert.That(exitCode, Is.EqualTo(2));
            Assert.That(stdErr,   Does.Contain(ExpectedError));

        }

        #endregion

        #region SystemdUnit_ComputesPrivilegedCapabilitiesFromConfigAndSwitches()

        [Test]
        public async Task SystemdUnit_ComputesPrivilegedCapabilitiesFromConfigAndSwitches()
        {

            var dir     = TempDirectory();
            var missing = Path.Combine(dir, "does-not-exist.json");

            // 1. Default ports (UDP 123 < 1024) -> CAP_NET_BIND_SERVICE granted.
            var defaults = await RunCLI([ "--systemd-unit" ], DefaultServiceConfigPath: missing);
            Assert.That(defaults.ExitCode, Is.EqualTo(0), defaults.StdErr);
            Assert.That(defaults.StdOut,   Does.Contain("AmbientCapabilities=CAP_NET_BIND_SERVICE"));
            Assert.That(defaults.StdOut,   Does.Contain("# Port 123 is below 1024."));

            // 2. Unprivileged ports -> no CAP_NET_BIND_SERVICE.
            var unpriv = await RunCLI([ "--systemd-unit", "--ntp-port", "11123", "--ntske-port", "14460" ],
                                      DefaultServiceConfigPath: missing);
            Assert.That(unpriv.ExitCode, Is.EqualTo(0), unpriv.StdErr);
            Assert.That(unpriv.StdOut,   Does.Not.Contain("CAP_NET_BIND_SERVICE"));
            Assert.That(unpriv.StdOut,   Does.Contain("CapabilityBoundingSet=\n"));

            // 3. Config file has ntsKEPort=443 (< 1024) and ntpPort=11123, but --no-ntske-tls switches NTS-KE TLS off -> no capability needed!
            var cfgPath = Path.Combine(dir, "configuration.json");
            File.WriteAllText(cfgPath, """
                {
                  "ntsServer": {
                    "ntsKEPort": 443,
                    "ntpPort":   11123
                  }
                }
                """);

            var withTLS = await RunCLI([ "--systemd-unit", "--config", cfgPath ]);
            Assert.That(withTLS.ExitCode, Is.EqualTo(0), withTLS.StdErr);
            Assert.That(withTLS.StdOut,   Does.Contain("AmbientCapabilities=CAP_NET_BIND_SERVICE"));

            var sshOnly = await RunCLI([ "--systemd-unit", "--config", cfgPath, "--no-ntske-tls" ]);
            Assert.That(sshOnly.ExitCode, Is.EqualTo(0), sshOnly.StdErr);
            Assert.That(sshOnly.StdOut,   Does.Not.Contain("CAP_NET_BIND_SERVICE"));

            // 4. --ntp-tls-port or --ntske-ssh-port below 1024 grants CAP_NET_BIND_SERVICE.
            var ntpTLSPriv = await RunCLI([ "--systemd-unit", "--ntp-port", "11123", "--ntp-tls-port", "853" ],
                                          DefaultServiceConfigPath: missing);
            Assert.That(ntpTLSPriv.ExitCode, Is.EqualTo(0), ntpTLSPriv.StdErr);
            Assert.That(ntpTLSPriv.StdOut,   Does.Contain("AmbientCapabilities=CAP_NET_BIND_SERVICE"));
            Assert.That(ntpTLSPriv.StdOut,   Does.Contain("# Port 853 is below 1024."));

            var ntsSSHPriv = await RunCLI([ "--systemd-unit", "--ntp-port", "11123", "--ntske-ssh-port", "22" ],
                                          DefaultServiceConfigPath: missing);
            Assert.That(ntsSSHPriv.ExitCode, Is.EqualTo(0), ntsSSHPriv.StdErr);
            Assert.That(ntsSSHPriv.StdOut,   Does.Contain("AmbientCapabilities=CAP_NET_BIND_SERVICE"));
            Assert.That(ntsSSHPriv.StdOut,   Does.Contain("# Port 22 is below 1024."));

            // 5. Invalid config file returns exit code 1.
            File.WriteAllText(cfgPath, """{ "ntsServer": { "unknownSetting": 1 } }""");
            var broken = await RunCLI([ "--systemd-unit", "--config", cfgPath ]);
            Assert.That(broken.ExitCode, Is.EqualTo(1));
            Assert.That(broken.StdErr,   Does.Contain("unknownSetting"));

        }

        #endregion

        #region SystemdSocket_HandlesIPv4IPv6DualStackBindIPv6Only_AndNoNTSKETLS()

        [Test]
        public async Task SystemdSocket_HandlesIPv4IPv6DualStackBindIPv6Only_AndNoNTSKETLS()
        {

            var dir     = TempDirectory();
            var missing = Path.Combine(dir, "missing.json");

            // 1. Default 0.0.0.0 -> IPv4 sockets (including dedicated NTS-KE SSH 4462), no BindIPv6Only=both.
            var ipv4 = await RunCLI([ "--systemd-socket" ], DefaultServiceConfigPath: missing);
            Assert.That(ipv4.ExitCode, Is.EqualTo(0), ipv4.StdErr);
            Assert.That(ipv4.StdOut,   Does.Contain("ListenDatagram=0.0.0.0:123"));
            Assert.That(ipv4.StdOut,   Does.Contain("ListenStream=0.0.0.0:4460"));
            Assert.That(ipv4.StdOut,   Does.Contain("ListenStream=0.0.0.0:4462"));
            Assert.That(ipv4.StdOut,   Does.Not.Contain("BindIPv6Only=both"));

            // 2. IPv6 address -> bracketed [::1]:port.
            var ipv6 = await RunCLI([ "--systemd-socket", "--listen", "::1", "--ntp-port", "11123" ],
                                    DefaultServiceConfigPath: missing);
            Assert.That(ipv6.ExitCode, Is.EqualTo(0), ipv6.StdErr);
            Assert.That(ipv6.StdOut,   Does.Contain("ListenDatagram=[::1]:11123"));
            Assert.That(ipv6.StdOut,   Does.Contain("ListenStream=[::1]:4460"));
            Assert.That(ipv6.StdOut,   Does.Contain("ListenStream=[::1]:4462"));

            // 3. --listen any WITHOUT --any -> bare ports AND BindIPv6Only=both exactly once!
            var dual = await RunCLI([ "--systemd-socket", "--listen", "any" ], DefaultServiceConfigPath: missing);
            Assert.That(dual.ExitCode, Is.EqualTo(0), dual.StdErr);
            Assert.That(dual.StdOut,   Does.Contain("ListenDatagram=123\n"));
            Assert.That(dual.StdOut,   Does.Contain("ListenStream=4460\n"));
            Assert.That(dual.StdOut,   Does.Contain("ListenStream=4462\n"));
            Assert.That(dual.StdOut,   Does.Contain("ListenStream=127.0.0.1:2361\n"));
            Assert.That(dual.StdOut.Split("BindIPv6Only=both").Length - 1, Is.EqualTo(1));

            // 4. --listen any WITH --any or --ssh-listen any -> BindIPv6Only=both still emitted only once!
            var dualAll = await RunCLI([ "--systemd-socket", "--any", "--listen", "any" ], DefaultServiceConfigPath: missing);
            Assert.That(dualAll.ExitCode, Is.EqualTo(0), dualAll.StdErr);
            Assert.That(dualAll.StdOut.Split("BindIPv6Only=both").Length - 1, Is.EqualTo(1));

            var dualSSH = await RunCLI([ "--systemd-socket", "--ssh-listen", "any", "--listen", "any" ], DefaultServiceConfigPath: missing);
            Assert.That(dualSSH.ExitCode, Is.EqualTo(0), dualSSH.StdErr);
            Assert.That(dualSSH.StdOut,   Does.Contain("ListenStream=127.0.0.1:2361\n"));
            Assert.That(dualSSH.StdOut,   Does.Contain("ListenStream=22361\n"));
            Assert.That(dualSSH.StdOut.Split("BindIPv6Only=both").Length - 1, Is.EqualTo(1));

            // 5. --no-ntske-tls omits the NTS-KE ListenStream, and CLI overrides config file ports.
            var cfgPath = Path.Combine(dir, "configuration.json");
            File.WriteAllText(cfgPath, """
                {
                  "ntsServer": {
                    "listen":    "any",
                    "ntpPort":   11123,
                    "ntsKEPort": 14460
                  }
                }
                """);

            var sshOnly = await RunCLI([ "--systemd-socket", "--config", cfgPath, "--ntp-port", "12123", "--no-ntske-tls", "--ntp-tls-port", "14461" ]);
            Assert.That(sshOnly.ExitCode, Is.EqualTo(0), sshOnly.StdErr);
            Assert.That(sshOnly.StdOut,   Does.Contain("ListenDatagram=12123\n"));
            Assert.That(sshOnly.StdOut,   Does.Contain("ListenStream=14461\n"));
            Assert.That(sshOnly.StdOut,   Does.Not.Contain("14460"));
            Assert.That(sshOnly.StdOut,   Does.Contain("BindIPv6Only=both"));

        }

        #endregion

        #region PortConflict_PrintsActionableAdviceAndExitsOne()

        [Test]
        public async Task PortConflict_PrintsActionableAdviceAndExitsOne()
        {

            Assert.Multiple(() => {
                var inUse    = new SocketException((Int32) SocketError.AddressAlreadyInUse);
                var ntpTaken = new PortUnavailableException(IPPort.Parse(123),  inUse, TimeServerHost.NTPPort);
                var keTaken  = new PortUnavailableException(IPPort.Parse(4460), inUse, TimeServerHost.NTSKEPort);
                var tlsTaken = new PortUnavailableException(IPPort.Parse(4461), inUse, TimeServerHost.NTPOverTLSPort);
                var sshTaken = new PortUnavailableException(IPPort.Parse(4462), inUse, TimeServerHost.NTSSSHPort);

                Assert.That(Program.SwitchOf(ntpTaken),      Is.EqualTo("--ntp-port"));
                Assert.That(Program.SwitchOf(keTaken),       Is.EqualTo("--ntske-port"));
                Assert.That(Program.SwitchOf(tlsTaken),      Is.EqualTo("--ntp-tls-port"));
                Assert.That(Program.SwitchOf(sshTaken),      Is.EqualTo("--ntske-ssh-port"));
                Assert.That(Program.WhatToDoAbout(ntpTaken), Does.Contain("--ntp-port"));
                Assert.That(Program.WhatToDoAbout(keTaken),  Does.Contain("--ntske-port"));
                Assert.That(Program.WhatToDoAbout(tlsTaken), Does.Contain("--ntp-tls-port"));
                Assert.That(Program.WhatToDoAbout(sshTaken), Does.Contain("--ntske-ssh-port"));
            });

            var dir          = TempDirectory();
            using var holder = new UdpClient(new IPEndPoint(System.Net.IPAddress.Loopback, 0));
            var occupiedPort = ((IPEndPoint) holder.Client.LocalEndPoint!).Port;

            var (exitCode, _, stdErr) = await RunCLI([
                                            "--listen",     "127.0.0.1",
                                            "--port",       TestPorts.Free().ToString(),
                                            "--no-ssh",
                                            "--no-ntske-tls",
                                            "--no-ntske-ssh",
                                            "--ntp-port",   occupiedPort.ToString(),
                                            "--accounts",   Path.Combine(dir, "accounts"),
                                            "--config",     Path.Combine(dir, "configuration.json"),
                                            "--certificates", Path.Combine(dir, "certificates"),
                                            "--no-log-file"
                                        ]);

            Assert.That(exitCode, Is.EqualTo(1));
            Assert.That(stdErr,   Does.Contain("--ntp-port"));

        }

        #endregion

        #region LiveRunAsync_StartsAnswersHTTPNTSKEAndNTPThenStopsCleanly()

        [Test]
        public async Task LiveRunAsync_StartsAnswersHTTPNTSKEAndNTPThenStopsCleanly()
        {

            var dir        = TempDirectory();
            var httpPort     = TestPorts.Free();
            var sshPort      = TestPorts.Free();
            var ntsKEPort    = TestPorts.Free();
            var ntsKESSHPort = TestPorts.Free();
            var ntpPort      = FreeUDPPort();
            var ntpTLSPort   = TestPorts.Free();
            var stopTcs      = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

            var runTask = RunCLI([
                              "--listen",         "127.0.0.1",
                              "--port",           httpPort.ToString(),
                              "--ssh-port",       sshPort.ToString(),
                              "--ntske-port",     ntsKEPort.ToString(),
                              "--ntske-ssh-port", ntsKESSHPort.ToString(),
                              "--ntp-port",       ntpPort.ToString(),
                              "--ntp-tls-port",   ntpTLSPort.ToString(),
                              "--ntpv5",
                              "--ntp-over-ssh",
                              "--hostname",     "localhost",
                              "--accounts",     Path.Combine(dir, "accounts"),
                              "--config",       Path.Combine(dir, "configuration.json"),
                              "--certificates", Path.Combine(dir, "certificates"),
                              "--log-file",     Path.Combine(dir, "logs")
                          ],
                          StopWhen: stopTcs.Task);

            try
            {

                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(2) };
                HttpResponseMessage? indexResponse = null;

                for (var i = 0; i < 60 && !runTask.IsCompleted; i++)
                {
                    try
                    {
                        indexResponse = await http.GetAsync($"http://127.0.0.1:{httpPort}/");
                        if (indexResponse.IsSuccessStatusCode)
                            break;
                    }
                    catch
                    { }
                    await Task.Delay(150);
                }

                Assert.That(runTask.IsCompleted, Is.False, "NTSServerCLI exited prematurely");
                Assert.That(indexResponse,       Is.Not.Null);
                Assert.That((Int32) indexResponse!.StatusCode, Is.EqualTo(200));

                var html = await indexResponse.Content.ReadAsStringAsync();
                Assert.That(html, Does.Contain("<title>NTS Server</title>"));

                // Unauthenticated JSON API returns 401.
                var apiResponse = await http.GetAsync($"http://127.0.0.1:{httpPort}/api/v1/ntsServer");
                Assert.That((Int32) apiResponse.StatusCode, Is.EqualTo(401));

                // Live NTS-KE over TLS 1.3 + authenticated NTPv5 query.
                var ntsClient = new NTSClient(
                                    DomainName.Parse("localhost"),
                                    NTSKE_Port:                  ntsKEPort,
                                    NTP_Port:                    ntpPort,
                                    RemoteCertificateValidator:  (_, cert, _, _, _) => cert is not null
                                                                     ? TLSValidationResult.Success()
                                                                     : TLSValidationResult.Failed("no cert"),
                                    IPVersionPreference:         IPVersionPreference.IPv4Only,
                                    Timeout:                     TimeSpan.FromSeconds(5)
                                ) {
                                    NTPv5 = NTPv5Support.Draft
                                };

                var keResult = await ntsClient.GetNTSKERecords();
                Assert.That(keResult.Success, Is.True, keResult.ErrorMessage?.ToString());

                var ntpv5Result = await ntsClient.QueryNTPv5(Timeout: TimeSpan.FromSeconds(5), NTSKEResponse: keResult.Response);
                Assert.That(ntpv5Result.Success, Is.True, ntpv5Result.ErrorMessage);

                // Live NTP over TLS 1.3 (BSI TR-03109-5 § 7) query.
                var tlsClient = new NTPOverTLSClient(
                                    Host:                       "127.0.0.1",
                                    Port:                       ntpTLSPort,
                                    RemoteCertificateValidator: (_, cert, _, _, _) => cert is not null
                                                                    ? TLSValidationResult.Success()
                                                                    : TLSValidationResult.Failed("no cert"),
                                    Timeout:                    TimeSpan.FromSeconds(5)
                                );
                var tlsResult = await tlsClient.QueryTime();
                Assert.That(tlsResult.Success, Is.True, tlsResult.ErrorMessage);

                // Dedicated time-service SSH listener answers with its own SSH-2.0 banner on ntsKESSHPort.
                using (var tcp = new TcpClient())
                {
                    await tcp.ConnectAsync(System.Net.IPAddress.Loopback, ntsKESSHPort.ToInt32());
                    using var reader = new StreamReader(tcp.GetStream());
                    var banner = await reader.ReadLineAsync();
                    Assert.That(banner, Does.StartWith("SSH-2.0-"));
                }

            }
            finally
            {
                stopTcs.TrySetResult();
            }

            var completed = await runTask.WaitAsync(TimeSpan.FromSeconds(20));

            Assert.Multiple(() => {
                Assert.That(completed.ExitCode, Is.EqualTo(0), completed.StdErr);
                Assert.That(completed.StdOut,   Does.Contain("NTP (TLS)"));
                Assert.That(completed.StdOut,   Does.Contain("NTP (SSH)"));
                Assert.That(completed.StdOut,   Does.Contain($"ssh://127.0.0.1:{ntsKESSHPort}"));
                Assert.That(completed.StdOut,   Does.Contain("NTPv5 (draft)"));
            });

        }

        #endregion

        #region DirectPEMSwitches_ValidateErrors_WriteSystemdUnit_AndServeCertificateChainAtRuntime()

        [Test]
        public async Task DirectPEMSwitches_ValidateErrors_WriteSystemdUnit_AndServeCertificateChainAtRuntime()
        {

            var dir = TempDirectory();

            // 1. --help lists --ntske-cert and --ntske-key.
            var (helpCode, helpOut, _) = await RunCLI([ "--help" ]);
            Assert.That(helpCode, Is.EqualTo(0));
            Assert.That(helpOut,  Does.Contain("--ntske-cert"));
            Assert.That(helpOut,  Does.Contain("--ntske-key"));

            // 2. --ntske-key without --ntske-cert is refused with exit code 2.
            var (noCertCode, _, noCertErr) = await RunCLI([ "--ntske-key", Path.Combine(dir, "privkey.pem") ]);
            Assert.That(noCertCode, Is.EqualTo(2));
            Assert.That(noCertErr,  Does.Contain("--ntske-cert"));

            // 3. Missing --ntske-cert file is refused with exit code 2 before creating node directories.
            var accountsDir = Path.Combine(dir, "accounts-never-created");
            var (missingCode, _, missingErr) = await RunCLI([
                                                   "--ntske-cert", Path.Combine(dir, "missing.pem"),
                                                   "--accounts",   accountsDir
                                               ]);
            Assert.That(missingCode,                   Is.EqualTo(2));
            Assert.That(missingErr,                    Does.Contain("there is no file"));
            Assert.That(Directory.Exists(accountsDir), Is.False);

            // 4. Make a test certificate + key in separate PEM files (and a mismatched key).
            using var key1    = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            using var key2    = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            var       req     = new CertificateRequest("CN=localhost", key1, HashAlgorithmName.SHA256);
            var       san     = new SubjectAlternativeNameBuilder();
            san.AddDnsName("localhost");
            san.AddIpAddress(System.Net.IPAddress.Loopback);
            req.CertificateExtensions.Add(san.Build());
            using var cert    = req.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddDays(7));
            var expectedFp    = Convert.ToHexString(SHA256.HashData(cert.RawData));

            var certOnlyPath  = Path.Combine(dir, "fullchain.pem");
            var key1Path      = Path.Combine(dir, "privkey.pem");
            var wrongKeyPath  = Path.Combine(dir, "wrongkey.pem");

            File.WriteAllText(certOnlyPath, cert.ExportCertificatePem() + "\n");
            File.WriteAllText(key1Path,     key1.ExportPkcs8PrivateKeyPem() + "\n");
            File.WriteAllText(wrongKeyPath, key2.ExportPkcs8PrivateKeyPem() + "\n");

            // Certificate PEM without key and without --ntske-key -> refused with exit code 2.
            var (keylessCode, _, keylessErr) = await RunCLI([ "--ntske-cert", certOnlyPath ]);
            Assert.That(keylessCode, Is.EqualTo(2));
            Assert.That(keylessErr,  Does.Contain("--ntske-key"));

            // Certificate PEM paired with mismatched --ntske-key -> refused with exit code 2.
            var (mismatchCode, _, mismatchErr) = await RunCLI([
                                                     "--ntske-cert", certOnlyPath,
                                                     "--ntske-key",  wrongKeyPath
                                                 ]);
            Assert.That(mismatchCode, Is.EqualTo(2));
            Assert.That(mismatchErr,  Does.Contain("does not match"));

            // 5. --systemd-unit accepts target-machine paths that do not exist locally and embeds them in ExecStart=.
            var (unitCode, unitOut, unitErr) = await RunCLI([
                                                   "--systemd-unit",
                                                   "--ntske-cert", "/etc/ntsservercli/fullchain.pem",
                                                   "--ntske-key",  "/etc/ntsservercli/privkey.pem"
                                               ],
                                               DefaultServiceConfigPath: Path.Combine(dir, "no-service-config.json"));
            Assert.That(unitCode, Is.EqualTo(0), unitErr);
            Assert.That(unitOut,  Does.Contain("--ntske-cert /etc/ntsservercli/fullchain.pem"));
            Assert.That(unitOut,  Does.Contain("--ntske-key /etc/ntsservercli/privkey.pem"));

            // 6. Live startup with --ntske-cert and --ntske-key presents the exact PEM certificate on NTS-KE over TLS 1.3.
            var httpPort     = TestPorts.Free();
            var ntsKEPort    = TestPorts.Free();
            var ntsKESSHPort = TestPorts.Free();
            var ntpPort      = FreeUDPPort();
            var stopTcs      = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

            var runTask = RunCLI([
                              "--listen",         "127.0.0.1",
                              "--port",           httpPort.ToString(),
                              "--no-ssh",
                              "--ntske-port",     ntsKEPort.ToString(),
                              "--ntske-ssh-port", ntsKESSHPort.ToString(),
                              "--ntske-cert",     certOnlyPath,
                              "--ntske-key",      key1Path,
                              "--ntp-port",       ntpPort.ToString(),
                              "--accounts",     Path.Combine(dir, "accounts"),
                              "--config",       Path.Combine(dir, "configuration.json"),
                              "--certificates", Path.Combine(dir, "certificates"),
                              "--no-log-file"
                          ],
                          StopWhen: stopTcs.Task);

            try
            {

                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(2) };

                for (var i = 0; i < 60 && !runTask.IsCompleted; i++)
                {
                    try
                    {
                        var resp = await http.GetAsync($"http://127.0.0.1:{httpPort}/");
                        if (resp.IsSuccessStatusCode)
                            break;
                    }
                    catch
                    { }
                    await Task.Delay(100);
                }

                String? presentedFp = null;

                var ntsClient = new NTSClient(
                                    DomainName.Parse("localhost"),
                                    NTSKE_Port:                  ntsKEPort,
                                    NTP_Port:                    ntpPort,
                                    RemoteCertificateValidator:  (_, presented, _, _, _) => {
                                                                     if (presented is null)
                                                                         return TLSValidationResult.Failed("no cert");
                                                                     presentedFp = Convert.ToHexString(SHA256.HashData(presented.RawData));
                                                                     return TLSValidationResult.Success();
                                                                 },
                                    IPVersionPreference:         IPVersionPreference.IPv4Only,
                                    Timeout:                     TimeSpan.FromSeconds(5)
                                );

                var keResult = await ntsClient.GetNTSKERecords();
                Assert.That(keResult.Success, Is.True, keResult.ErrorMessage?.ToString());
                Assert.That(presentedFp,      Is.EqualTo(expectedFp));

            }
            finally
            {
                stopTcs.TrySetResult();
            }

            var finished = await runTask.WaitAsync(TimeSpan.FromSeconds(20));
            Assert.That(finished.ExitCode, Is.EqualTo(0), finished.StdErr);
            Assert.That(finished.StdOut,   Does.Contain("fullchain.pem"));

        }

        #endregion

    }

}
