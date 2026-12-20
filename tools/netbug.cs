// netbug - lightweight always-on network health logger.
//
// A round starts every second: gateway, 1.1.1.1, 162.159.192.1 (Cloudflare anycast edge) and 8.8.8.8 pings in parallel, packet counters, and the
// active interface on Windows network events (every second while failing, else every 10 s). DNS (the
// gateway, else the adapter's own DNS servers; every 2 s, a failed query retried the next second), a TCP
// connect (every 10 s, retried every second while failing; github.com:443, and 1.1.1.1:443 when that
// fails, so it fails only when both do) and
// the gateway MAC + ARP entry type (every 10 s) run in the background: a round never waits for them, it
// uses their latest results. UDP port usage is read every 10 s and the public IP every 5 min. These
// schedules follow a monotonic clock (GetTickCount64), so a slow probe doesn't stretch them and a change
// of the system time doesn't freeze or bunch them. A gap of more than 30 s between rounds (the laptop
// slept) ends a running outage at the last sample and is logged as a gap, not counted as an outage.
// Background threads keep one long-lived TLS connection (HEAD every 15 s) and one
// long-lived UDP socket doing STUN every 2 s (UDP RTT + NAT mapping).
// With the interface scan it also notes the active interface's type (ethernet / wifi / ...), its Wi-Fi
// network (SSID, from the WLAN API), the VPN adapters that are up (never picked as the active interface)
// and the adapter Windows routes 1.1.1.1 through. The interface's Windows network profile name (WMI, in
// the background on a new interface or a Windows network event, else every 5 min) goes in its own column:
// the page shows it in place of the SSID when Windows hides that (no location access). Another adapter,
// gateway IP, Wi-Fi name or profile is a new network (see CheckNetwork): its gateway MAC trust, ARP history
// and Cloudflare usual time start over. The active interface is the non-VPN adapter Windows
// routes 1.1.1.1 through, else a wired one, else any one with a gateway; when that route goes through a
// VPN adapter, the internet probes measure the tunnel, not the ISP route (logged).
// Cloudflare route check: 1.1.1.1 or 162.159.192.1 losing pings or running at twice its usual time (learned again on each
// network) for 30 s while 8.8.8.8 is fine is logged as CLOUDFLARE ROUTE DEGRADED (Discord and other
// Cloudflare-hosted services suffer then); it isn't an outage.
// Writes a CSV row every 5 s, and every 1 s during (and 60 s after) a failure that can make an outage, lag
// or a router check (not for warnings like gateway-only ping loss). Outage/LAG start/end, Cloudflare route, link, interface, Wi-Fi network, network profile, VPN adapters, VPN
// routing, gateway MAC, public IP, NAT mapping, TCP-connection deaths and UDP-usage changes go to
// events.log. An outage, 5 s of lag, high UDP usage, a gateway MAC change or detected ARP spoofing
// triggers snapshot.ps1, at most once per 60 s (10 min in minimal mode).
// ARP spoofing defence: every 10 s the gateway's ARP entry type is read (static = pinned,
// dynamic = learned). A MAC for the gateway IP other than the trusted one (the first seen
// on this network, or the pinned or proven one) is logged as GATEWAY MAC CHANGED.
// A continuous ARP-only capture (pktmon in real-time mode, read line by line, last 15 min used, cleared on a new network)
// runs all the time. Every 5 min, and when a snapshot starts, its new frames are judged: any other MAC
// claiming the gateway IP or this laptop's IP is ARP SPOOFING DETECTED, even while a pinned entry makes
// Windows ignore it. A snapshot saves the ARP from the 15 min before it (<snapshot>.ring.txt). See the
// "ARP watch" section.
// MAC announce: about once a second this laptop sends an ARP request (sender = its own IP and MAC),
// so a router told a fake MAC for this laptop learns the real one again within a second. Off in minimal
// mode and on a phone tether. See the "MAC announce" section.
// Minimal mode (a page switch, on by itself on a phone's USB tether or a mobile broadband adapter, kept
// on for 60 s when the tether drops out): on the internet only a 1.1.1.1 ping every 2 s (8.8.8.8 only
// when it fails), DNS every 60 s, the public IP every 30 min and the update check every 15 min; TCP, TLS,
// UDP, the regular 8.8.8.8 and 162.159.192.1 pings, the Cloudflare route check, MAC announce, ARP capture and the automatic
// router check stop. See the "minimal mode" section.
// logs/ is kept under 30 days and 500 MB (netbug.settings is left out); events.log moves to
// events-<time>.log at 20 MB, and those age out like the rest.
// An hourly health line is written, and past 200 MB private memory / 5000 handles / 100 threads netbug
// restarts itself through its logon task (see Restart).
// A dashboard (tools/dashboard.html + its font + /api/state + /api/events) is served on port 8787 on all
// interfaces (Tailscale included): other devices can view it and toggle Minimal mode, while Protection
// and System controls work only from this laptop.
// netbug adds the inbound Windows Firewall rule for TCP 8787 when it starts, so other devices reach
// the dashboard without a manual rule.
// Router check and pin (the dashboard's Protection tab, for the person at this laptop
// only): finds the real router MAC by testing every MAC that claims the gateway IP (or tests one known
// or typed MAC), and can pin it as a permanent ARP entry. On a phone tether the checks, pinning, the
// auto-detect switch and the MAC announce are all off (an existing pin can still be removed); Check now
// is also refused in minimal mode, and no check starts while a snapshot runs. A check's seconds are tagged router_check, never an outage; an
// update, uninstall or restart waits for it, and one interrupted anyway is undone at the next start. See
// the "router check and pin" section.
//
// Started without admin rights (a double-click), netbug asks for UAC, starts an elevated copy and
// opens the dashboard in the default browser. The first elevated start sets up the "netbug" logon task
// (see the "install" section). A lone netbug.exe (no dashboard.html next to it, e.g. a GitHub release
// download) installs itself to %ProgramData%\netbug, runs from there and unpacks its page, font and
// scripts from its own resources.
// netbug.exe --uninstall removes the task and the router pin (and, for a lone exe, its program files in
// %ProgramData%\netbug). The logs always stay.
// Export and updates (the page's System tab, this laptop only): one zip of everything in
// logs/ plus the in-memory ARP ring, nothing redacted, downloaded through the browser. Every 15 min (in
// minimal mode too, and on the page's button) netbug asks GitHub for the latest release; a lone exe installs a
// newer one by itself (the page shows a progress bar and the current step), a repo copy only reports it.
// See "export and updates".
//
// Build: tools\build.ps1 (csc with the page, font, scripts and, when present, tools\routers.local.txt
// embedded; the release exe is built with it). routers.local.txt, gitignored: known router MACs, offered on
// the page only on the network they belong to, see "router check and pin".

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.IO.Compression;
using System.Management;

[assembly: System.Reflection.AssemblyTitle("netbug")]
[assembly: System.Reflection.AssemblyVersion(NetBug.Version)]
[assembly: System.Reflection.AssemblyFileVersion(NetBug.Version)]

class NetBug
{
    // the release version: an update is a GitHub release with a higher tag (see "export and updates")
    public const string Version = "2.0.7";

    [DllImport("iphlpapi.dll")]
    static extern int GetExtendedUdpTable(IntPtr table, ref int size, bool sort, int af, int tableClass, int reserved);

    [DllImport("iphlpapi.dll")]
    static extern int SendARP(int destIp, int srcIp, byte[] mac, ref int macLen);

    [DllImport("iphlpapi.dll")]
    static extern int GetIpNetTable(IntPtr table, ref int size, bool order);

    [DllImport("iphlpapi.dll")]
    static extern int ResolveIpNetEntry2(IntPtr row, IntPtr sourceAddress);

    [DllImport("iphlpapi.dll")]
    static extern int DeleteIpNetEntry2(IntPtr row);

    [DllImport("iphlpapi.dll")]
    static extern int GetBestInterface(uint destAddr, out uint bestIfIndex);

    [DllImport("kernel32.dll")]
    static extern ulong GetTickCount64();

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr CreateJobObject(IntPtr attrs, string name);

    [DllImport("kernel32.dll")]
    static extern bool SetInformationJobObject(IntPtr job, int cls, IntPtr info, int len);

    [DllImport("kernel32.dll")]
    static extern bool AssignProcessToJobObject(IntPtr job, IntPtr proc);

    [DllImport("kernel32.dll")]
    static extern bool CloseHandle(IntPtr handle);

    [StructLayout(LayoutKind.Sequential)]
    struct JOBOBJECT_BASIC_LIMIT_INFORMATION
    {
        public long PerProcessUserTimeLimit, PerJobUserTimeLimit;
        public int LimitFlags;
        public UIntPtr MinimumWorkingSetSize, MaximumWorkingSetSize;
        public int ActiveProcessLimit;
        public UIntPtr Affinity;
        public int PriorityClass, SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct IO_COUNTERS
    {
        public ulong ReadOperationCount, WriteOperationCount, OtherOperationCount;
        public ulong ReadTransferCount, WriteTransferCount, OtherTransferCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct JOBOBJECT_EXTENDED_LIMIT_INFORMATION
    {
        public JOBOBJECT_BASIC_LIMIT_INFORMATION BasicLimitInformation;
        public IO_COUNTERS IoInfo;
        public UIntPtr ProcessMemoryLimit, JobMemoryLimit, PeakProcessMemoryUsed, PeakJobMemoryUsed;
    }

    [DllImport("wlanapi.dll")]
    static extern int WlanOpenHandle(int clientVersion, IntPtr reserved, out int negotiatedVersion, out IntPtr handle);

    [DllImport("wlanapi.dll")]
    static extern int WlanCloseHandle(IntPtr handle, IntPtr reserved);

    [DllImport("wlanapi.dll")]
    static extern int WlanEnumInterfaces(IntPtr handle, IntPtr reserved, out IntPtr list);

    [DllImport("wlanapi.dll")]
    static extern int WlanQueryInterface(IntPtr handle, ref Guid iface, int opCode, IntPtr reserved, out int size, out IntPtr data, IntPtr valueType);

    [DllImport("wlanapi.dll")]
    static extern void WlanFreeMemory(IntPtr memory);

    [DllImport("iphlpapi.dll", SetLastError = true)]
    static extern IntPtr IcmpCreateFile();

    [DllImport("iphlpapi.dll")]
    static extern bool IcmpCloseHandle(IntPtr handle);

    [DllImport("iphlpapi.dll", SetLastError = true)]
    static extern int IcmpSendEcho2Ex(IntPtr handle, IntPtr ev, IntPtr apc, IntPtr apcContext, uint source, uint dest,
        byte[] data, short dataSize, ref IpOptions options, IntPtr reply, int replySize, int timeout);

    [StructLayout(LayoutKind.Sequential)]
    struct IpOptions { public byte Ttl, Tos, Flags, OptionsSize; public IntPtr OptionsData; }

    [DllImport("ntdll.dll")]
    static extern int NtQueryInformationProcess(IntPtr process, int infoClass, ref ProcessInfo info, int size, out int returned);

    [StructLayout(LayoutKind.Sequential)]
    struct ProcessInfo { public IntPtr Reserved1, Peb, Reserved2, Reserved3, Pid, ParentPid; }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern bool MoveFileEx(string existing, string newName, int flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern int MessageBox(IntPtr owner, string text, string caption, uint type);

    const int UdpWarnThreshold = 3000;   // Windows has 16384 dynamic UDP ports
    const string TcpProbeHost = "github.com";
    const int RetentionDays = 30;

    static string baseDir, logDir, snapDir;
    static readonly Random rng = new Random();   // shared by threads: only through RandInt / RandBytes

    static int RandInt(int max) { lock (rng) return rng.Next(max); }
    static void RandBytes(byte[] b) { lock (rng) rng.NextBytes(b); }

    // seconds on a monotonic clock that keeps counting through sleep and ignores changes of the system time
    static double Mono() { return GetTickCount64() / 1000.0; }

    // state carried between iterations
    static bool inOutage;
    static DateTime outageStart, outageLastBad, firstBadAt;   // firstBadAt: the first bad second of the current streak
    static double outageStartMono, outageLastBadMono, firstBadAtMono;
    static double fastUntil, lastSnapshot = double.MinValue;  // Mono() seconds
    static readonly object snapLock = new object();
    static string outageWhat = "";
    static string wiredId = "";   // the wired adapter last used, whose link state is logged
    static string lastIface = "", lastEthLink = "", lastGwMac = "", lastPubIp = "", pubIp = "";
    static readonly object pubLock = new object();
    static int udpTotal = -1;
    static string udpTop = "";
    static int tcpMs = NotYet, dnsMs = NotYet;
    static volatile string gwMac = "";
    // ARP spoofing defence: the gateway's ARP entry type (static = pinned, dynamic = learned),
    // a loud alert when the gateway MAC changes while the gateway IP stays the same, and the
    // continuous ARP capture (see "ARP watch"), which reports anyone else claiming the gateway IP or
    // this laptop's IP.
    // The trusted MAC is the first one seen on a network (see CheckNetwork: another network can use the same
    // gateway IP), replaced by a pin or by a MAC a router check proved (the first one seen can be an
    // impostor already answering). It is not replaced by a changed MAC, so a poisoned ARP cache can't make
    // the impostor "trusted".
    static volatile string gwArp = "";
    static string lastGwArp = "", trustedGwMac = "", trustedGwIp = "";
    static int trustedGen = -1;   // the network generation it belongs to
    static volatile string gwAlert = "";
    static double gwAlertAtMono = double.MinValue;
    static volatile string arpWatch = "";
    static readonly object watchLock = new object(), reportLock = new object();
    static bool udpWarned;
    static int failStreak;
    const int LagGwMs = 15;
    static bool inLag, lagSnapped;
    static DateTime lagStart, lagLastBad;
    static double lagStartMono, lagLastBadMono;
    static long lagMaxGw;
    static int lagLoss, lagSamples;
    static string lastTcpReason = "";
    static int tcpRepeats;
    static IPAddress tcpProbeIp;
    static double tcpProbeLookedUp = double.MinValue;
    static long lastTx = -1, lastRx = -1;
    static string currentDay = "";

    // background probes: the round starts one when it's due and none is running, and uses the latest result
    static Task<int> dnsTask, tcpTask;
    static Task<string[]> arpTask;   // { gateway MAC, ARP entry type }

    // the four pings, one reused Ping each (a round waits for all four, so none is ever busy twice)
    static readonly Ping pingGw = new Ping(), pingCf = new Ping(), pingCfEdge = new Ping(), pingG = new Ping();
    static readonly IPAddress CfIp = IPAddress.Parse("1.1.1.1"), CfEdgeIp = IPAddress.Parse("162.159.192.1"), GIp = IPAddress.Parse("8.8.8.8");

    // Cloudflare route check (see CfRoute): tracks both 1.1.1.1 and 162.159.192.1 (Cloudflare's
    // anycast edge prefix, which can route to a different PoP than 1.1.1.1)
    class CfTarget
    {
        public readonly string Name;
        public readonly int[] Win = new int[30];
        public readonly int[] History = new int[1800];   // answered pings, last 30 min
        public int HistPos, HistCount, Base = -1;
        public double BaseAt = double.MinValue;
        public bool BadHit;
        public int WorstMed, WorstLoss;
        public CfTarget(string name) { Name = name; }
        public void Reset() { HistPos = 0; HistCount = 0; Base = -1; BaseAt = double.MinValue; BadHit = false; WorstMed = -1; WorstLoss = 0; }
        public void Add(int pos, int ms, bool learn, double mono)
        {
            Win[pos] = ms;
            if (ms >= 0 && learn)
            {
                History[HistPos] = ms;
                HistPos = (HistPos + 1) % History.Length;
                if (HistCount < History.Length) HistCount++;
            }
            if (learn && mono - BaseAt >= 60 && HistCount >= 60)
            {
                var sorted = new int[HistCount];
                Array.Copy(History, sorted, HistCount);
                Array.Sort(sorted);
                Base = Math.Max(1, sorted[HistCount / 10]);
                BaseAt = mono;
            }
        }
    }
    static readonly CfTarget[] cfTargets = { new CfTarget("1.1.1.1"), new CfTarget("162.159.192.1") };
    static readonly int[] gWin = new int[30];   // the last 30 rounds
    static int cfWinPos, cfWinCount;
    static bool cfBad;
    static string cfBadWho = "";
    static DateTime cfBadStart, cfBadLast;
    static double cfBadStartMono, cfBadLastMono;
    static double cfGoodSince = double.MinValue;

    // UDP path check: one long-lived UDP socket (like a Discord/Valorant voice flow) sends a
    // STUN binding request every 2 s and reads back the public ip:port the NAT mapped it to.
    static readonly string[] StunServers = { "stun.cloudflare.com:3478", "stun.l.google.com:19302" };
    static UdpClient stunSock;
    static readonly Dictionary<string, IPAddress> stunIps = new Dictionary<string, IPAddress>();
    static bool stunReresolve;   // StunLoop thread only: resolve the STUN servers again on the next probe
    static int stunGen;          // bumped whenever stunSock is closed/recreated so Run resets lastMapBy
    static int lastStunGen;
    static volatile int udpMs = NotYet;
    static volatile string udpMap = "";
    static string lastUdpMap = "";
    // the last public ip:port each STUN server ("cf" / "g") reported: two servers may see different ports
    // behind some NATs, so a mapping only counts as changed when the same server reports a new one
    static readonly Dictionary<string, string> lastMapBy = new Dictionary<string, string>();

    // dashboard: the main loop publishes its latest sample and keeps the last 300 s for the chart
    const int DashPort = 8787;
    static readonly DateTime started = DateTime.Now;
    static readonly double startedMono = Mono();
    static volatile string sampleJson = "null";
    static readonly string[] hist = new string[300];
    static int histPos, histCount;
    static double dashMemMb;
    static double dashMemAt = double.MinValue;
    static readonly object memLock = new object();

    const long LogCapBytes = 500L * 1024 * 1024;   // hard cap for logs/, oldest snapshots then CSVs go first
    const string CsvHeader = "time,iface,eth_link,ip,gw,gw_mac,gw_arp,gw_ms,cf_ms,g_ms,dns_ms,tcp_ms,udp_ms,udp_map,tx_pkts,rx_pkts,udp_total,udp_top,public_ip,fail,date,utc_offset,iface_type,ssid,vpn,via,net_profile,minimal,cf_edge_ms";

    static void Main(string[] args)
    {
        string exeDir = AppDomain.CurrentDomain.BaseDirectory;
        portable = !File.Exists(Path.Combine(exeDir, "dashboard.html"));
        if (portable) baseDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "netbug");
        else baseDir = Path.GetFullPath(Path.Combine(exeDir, ".."));
        logDir = Path.Combine(baseDir, "logs");
        snapDir = Path.Combine(logDir, "snapshots");
        bool uninstall = args.Contains("--uninstall");
        if (!IsAdmin()) { if (uninstall) Elevate("--uninstall"); else Launch(); return; }
        int ri = Array.IndexOf(args, "--relaunch");
        if (ri >= 0 && ri + 1 < args.Length && Relaunch(args[ri + 1])) return;   // the task started the new copy
        if (uninstall)
        {
            Uninstall(Process.GetCurrentProcess().Id);
            MessageBox(IntPtr.Zero, "netbug is removed: its scheduled task, the router pin" + (portable ? " and its program files" : "") +
                ". The logs stay in " + logDir + ".", "netbug", 0x40);
            return;
        }
        // opened by hand as admin (UAC off, or "Run as administrator"): show the page too. Not when
        // started by the launcher (it opens the page itself), the logon task or a self-restart.
        bool openPage = !args.Contains("--from-launcher") && ParentName() == "explorer";

        using (var self = Process.GetCurrentProcess())
        {
            self.PriorityClass = ProcessPriorityClass.BelowNormal;
            // at most 4 logical processors: the 4 highest-numbered (core 0 takes most interrupts). Child
            // processes (pktmon, PowerShell, netsh) inherit it. netbug needs far less than one core.
            int n = Environment.ProcessorCount;
            if (n > 4 && n <= 64) self.ProcessorAffinity = (IntPtr)(0xFL << (n - 4));
        }
        ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072;   // TLS 1.2; .NET 4.0 defaults to TLS 1.0

        Directory.CreateDirectory(snapDir);
        if (Install(openPage)) return;   // the scheduled task's copy runs instead of this one
        LoadSettings();

        using (var mutex = new Mutex(false, "Global\\netbug"))
        {
            // wait a little so a restart (see Restart) can take over from the exiting instance
            try { if (!mutex.WaitOne(15000)) { if (openPage) OpenPage(); return; } }   // another instance is running
            catch (AbandonedMutexException) { }
            if (portable) Unpack();   // only once this is the running instance: never under a running one's feet
            foreach (var f in Directory.GetFiles(logDir, "arpring-*")) try { File.Delete(f); } catch { }   // ARP capture files: netbug writes none, any found are leftovers
            Event("netbug started" + (portable ? " (portable, files in " + baseDir + ")" : ""));
            Task.Run(() => EnsureFirewallRule());
            RestoreArpTest("netbug stopped during it");   // before anything reads the gateway's entry
            new Thread(PersistentTcpLoop) { IsBackground = true, Priority = ThreadPriority.BelowNormal }.Start();
            new Thread(StunLoop) { IsBackground = true, Priority = ThreadPriority.BelowNormal }.Start();
            new Thread(DashboardLoop) { IsBackground = true, Priority = ThreadPriority.BelowNormal }.Start();
            new Thread(AnnounceLoop) { IsBackground = true, Priority = ThreadPriority.BelowNormal }.Start();
            new Thread(RingLoop) { IsBackground = true, Priority = ThreadPriority.BelowNormal }.Start();
            new Thread(UpdateLoop) { IsBackground = true, Priority = ThreadPriority.BelowNormal }.Start();
            if (portable) Task.Run(() => { Thread.Sleep(30000); DeleteUpdateFiles(); });   // left by a failed update
            if (openPage) Task.Run(() => { for (int i = 0; i < 60 && !PageUp(); i++) Thread.Sleep(500); OpenPage(); });
            Run();
        }
    }

    // ---------------------------------------------------------------- start-up

    static readonly string PageUrl = "http://localhost:" + DashPort + "/";

    static bool IsAdmin()
    {
        using (var id = WindowsIdentity.GetCurrent()) return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
    }

    // Not elevated: if netbug already runs (and, for a lone exe, this copy is the installed one), just
    // open its page. Otherwise start an elevated copy (UAC prompt), which installs or updates netbug and
    // starts it, then wait for the dashboard and open it here, so the browser itself doesn't run as admin.
    static void Launch()
    {
        if (PageUp() && !(portable && !InstalledCopyMatches())) { OpenPage(); return; }
        if (!Elevate("--from-launcher")) return;
        for (int i = 0; i < 60 && !PageUp(); i++) Thread.Sleep(500);
        OpenPage();
    }

    static bool Elevate(string arg)
    {
        try
        {
            Process.Start(new ProcessStartInfo(SelfPath(), arg) { UseShellExecute = true, Verb = "runas" });
            return true;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            MessageBox(IntPtr.Zero, "netbug needs administrator rights to watch the network and to pin the router's address.\n\nRun it again and choose Yes.", "netbug", 0x30);
            return false;
        }
    }

    static string SelfPath()
    {
        using (var me = Process.GetCurrentProcess()) return Path.GetFullPath(me.MainModule.FileName);
    }

    static bool PageUp()
    {
        try
        {
            var req = (HttpWebRequest)WebRequest.Create(PageUrl + "api/state");
            req.Timeout = 1000; req.Proxy = null;
            using (req.GetResponse()) return true;
        }
        catch { return false; }
    }

    static void OpenPage()
    {
        try { Process.Start(new ProcessStartInfo(PageUrl) { UseShellExecute = true }); } catch { }
    }

    static string ParentName()
    {
        try { using (var parent = Process.GetProcessById(ParentPid())) return parent.ProcessName.ToLowerInvariant(); }
        catch { return ""; }
    }

    static int ParentPid()
    {
        var info = new ProcessInfo(); int returned;
        using (var me = Process.GetCurrentProcess())
            return NtQueryInformationProcess(me.Handle, 0, ref info, Marshal.SizeOf(info), out returned) == 0 ? info.ParentPid.ToInt32() : -1;
    }

    // Restarts netbug (an update, the health limit) through its logon task, so the new copy runs under the
    // task again and its restart-after-a-crash covers it: starts "<exe> --relaunch <this pid>" and exits.
    // The caller has paused the ARP capture if it could.
    static void Restart(string exe)
    {
        int pid = Process.GetCurrentProcess().Id;
        Process.Start(new ProcessStartInfo(exe, "--relaunch " + pid) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe) });
        Environment.Exit(0);
    }

    // "--relaunch <pid>": waits until that netbug has exited, then has the task start netbug. Returns true
    // when the task did; false (no task for this exe, or it didn't start) means this process runs netbug
    // itself, as before.
    static bool Relaunch(string pidArg)
    {
        int pid;
        if (int.TryParse(pidArg, out pid))
            try { using (var old = Process.GetProcessById(pid)) old.WaitForExit(30000); } catch { }   // already gone
        try
        {
            if (!PathEq(TaskCommand(), SelfPath())) return false;
            Run("schtasks.exe", "/Run /TN " + TaskName);
            for (int i = 0; i < 20; i++)
            {
                Thread.Sleep(500);
                if (Run("schtasks.exe", "/Query /TN " + TaskName + " /FO CSV /NH").IndexOf("\"Running\"", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            }
        }
        catch { }
        return false;
    }

    // ---------------------------------------------------------------- install
    // netbug runs from a logon task named "netbug" (elevated, no time limit, restarted every minute
    // after a crash, also on battery). The first elevated start sets it up:
    // - lone exe: copies itself to %ProgramData%\netbug\netbug.exe (Administrators and SYSTEM write,
    //   Users read), registers the task for that copy, starts it and exits. A different build run later
    //   replaces the installed copy the same way (update).
    // - repo copy (tools\netbug.exe): registers the task for this exe only when no "netbug" task exists,
    //   and keeps running.
    // --uninstall (or the page's Uninstall button, lone exe only) removes the task, the router pin and,
    // for a lone exe, everything in %ProgramData%\netbug except logs\ (the exe, the unpacked page and
    // scripts). The logs always stay; a later install appends to them.

    const string TaskName = "netbug";

    static string InstalledExe() { return Path.Combine(baseDir, "netbug.exe"); }

    static bool PathEq(string a, string b) { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }

    // a lone exe: true when this process is the installed copy or byte-identical to it
    static bool InstalledCopyMatches()
    {
        string self = SelfPath(), inst = InstalledExe();
        if (PathEq(self, inst)) return true;
        try { return File.Exists(inst) && File.ReadAllBytes(self).SequenceEqual(File.ReadAllBytes(inst)); }
        catch { return false; }
    }

    // the exe the "netbug" task runs, "" when there is no such task
    static string TaskCommand()
    {
        var m = Regex.Match(Run("schtasks.exe", "/Query /TN " + TaskName + " /XML").Replace("\0", ""), "<Command>([^<]*)</Command>");
        return m.Success ? System.Security.SecurityElement.FromString("<c>" + m.Groups[1].Value + "</c>").Text.Trim('"') : "";
    }

    // Returns true when this process should exit because the task's copy runs instead.
    static bool Install(bool openPage)
    {
        try
        {
            string self = SelfPath(), cmd = TaskCommand();
            if (!portable)
            {
                if (cmd != "") return false;
                RegisterTask(self);
                Event("netbug installed: logon task '" + TaskName + "' runs " + self);
                return false;
            }
            string inst = InstalledExe();
            bool isInstalled = PathEq(self, inst);
            if (PathEq(cmd, inst) && InstalledCopyMatches())
            {
                if (isInstalled) return false;
                Run("schtasks.exe", "/Run /TN " + TaskName);   // already installed: make sure it runs
            }
            else
            {
                Event((cmd == "" ? "installing netbug: " : "updating netbug: ") + inst);
                if (cmd != "") Run("schtasks.exe", "/End /TN " + TaskName);
                StopOthers();
                if (!isInstalled)
                    for (int i = 0; ; i++)
                    {
                        try { File.Copy(self, inst, true); break; }
                        catch (IOException) { if (i == 10) throw; Thread.Sleep(500); }
                    }
                // %ProgramData% lets every user add files to new folders; an elevated task must not load
                // anything a non-admin could drop next to it
                Run("icacls.exe", "\"" + baseDir + "\" /inheritance:r /grant:r *S-1-5-32-544:(OI)(CI)F *S-1-5-18:(OI)(CI)F *S-1-5-32-545:(OI)(CI)RX /Q");   // the folder only: its contents inherit this (with /T, files got an empty ACL)
                RegisterTask(inst);
                Event("netbug installed: logon task '" + TaskName + "' runs " + inst);
                if (isInstalled) return false;
                Run("schtasks.exe", "/Run /TN " + TaskName);
            }
            if (openPage) { for (int i = 0; i < 60 && !PageUp(); i++) Thread.Sleep(500); OpenPage(); }
            return true;
        }
        catch (Exception ex) { Event("install failed, running without the task: " + ex.Message); return false; }
    }

    // the same settings as the task set up by hand on the original laptop
    static void RegisterTask(string exe)
    {
        string user, sid;
        using (var id = WindowsIdentity.GetCurrent()) { user = id.Name; sid = id.User.Value; }
        Func<string, string> x = System.Security.SecurityElement.Escape;
        string xml = "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n" +
            "<Task version=\"1.3\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">" +
            "<RegistrationInfo><Description>netbug: lightweight network outage logger</Description></RegistrationInfo>" +
            "<Principals><Principal id=\"Author\"><UserId>" + x(sid) + "</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>" +
            "<Settings><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>" +
            "<ExecutionTimeLimit>PT0S</ExecutionTimeLimit><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>" +
            "<RestartOnFailure><Count>999</Count><Interval>PT1M</Interval></RestartOnFailure></Settings>" +
            "<Triggers><LogonTrigger><UserId>" + x(user) + "</UserId></LogonTrigger></Triggers>" +
            "<Actions Context=\"Author\"><Exec><Command>" + x(exe) + "</Command><WorkingDirectory>" + x(Path.GetDirectoryName(exe)) + "</WorkingDirectory></Exec></Actions></Task>";
        string file = Path.Combine(Path.GetTempPath(), "netbug-task-" + Guid.NewGuid().ToString("N") + ".xml");
        File.WriteAllText(file, xml, Encoding.Unicode);
        try { Run("schtasks.exe", "/Create /TN " + TaskName + " /XML \"" + file + "\" /F"); }
        finally { File.Delete(file); }
        if (!PathEq(TaskCommand(), exe)) throw new Exception("schtasks /Create did not register the task");
    }

    // Ends every other netbug except this process and the launcher that started it (it opens the page).
    // Any process named netbug*: a browser saves a second download as "netbug (1).exe".
    static void StopOthers()
    {
        KillNetbugs(Process.GetCurrentProcess().Id, ParentPid());
        Run("pktmon.exe", "stop");   // the killed copy's ARP capture would keep running
    }

    static void KillNetbugs(int keep, int keep2)
    {
        foreach (var p in Process.GetProcesses())
            using (p)
                if (p.Id != keep && p.Id != keep2 && p.ProcessName.StartsWith("netbug", StringComparison.OrdinalIgnoreCase))
                    try { p.Kill(); p.WaitForExit(5000); } catch { }
    }

    // `keep`: a process to spare (the uninstalling one, which exits right after)
    static void Uninstall(int keep)
    {
        Event("netbug uninstalled: logon task removed, router pin removed" + (portable ? ", program files removed (logs kept)" : ""));
        Run("schtasks.exe", "/Delete /TN " + TaskName + " /F");   // not /End: that would end `keep` when the task runs it
        KillNetbugs(keep, ParentPid());
        Run("pktmon.exe", "stop");
        RestoreArpTest("netbug was uninstalled during it");
        foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
        {
            int idx = IfIndex(ni);
            if (idx < 0) continue;
            foreach (var g in ni.GetIPProperties().GatewayAddresses)
                if (g.Address.AddressFamily == AddressFamily.InterNetwork && PersistentPin(idx, g.Address) != "")
                {
                    Netsh(string.Format("interface ipv4 delete neighbors name={0} address={1}", idx, g.Address));
                    lock (pinLock) pinCacheAt = double.MinValue;
                }
        }
        if (portable) RemoveProgram();
    }

    // A lone exe's folder without its logs: every file and folder in %ProgramData%\netbug except logs\.
    static void RemoveProgram()
    {
        Directory.SetCurrentDirectory(Path.GetTempPath());   // the task starts netbug with baseDir as its working folder
        foreach (var d in Directory.GetDirectories(baseDir))
            if (!PathEq(Path.GetFileName(d), "logs")) RemoveDir(d);
        foreach (var f in Directory.GetFiles(baseDir)) DeleteOrLater(f);
    }

    // Deletes a file; one still in use (the running exe) is moved to the temp folder and deleted at the next restart.
    static void DeleteOrLater(string f)
    {
        for (int i = 0; i < 10; i++)   // a just-killed copy may still hold it for a moment
            try { File.Delete(f); return; } catch { Thread.Sleep(300); }
        DeleteAtReboot(f);
    }

    // A file in use: moved to the temp folder (so its folder can go now) and deleted at the next restart.
    static void DeleteAtReboot(string f)
    {
        string tmp = Path.Combine(Path.GetTempPath(), "netbug-removed-" + Guid.NewGuid().ToString("N") + Path.GetExtension(f));
        try { File.Move(f, tmp); } catch { tmp = f; }
        MoveFileEx(tmp, null, 4);   // 4 = MOVEFILE_DELAY_UNTIL_REBOOT
    }

    // Deletes a folder of a lone exe's program files (tools\). A file still in use is moved to the temp
    // folder and deleted at the next restart, so the folder goes now and a later reinstall isn't deleted
    // with it. A helper process can't do this: it would die with the task's process.
    static void RemoveDir(string dir)
    {
        Directory.SetCurrentDirectory(Path.GetTempPath());
        for (int i = 0; i < 10; i++)   // a just-killed copy may still hold files for a moment
            try { Directory.Delete(dir, true); return; } catch { Thread.Sleep(500); }
        foreach (var f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
            try { File.Delete(f); } catch { DeleteAtReboot(f); }
        foreach (var d in Directory.GetDirectories(dir, "*", SearchOption.AllDirectories).OrderByDescending(d => d.Length).Concat(new[] { dir }))
            try { Directory.Delete(d); } catch { MoveFileEx(d, null, 4); }
    }

    // A lone netbug.exe writes its page, font and scripts (embedded resources) to %ProgramData%\netbug\tools
    // each time it becomes the running instance, so the rest of netbug finds them where it always does.
    static void Unpack()
    {
        string tools = Path.Combine(baseDir, "tools");
        Directory.CreateDirectory(Path.Combine(tools, "fonts"));
        var asm = System.Reflection.Assembly.GetExecutingAssembly();
        foreach (var f in new[] { "dashboard.html", "inter.woff2", "arpwatch.ps1", "snapshot.ps1" })
            using (var res = asm.GetManifestResourceStream("netbug." + f))
            {
                if (res == null) throw new Exception("missing embedded resource netbug." + f);
                using (var file = File.Create(Path.Combine(tools, f == "inter.woff2" ? @"fonts\inter.woff2" : f)))
                    res.CopyTo(file);
            }
    }

    // The page's "Auto-detect real router" (off by default), "Keep router updated" (on by default), "Minimal mode"
    // (off by default) and "Auto on phone tether" (on by default) switches, kept across restarts
    // in logs/netbug.settings.
    static readonly object settingsLock = new object();
    static void LoadSettings()
    {
        lock (settingsLock)
            try
            {
                // one "key=value" per line, matched by the whole key ("auto" is not "minimal_auto")
                string f = Path.Combine(logDir, "netbug.settings");
                var kv = new Dictionary<string, string>();
                if (File.Exists(f))
                    foreach (var line in File.ReadAllLines(f))
                    {
                        int eq = line.IndexOf('=');
                        if (eq > 0) kv[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
                    }
                Func<string, bool, bool> get = (k, def) => { string v; return kv.TryGetValue(k, out v) ? v == "1" : def; };
                autoDetect = get("auto", false);
                announce = get("announce", true);
                minimalOn = get("minimal", false);
                minimalAuto = get("minimal_auto", true);
            }
            catch { }
    }

    static void SaveSettings()
    {
        lock (settingsLock)
            try
            {
                File.WriteAllText(Path.Combine(logDir, "netbug.settings"), "auto=" + (autoDetect ? "1" : "0") + "\r\nannounce=" + (announce ? "1" : "0") +
                    "\r\nminimal=" + (minimalOn ? "1" : "0") + "\r\nminimal_auto=" + (minimalAuto ? "1" : "0") + "\r\n");
            }
            catch { }
    }

    // ---------------------------------------------------------------- minimal mode
    //
    // For mobile data (a phone tether, a 4G/5G modem), where every extra flow costs more than on a wired
    // LAN. While it's on, netbug sends on the internet only: a ping to 1.1.1.1 every 2 s (every second while
    // it fails, and a ping to 8.8.8.8 to tell an outage from a Cloudflare-only miss), a DNS query every 60 s
    // (every second while failing), the public IP every 30 min and the update check every 15 min. The gateway ping
    // stays every second (it goes to the phone, not over the air). Off: the TCP connect, the persistent TLS
    // connection, the UDP/STUN probe, the regular 8.8.8.8 and 162.159.192.1 pings and with them the Cloudflare route check, the
    // MAC announce, the ARP capture (pktmon is stopped, freeing its buffer), the automatic router check, and
    // a snapshot's network probes and capture. Rounds without a ping use the last answer (like the background
    // probes); the CSV leaves what wasn't measured empty, the page shows "Off".
    // On when the page's "Minimal mode" switch is on, or when "Auto on phone tether" is on (the default) and the
    // active interface is a phone's USB tether (RNDIS / NCM / Apple) or a mobile broadband adapter (kept on
    // for 60 s when the tether drops out and no other network takes over). Anyone who
    // can open the page may flip both switches (POST /api/minimal with an X-Netbug-Minimal header: other
    // websites can't send that header to it, see MinimalApi).
    static volatile bool minimal, minimalOn, minimalAuto = true;
    static volatile string minimalWhy = "";   // why it's on: "manual switch", "phone tether, <adapter>", both ("manual switch + phone tether, <adapter>"), or ""

    static readonly string[] TetherWords = { "remote ndis", "rndis", "usbncm", "usb ncm", "apple mobile device ethernet", "ios usb ethernet" };
    static bool IsTether(NetworkInterface n)
    {
        if (n == null) return false;
        if (n.NetworkInterfaceType == NetworkInterfaceType.Wwanpp || n.NetworkInterfaceType == NetworkInterfaceType.Wwanpp2) return true;
        string d = (n.Description ?? "").ToLowerInvariant();
        return TetherWords.Any(w => d.Contains(w));
    }

    // POST /api/minimal?on=0|1 and/or ?auto=0|1, from any device that can open the page. The request must
    // carry the X-Netbug-Minimal header: a custom header makes a browser ask first (CORS preflight), which
    // netbug never allows, so another website open in a browser can't flip it.
    static string MinimalApi(HttpListenerContext ctx)
    {
        if (ctx.Request.HttpMethod != "POST") { ctx.Response.StatusCode = 405; return "{}"; }
        if (ctx.Request.Headers["X-Netbug-Minimal"] != "1") { ctx.Response.StatusCode = 403; return "{}"; }
        string on = ctx.Request.QueryString["on"], auto = ctx.Request.QueryString["auto"], from = ctx.Request.RemoteEndPoint == null ? "?" : ctx.Request.RemoteEndPoint.Address.ToString();
        bool onNow, autoNow;
        lock (settingsLock)
        {
            if (on == "0" || on == "1")
            {
                minimalOn = on == "1";
                Event(string.Format("minimal mode switch {0} (from {1})", minimalOn ? "on" : "off", from));
            }
            if (auto == "0" || auto == "1")
            {
                minimalAuto = auto == "1";
                Event(string.Format("minimal mode on a phone tether: {0} (from {1})", minimalAuto ? "on" : "off", from));
            }
            SaveSettings();
            onNow = minimalOn; autoNow = minimalAuto;
        }
        return new Jw().B("on", onNow).B("auto", autoNow).ToString();
    }

    static volatile bool ifDirty = true;
    static NetworkInterface scanNi;
    static IPAddress scanIp, scanGw;
    static string scanName = "", scanLink = "absent";
    // what the active interface is (ethernet / wifi / ...), its Wi-Fi network, the VPN adapters that are
    // up, and the adapter Windows actually routes 1.1.1.1 through (a VPN adapter there = a VPN is carrying
    // the internet traffic, so the internet probes measure the tunnel)
    static string scanType = "", scanSsid = "", scanVpn = "", scanVia = "", ssidIface = "";
    static bool scanViaVpn;
    static double ssidAt = double.MinValue;
    static string lastSsid = null, lastVpn = null, lastViaKey = null;   // null = nothing logged yet
    // the active interface's Windows network profile name (what Get-NetConnectionProfile shows), read in
    // the background: WMI can take a while, and unlike the SSID it doesn't need location access
    static Task<string> profTask;
    static string netProfile = "", profIface = "", lastProfile = null;
    static double profAt = double.MinValue;

    // minimal mode's 1.1.1.1 schedule: rounds since it went on, and the last answer (used by rounds without a ping)
    static int minTick;
    static long lastMinCf;
    // when a phone tether was last the active interface, and its name (minimal mode's 60 s hold)
    static double lastTetherAt = double.MinValue;
    static string lastTetherName = "";
    // UDP failures count only from here (Mono): 10 s after start-up, a new interface or leaving minimal mode
    static double udpGraceUntil = Mono() + 10;
    // the network generation the Cloudflare route check's usual time was learned on
    static int lastCfGen = -1;

    // Network generation (see CheckNetwork): bumped when the active network is another one. The trusted
    // gateway MAC, the ARP history and the Cloudflare route check's usual time belong to one generation.
    static volatile int netGen;
    static string genIface, genGw = "", genSsid = "", genProf = "";
    static long lastNetEventMs = long.MinValue;   // GetTickCount64() of Windows' last network event or wake from sleep
    static void MarkNetEvent() { Interlocked.Exchange(ref lastNetEventMs, (long)GetTickCount64()); }
    static double LastNetEventAt() { long v = Interlocked.Read(ref lastNetEventMs); return v == long.MinValue ? double.MinValue : v / 1000.0; }

    // the active network and its generation as one object, so other threads never mix old and new
    class NetNow
    {
        public readonly NetworkInterface Ni; public readonly IPAddress Ip, Gw; public readonly int Gen;
        public NetNow(NetworkInterface ni, IPAddress ip, IPAddress gw, int gen) { Ni = ni; Ip = ip; Gw = gw; Gen = gen; }
    }
    static volatile NetNow cur = new NetNow(null, null, null, 0);

    // the adapter's own DNS servers (besides the gateway), from the interface scan: the DNS check's fallback
    static IPAddress[] scanDns = new IPAddress[0];

    // the main loop's schedules, by the monotonic clock (Mono() seconds), not by loop rounds or the system time
    static double t0, nextTen, nextDns, nextArpWatch, nextPubIp, nextSizeCap, nextHealth;

    // a probe reading not measured yet (start-up, leaving minimal mode): empty in the CSV, "–" on the page.
    // -1 = failed, -2 = not measured in minimal mode ("Off").
    const int NotYet = -3;

    // no background probe of that kind in flight or waiting to be read (a finished one is read, then set to null)
    static bool Idle(Task t) { return t == null; }

    static void Run()
    {
        NetworkChange.NetworkAddressChanged += (s, e) => { ifDirty = true; MarkNetEvent(); };
        NetworkChange.NetworkAvailabilityChanged += (s, e) => { ifDirty = true; MarkNetEvent(); };
        DateTime lastLoop = DateTime.MinValue;
        double lastRow = double.MinValue, lastLoopMono = 0;
        t0 = Mono();
        nextTen = t0; nextDns = t0; nextArpWatch = t0 + 150; nextPubIp = t0 + 5; nextSizeCap = t0 + 7; nextHealth = t0 + 9;
        int healthRuns = 0;
        while (true)
        {
            var loopStart = DateTime.Now;
            double mono = Mono();
            try
            {
                if (lastLoopMono > 0 && mono - lastLoopMono > LoopGapSecs) LoopGap(lastLoop, mono - lastLoopMono);
                lastLoop = loopStart; lastLoopMono = mono;
                RotateIfNewDay(loopStart);
                bool tenS = Due(ref nextTen, 10, mono);

                // the interface scan costs ~7 ms of CPU: redo it when Windows reports an address or
                // availability change, while anything is failing, and every 10 s as a backstop
                if (ifDirty || failStreak > 0 || tenS)
                {
                    ifDirty = false;
                    scanNi = PickInterface(out scanIp, out scanGw, out scanName, out scanLink, out scanVpn, out scanVia, out scanViaVpn);
                    scanType = scanNi == null ? "" : IfType(scanNi);
                    scanDns = DnsServers(scanNi, scanGw);
                    // the SSID: on a new interface, else at most every 10 s
                    if (scanType != "wifi") scanSsid = "";
                    else if (scanName != ssidIface || mono - ssidAt >= 10)
                    {
                        scanSsid = Ssid(scanNi); ssidAt = mono; ssidIface = scanName;
                    }
                }
                IPAddress ip = scanIp, gw = scanGw;
                string ifaceName = scanName, ethLink = scanLink, ifType = scanType, ssid = scanSsid, vpn = scanVpn, via = scanVia;
                bool viaVpn = scanViaVpn;
                NetworkInterface ni = scanNi;

                // a new interface: its packet counters start fresh, and another network has another public
                // ip:port (not a NAT change)
                bool ifChanged = ifaceName != lastIface;
                if (ifChanged)
                {
                    lastTx = -1;
                    lastMapBy.Clear(); lastUdpMap = "";
                    udpGraceUntil = mono + 10;            // the UDP probe needs a moment on a new network (and at start-up)
                }

                // the network profile name: on a new interface or after a Windows network event, else every
                // 5 min; a result for an interface that is no longer the active one is dropped
                if (profTask != null && profTask.IsCompleted)
                {
                    if (profIface == ifaceName) netProfile = profTask.Status == TaskStatus.RanToCompletion ? profTask.Result : "";
                    profTask = null;
                }
                if (ni == null || profIface != ifaceName) netProfile = "";
                double netEvAt = LastNetEventAt();
                if (ni != null && Idle(profTask) && (profIface != ifaceName || mono - profAt >= 300 || netEvAt > profAt))
                {
                    int idx = IfIndex(ni);
                    profAt = mono; profIface = ifaceName;
                    profTask = idx < 0 ? Task.FromResult("") : Task.Run(() => NetProfile(idx));
                }

                CheckNetwork(ni, ifaceName, gw, ssid, mono, netEvAt);
                // publish interface, IP, gateway and generation together after CheckNetwork
                cur = new NetNow(ni, ip, gw, netGen);
                // a new network: the Cloudflare route check learns its usual times again, so one network's
                // 1.1.1.1 and 162.159.192.1 times aren't judged against another's
                if (netGen != lastCfGen)
                {
                    if (cfBad && lastCfGen >= 0) Event(string.Format("Cloudflare route check restarted: the network changed (degraded since {0:HH:mm:ss})", cfBadStart));
                    CfReset();
                    lastCfGen = netGen;
                }
                bool teth = UpdateMinimal(ni, ifaceName, mono, tenS);

                // the background probes start with the pings; a failed (or not yet made) DNS query or TCP connect
                // is re-checked as soon as the last one has finished (in minimal mode too, so one lost DNS reply
                // isn't an outage: the next second's query decides)
                if ((Due(ref nextDns, minimal ? 60 : 2, mono) || dnsMs < 0) && Idle(dnsTask))
                {
                    var server = gw; var alt = scanDns;
                    dnsTask = server == null ? Task.FromResult(-1) : Task.Run(() => DnsProbe(server, alt));
                }
                if (!minimal && (tenS || tcpMs < 0) && Idle(tcpTask)) tcpTask = Task.Run(() => TcpProbe());
                // wait for a pending profile lookup right after a network event so a hidden-SSID switch onto
                // the same gateway IP bumps netGen before the new router's MAC is judged
                bool profWait = !Idle(profTask) && mono - netEvAt < 60;
                if (!profWait && (tenS || gwMac == "") && Idle(arpTask) && gw != null && ip != null && ni != null)   // "" = not read yet on this network
                {
                    IPAddress agw = gw, aip = ip; NetworkInterface ani = ni; string gen = netGen.ToString();
                    arpTask = Task.Run(() => new[] { Arp(agw, aip), ArpEntryType(agw, ani), agw.ToString(), gen });
                }

                // minimal mode: 1.1.1.1 every other round (every round while it fails), 8.8.8.8 only while
                // 1.1.1.1 fails, 162.159.192.1 off; a round without a 1.1.1.1 ping uses the last answer, -2 = not pinged
                bool doCf = !minimal || lastMinCf < 0 || minTick++ % 2 == 0;
                bool doCfEdge = !minimal;
                bool doG = !minimal || lastMinCf < 0;
                var pGw = gw != null ? PingAsync(pingGw, gw) : Task.FromResult(-1L);
                var pCf = doCf ? PingAsync(pingCf, CfIp) : Task.FromResult(lastMinCf);
                var pCfEdge = doCfEdge ? PingAsync(pingCfEdge, CfEdgeIp) : Task.FromResult(-2L);
                var pG = doG ? PingAsync(pingG, GIp) : Task.FromResult(-2L);
                if (tenS) UdpUsage(out udpTotal, out udpTop);
                Task.WaitAll(pGw, pCf, pCfEdge, pG);
                long gwMs = pGw.Result, cfMs = pCf.Result, cfEdgeMs = pCfEdge.Result, gMs = pG.Result;
                if (minimal && doCf && cfMs < 0 && !doG)
                {
                    // 1.1.1.1 just started failing: 8.8.8.8 gets what is left of this second (the next rounds ask
                    // both at once), so the round still ends on time; if too little is left, leave it unmeasured (-2)
                    // rather than logging a fake failure
                    int budget = 950 - (int)((Mono() - mono) * 1000);
                    gMs = budget >= 100 ? PingAsync(pingG, GIp, Math.Min(800, budget)).Result : -2;
                }
                bool cfMeasured = doCf, cfEdgeMeasured = doCfEdge, gMeasured = gMs != -2;
                if (minimal) lastMinCf = cfMs;

                // a background probe that answers within 900 ms of the round's start is used in this round,
                // a slower one in a later round: the round itself never takes longer for it
                var pending = new List<Task>();
                foreach (Task t in new Task[] { dnsTask, tcpTask, arpTask }) if (t != null && !t.IsCompleted) pending.Add(t);
                int left = 900 - (int)((Mono() - mono) * 1000);
                if (pending.Count > 0 && left > 0) Task.WaitAll(pending.ToArray(), left);
                if (dnsTask != null && dnsTask.IsCompleted) { dnsMs = dnsTask.Status == TaskStatus.RanToCompletion ? dnsTask.Result : -1; dnsTask = null; }
                if (tcpTask != null && tcpTask.IsCompleted) { tcpMs = tcpTask.Status == TaskStatus.RanToCompletion ? tcpTask.Result : -1; tcpTask = null; }
                if (arpTask != null && arpTask.IsCompleted)
                {
                    // a result for a gateway or network that is no longer the current one is dropped (another
                    // network can use the same gateway IP)
                    if (arpTask.Status == TaskStatus.RanToCompletion && gw != null && arpTask.Result[2] == gw.ToString() && arpTask.Result[3] == netGen.ToString())
                    { gwMac = arpTask.Result[0]; gwArp = arpTask.Result[1]; }
                    arpTask = null;
                }
                if (gw == null) { gwMac = ""; gwArp = ""; }

                if (!minimal && Due(ref nextArpWatch, 300, mono) && gw != null && ip != null) ArpWatchStart(gw, ip, OwnMac(ni), TrustedFor(gw));
                // never on a phone tether (a check cuts the connection, and the phone is the router), even
                // with minimal mode off; StartDetect also waits for a running snapshot
                if (autoDetect && !minimal && !teth && gw != null && mono - t0 >= 20 && !fixBusy)
                {
                    double since;
                    lock (fixLock) since = mono - lastDetect;
                    if (gw.ToString() != lastDetectGw || since >= 1800 || (autoKick && since >= 300)) StartDetect("auto");
                }
                if (Due(ref nextPubIp, minimal ? 1800 : 300, mono)) RefreshPublicIp();
                if (Due(ref nextSizeCap, 600, mono)) EnforceSizeCap();
                if (Due(ref nextHealth, 600, mono)) Health(healthRuns++ % 6 == 0);   // checked every 10 min, logged hourly

                long txDelta = 0, rxDelta = 0;
                if (ni != null)
                {
                    try
                    {
                        var st = ni.GetIPv4Statistics();
                        long tx = st.UnicastPacketsSent, rx = st.UnicastPacketsReceived;
                        // counters going backwards were reset (sleep, adapter reset): this second starts them fresh
                        if (lastTx >= 0 && tx >= lastTx && rx >= lastRx) { txDelta = tx - lastTx; rxDelta = rx - lastRx; }
                        lastTx = tx; lastRx = rx;
                    }
                    catch { ifDirty = true; lastTx = -1; }   // adapter vanished mid-round: rescan next second
                }

                // ---- classify ----
                // a router check cuts the connection on purpose: its seconds are tagged, never an outage, lag or CF route fault
                bool checking = fixBusy;
                var fails = new List<string>();
                if (ni == null) fails.Add("no_iface");
                if (gw != null && gwMs < 0) fails.Add("gw");
                if (cfMs == -1 && gMs == -1) fails.Add("internet");
                if (dnsMs == -1) fails.Add("dns");
                if (!minimal && udpMs == -1 && mono >= udpGraceUntil) fails.Add("udp");   // not in the first 10 s of the probe (start-up, leaving minimal mode)
                int curStunGen = Thread.VolatileRead(ref stunGen);
                if (curStunGen != lastStunGen) { lastStunGen = curStunGen; lastMapBy.Clear(); lastUdpMap = ""; }
                string map = minimal ? "" : udpMap;
                if (map != "" && map != lastUdpMap)
                {
                    // a changed public ip:port on the same local socket means the NAT dropped the
                    // old mapping: exactly what breaks a running voice/game UDP session. Compared per
                    // STUN server: Cloudflare missing once and Google answering is not a change.
                    string tag = map.Substring(0, Math.Max(0, map.IndexOf('='))), prev;
                    if (lastMapBy.TryGetValue(tag, out prev) && prev != MapAddr(map))
                        Event(string.Format("UDP NAT mapping changed: {0}={1} -> {2}", tag, prev, map));
                    lastMapBy[tag] = MapAddr(map);
                    lastUdpMap = map;
                }
                if (!minimal && tcpMs == -1) fails.Add("tcp");
                if (udpTotal >= UdpWarnThreshold) fails.Add("udp_high");
                if (!minimal && !checking && CfRoute(cfMs, cfEdgeMs, gMs, mono)) fails.Add("cf_route");
                if (checking) fails.Add("router_check");
                string failStr = string.Join("|", fails);

                // ---- transitions ----
                if (ifChanged) { Event(string.Format("active interface: '{0}' -> '{1}' ({2}) ip={3} gw={4}", lastIface, ifaceName, ifType == "" ? "none" : ifType, ip, gw)); lastIface = ifaceName; }
                if (ssid != lastSsid && (lastSsid != null || ssid != ""))
                    Event(string.Format("Wi-Fi network: {0} -> {1}", string.IsNullOrEmpty(lastSsid) ? "none" : "'" + lastSsid + "'", ssid == "" ? "none" : "'" + ssid + "'"));
                lastSsid = ssid;
                // "none" is logged only once no lookup is pending, so a new interface logs one change, not two
                string prof = netProfile;
                if (prof != lastProfile && (lastProfile != null || prof != "") && (prof != "" || Idle(profTask)))
                {
                    Event(string.Format("network profile (Windows' name for this network, not necessarily the SSID): {0} -> {1}",
                        string.IsNullOrEmpty(lastProfile) ? "none" : "'" + lastProfile + "'", prof == "" ? "none" : "'" + prof + "'"));
                    lastProfile = prof;
                }
                if (vpn != lastVpn)
                {
                    Event(string.Format("VPN adapters up: {0} -> {1}", lastVpn == null ? "?" : lastVpn == "" ? "none" : lastVpn, vpn == "" ? "none" : vpn));
                    lastVpn = vpn;
                }
                // logged only when a VPN starts, stops or changes carrying the internet traffic, not when the
                // active interface changes or the network goes away
                string viaKey = viaVpn ? via : "";
                if (viaKey != lastViaKey && (viaKey != "" || ifaceName != ""))
                {
                    if (viaKey != "")
                        Event(string.Format("internet traffic goes through the VPN adapter '{0}', not the active interface '{1}': the 1.1.1.1, 162.159.192.1, 8.8.8.8, TCP and UDP probes measure the tunnel, not the ISP route", viaKey, ifaceName));
                    else if (lastViaKey != null)
                        Event(string.Format("internet traffic goes through the active interface '{0}' again (no VPN carries it)", ifaceName));
                    lastViaKey = viaKey;
                }
                if (ethLink != lastEthLink) { Event(string.Format("wired link: {0} -> {1}", lastEthLink == "" ? "?" : lastEthLink, ethLink)); lastEthLink = ethLink; }
                if (!checking) JudgeGateway(gw);   // a router check swaps the entry on purpose
                string curPubIp; double curPubIpAt;
                lock (pubLock) { curPubIp = pubIp; curPubIpAt = pubIpAt; }
                if (curPubIp != "" && curPubIp != lastPubIp) { Event(string.Format("public IP: {0} -> {1}", lastPubIp == "" ? "?" : lastPubIp, curPubIp)); lastPubIp = curPubIp; }
                if (udpTotal >= UdpWarnThreshold && !udpWarned) { Event(string.Format("UDP endpoints high: {0} (top: {1})", udpTotal, udpTop)); udpWarned = true; Snapshot("udp_high"); }
                if (udpTotal >= 0 && udpTotal < UdpWarnThreshold / 2) udpWarned = false;

                // LAN lag: the gateway is normally 0-1 ms away, so a slow or lost gateway ping
                // together with a slow/lost internet ping means the local segment is choking
                bool lagNow = !checking && ni != null && (gwMs >= LagGwMs || (gwMs < 0 && (cfMs == -1 || gMs == -1)));   // -2 = not pinged
                double nowMono = Mono();
                if (lagNow)
                {
                    if (!inLag) { inLag = true; lagStart = DateTime.Now; lagStartMono = nowMono; lagMaxGw = 0; lagLoss = 0; lagSamples = 0; lagSnapped = false; }
                    lagLastBad = DateTime.Now; lagLastBadMono = nowMono;
                    lagSamples++;
                    if (gwMs < 0) lagLoss++; else lagMaxGw = Math.Max(lagMaxGw, gwMs);
                    if (!lagSnapped && nowMono - lagStartMono >= 5)
                    {
                        Event(string.Format("LAG ongoing for {0:N0} s: gw max {1} ms, {2} lost gw pings", nowMono - lagStartMono, lagMaxGw, lagLoss));
                        Snapshot("lag"); lagSnapped = true;
                    }
                }
                else if (inLag && nowMono - lagLastBadMono >= 10)
                {
                    inLag = false;
                    double dur = (lagLastBadMono - lagStartMono) + 1;
                    if (lagSamples >= 3)
                        Event(string.Format("LAG {0:HH:mm:ss}-{1:HH:mm:ss} ({2:N0} s): {3} bad s, gw max {4} ms, {5} lost gw pings", lagStart, lagLastBad, dur, lagSamples, lagMaxGw, lagLoss));
                }
                if (lagNow) fails.Add("lag");
                failStr = string.Join("|", fails);

                // An outage needs 2 bad seconds in a row and counts from the first. Gateway-only ICMP loss
                // doesn't count (the MikroTik rate-limits ICMP), and lag, high UDP usage and a slow
                // Cloudflare route have their own events. During a router check the outage state stays as it
                // was (the check's own cuts aren't counted; a lone pre-check blip doesn't stitch across it).
                var realFails = fails.Where(f => f != "udp_high" && f != "gw" && f != "lag" && f != "cf_route" && f != "router_check").ToList();
                // CSV rows every second around real failures, lag and router checks, not for the warnings
                if (realFails.Count > 0 || lagNow || checking) fastUntil = mono + 60;
                if (checking) { if (!inOutage) failStreak = 0; }
                else TrackOutage(realFails.Count > 0, failStr, fails.Contains("gw"), loopStart, mono, ifaceName, gw, gwMs, cfMs, gMs, txDelta, rxDelta);

                // ---- csv row ----
                // stamped with the round's start, when the pings went out; the public IP only while it's
                // fresh (refreshed in the last 15 min, 45 min in minimal mode). DNS and TCP hold their
                // background check's latest result. What wasn't measured (minimal mode, not yet) is empty.
                string pubShown = mono - curPubIpAt <= (minimal ? 2700 : 900) ? curPubIp : "";
                bool fast = mono < fastUntil;
                if (fast || mono - lastRow >= 5)
                {
                    Row(string.Join(",", new string[] {
                        loopStart.ToString("HH:mm:ss"), Csv(ifaceName), ethLink, ip == null ? "" : ip.ToString(), gw == null ? "" : gw.ToString(), gwMac, gwArp,
                        gwMs.ToString(), cfMeasured ? cfMs.ToString() : "", gMeasured ? gMs.ToString() : "", Ms(dnsMs), minimal ? "" : Ms(tcpMs),
                        minimal ? "" : Ms(udpMs), map, txDelta.ToString(), rxDelta.ToString(), udpTotal.ToString(), Csv(udpTop), pubShown, failStr,
                        loopStart.ToString("yyyy-MM-dd"), loopStart.ToString("zzz"), ifType, Csv(ssid), Csv(vpn), Csv(via), Csv(prof), minimal ? "1" : "0", cfEdgeMeasured ? cfEdgeMs.ToString() : "" }));
                    lastRow = mono;
                }

                // ---- dashboard ----
                long now = Unix(loopStart);
                lock (hist)
                {
                    // -2 = not measured (minimal mode): the page shows "Off"; NotYet (-3): "–"
                    hist[histPos] = string.Format("[{0},{1},{2},{3},{4},{5},{6},{7},{8}]", now, gwMs, cfMs, gMs, minimal ? -2 : udpMs, dnsMs, minimal ? -2 : tcpMs, J(failStr), minimal ? -2 : cfEdgeMs);
                    histPos = (histPos + 1) % hist.Length;
                    if (histCount < hist.Length) histCount++;
                }
                lock (watchLock) if (gwAlert != "" && nowMono - gwAlertAtMono >= 1800) gwAlert = "";   // alert shows for 30 min
                sampleJson = new Jw()
                    .N("t", now).S("iface", ifaceName).S("link", ethLink).S("ip", ip == null ? "" : ip.ToString())
                    .S("gw", gw == null ? "" : gw.ToString()).S("gwMac", gwMac).N("tx", txDelta).N("rx", rxDelta)
                    .S("udpMap", map).N("udpTotal", udpTotal).S("udpTop", udpTop).S("pubIp", pubShown).S("fail", failStr)
                    .N("outage", inOutage ? Unix(outageStart) : 0).N("lag", inLag ? Unix(lagStart) : 0)
                    .S("gwArp", gwArp).S("gwAlert", gwAlert).S("arpWatch", arpWatch).S("ifType", ifType).S("ssid", ssid)
                    .S("vpn", vpn).S("via", via).B("viaVpn", viaVpn).N("cfRoute", cfBad ? Unix(cfBadStart) : 0).S("cfRouteWho", cfBad ? cfBadWho : "").S("netProfile", prof)
                    .B("minimal", minimal).S("minimalWhy", minimalWhy).B("minimalOn", minimalOn).B("minimalAuto", minimalAuto)
                    .ToString();
            }
            catch (Exception ex)
            {
                Event("netbug error: " + ex.GetType().Name + ": " + ex.Message);
            }

            int sleep = 1000 - (int)((Mono() - mono) * 1000);
            if (sleep > 0) Thread.Sleep(sleep);
        }
    }

    // An outage needs 2 bad seconds in a row (`bad`) and counts from the first; logged with its start, its
    // changes and its end, with a snapshot at the start.
    static void TrackOutage(bool bad, string failStr, bool gwFail, DateTime loopStart, double loopMono, string ifaceName, IPAddress gw,
        long gwMs, long cfMs, long gMs, long txDelta, long rxDelta)
    {
        if (bad && failStreak == 0) { firstBadAt = loopStart; firstBadAtMono = loopMono; }
        failStreak = bad ? failStreak + 1 : 0;
        if (inOutage && failStreak > 0) { outageLastBad = loopStart; outageLastBadMono = loopMono; }
        if (failStreak >= 2)
        {
            if (!inOutage)
            {
                inOutage = true; outageStart = firstBadAt; outageStartMono = firstBadAtMono; outageLastBad = loopStart; outageLastBadMono = loopMono; outageWhat = failStr;
                Event(string.Format("OUTAGE START [{0}] since {11:HH:mm:ss} iface='{1}' gw_ms={2} cf_ms={3} g_ms={4} dns_ms={5} tcp_ms={6} tx/rx pkts last s={7}/{8} gw_mac={9} gw_arp={10}",
                    failStr, ifaceName, gwMs, cfMs, gMs, dnsMs, tcpMs, txDelta, rxDelta, gwMac, gwArp, outageStart));
                if (gwArp == "static" && gwFail)
                    Event(string.Format("  gateway is pinned to {0}: if the hostel replaced its router, the pin is stale (remove it: netsh interface ipv4 delete neighbors \"{1}\" {2})", gwMac, ifaceName, gw));
                Snapshot("outage");
            }
            else if (failStr != outageWhat)
            {
                Event(string.Format("  outage now [{0}] gw_ms={1} cf_ms={2} dns_ms={3} tcp_ms={4} tx/rx={5}/{6}", failStr, gwMs, cfMs, dnsMs, tcpMs, txDelta, rxDelta));
                outageWhat = failStr;
            }
        }
        else if (inOutage && failStreak == 0)
        {
            inOutage = false;
            Event(string.Format("OUTAGE END after {0:N0} s ({1:HH:mm:ss}-{2:HH:mm:ss})", (outageLastBadMono - outageStartMono) + 1, outageStart, outageLastBad));
        }
    }

    // Is the active network another one than before? Another adapter, another gateway IP, another Wi-Fi
    // SSID, or another Windows network profile on the same adapter and gateway IP within 60 s of a Windows
    // network event or wake from sleep (an ARP attack changes none of these, and causes no such event).
    // Losing the network for a while and coming back to the same one is not a new network. A new one gets
    // a new generation (netGen): its gateway MAC is read again and its first one is trusted (see JudgeGateway),
    // the ARP history is cleared and the Cloudflare route check learns its usual time again.
    static void CheckNetwork(NetworkInterface ni, string ifaceName, IPAddress gw, string ssid, double mono, double netEvAt)
    {
        if (ni == null) return;
        string gwS = gw == null ? "" : gw.ToString();
        bool recent = mono - netEvAt < 60;
        if (genIface == null || ifaceName != genIface || gwS != genGw
            || (ssid != "" && genSsid != "" && ssid != genSsid)
            || (netProfile != "" && genProf != "" && netProfile != genProf && recent))
        {
            netGen++;
            genIface = ifaceName; genGw = gwS; genSsid = ""; genProf = "";
            gwMac = ""; gwArp = ""; lastGwMac = ""; lastGwArp = "";
            lock (ringLock) { ring.Clear(); ringCheckedTo = DateTime.Now; }
        }
        if (ssid != "") genSsid = ssid;
        if (netProfile != "") genProf = netProfile;
    }

    // The gateway's ARP entry type and MAC against the trusted MAC of this network generation. The entry type
    // first: a pin makes its MAC the trusted one before the MAC is judged. The first real MAC seen on a new
    // network is trusted; any other one later (same network, so same gateway IP) is GATEWAY MAC CHANGED.
    static void JudgeGateway(IPAddress gw)
    {
        string mac = gwMac, arp = gwArp;
        if (arp != "" && arp != lastGwArp)
        {
            Event(string.Format("gateway ARP entry for {0}: {1} -> {2}{3}", gw, lastGwArp == "" ? "?" : lastGwArp, arp,
                arp == "static" ? " (pinned to " + mac + ", spoofed ARP replies are ignored)" : ""));
            if (arp == "static" && mac.Length == 17 && gw != null) TrustGateway(gw.ToString(), mac);   // the pin is the truth
            lock (pinLock) pinCacheAt = double.MinValue;   // the persistent store may have changed too
            lastGwArp = arp;
        }
        if (mac == "" || mac == lastGwMac) return;
        string gwIp = gw == null ? "" : gw.ToString(), tMac = TrustedFor(gw);
        if (mac.Length == 17 && tMac == "") { TrustGateway(gwIp, mac); tMac = mac; }   // the first one on this network
        if (mac.Length == 17 && mac != tMac)
        {
            SetGwAlert(string.Format("gateway {0} changed MAC {1} -> {2} at {3:HH:mm:ss}", gwIp, tMac, mac, DateTime.Now));
            Event(string.Format("GATEWAY MAC CHANGED, possible ARP spoofing: {0} {1} -> {2} (trusted {3}, ARP entry {4})",
                gwIp, lastGwMac == "" ? "?" : lastGwMac, mac, tMac, arp));
            Snapshot("gw_mac");
            autoKick = true;
        }
        else Event(string.Format("gateway MAC: {0} -> {1}", lastGwMac == "" ? "?" : lastGwMac, mac));
        lastGwMac = mac;
    }

    // Minimal mode (see "minimal mode"): on by the switch, or on a phone tether. A tether that drops out with
    // no other network taking over keeps it on for 60 s, so a blip doesn't restart pktmon and reopen every
    // probe on a shaky link. Returns whether the active interface is a phone tether.
    static bool UpdateMinimal(NetworkInterface ni, string ifaceName, double mono, bool tenS)
    {
        bool teth = IsTether(ni);
        if (teth) { lastTetherAt = mono; lastTetherName = ifaceName; }
        bool tetherHold = !teth && ni == null && minimal && mono - lastTetherAt < 60;
        bool byTether = minimalAuto && (teth || tetherHold);
        bool minNow = minimalOn || byTether;
        minimalWhy = !minNow ? "" : (minimalOn ? "manual switch" : "") + (minimalOn && byTether ? " + " : "") +
            (byTether ? "phone tether, " + (teth ? ifaceName : lastTetherName + " (gone, waiting 60 s)") : "");
        if (minNow != minimal)
        {
            minimal = minNow;
            if (minNow)
            {
                Event("minimal mode on (" + minimalWhy + "): on the internet only a 1.1.1.1 ping every 2 s, DNS every 60 s, the public IP every 30 min and the update check every 15 min; " +
                    "TCP, TLS, UDP/STUN, the regular 8.8.8.8 and 162.159.192.1 pings (8.8.8.8 now only while 1.1.1.1 fails), the Cloudflare route check, the MAC announce, the ARP capture and the automatic router check are off");
                minTick = 0; lastMinCf = 0;
                if (cfBad) Event(string.Format("Cloudflare route check paused by minimal mode (degraded since {0:HH:mm:ss})", cfBadStart));
                CfReset();
                arpWatch = "off (minimal mode)";
                StopRingForMinimal();
            }
            else
            {
                Event("minimal mode off: all checks back on");
                tcpMs = NotYet; udpMs = NotYet; arpWatch = "";
                udpGraceUntil = mono + 10;   // the UDP probe's new socket gets 10 s before a failure counts
                lastMapBy.Clear(); lastUdpMap = "";   // the UDP probe opens a new socket: a new port isn't a NAT change
                nextDns = mono; nextPubIp = mono + 5; nextArpWatch = mono + 300;
            }
        }
        // a capture can still be running: started just before minimal mode went on (at start-up), or a
        // stop sent while pktmon was still starting did nothing. Retried every 10 s.
        else if (minimal && tenS && ringProc != null) StopRingForMinimal();
        return teth;
    }

    // a probe reading for the CSV: empty when not measured yet
    static string Ms(int v) { return v == NotYet ? "" : v.ToString(); }

    // A JSON object built field by field (the page reads these by name)
    class Jw
    {
        readonly StringBuilder sb = new StringBuilder("{");
        Jw Key(string k) { if (sb.Length > 1) sb.Append(','); sb.Append('"').Append(k).Append("\":"); return this; }
        public Jw S(string k, string v) { Key(k).sb.Append(J(v)); return this; }
        public Jw N(string k, long v) { Key(k).sb.Append(v); return this; }
        public Jw B(string k, bool v) { Key(k).sb.Append(v ? "true" : "false"); return this; }
        public Jw R(string k, string rawJson) { Key(k).sb.Append(rawJson); return this; }   // already JSON
        public override string ToString() { return sb.ToString() + "}"; }
    }

    // True once `next` has passed, then moves it on by `secs` (after a long gap, to `secs` from now, so
    // missed rounds don't all run at once).
    static bool Due(ref double next, double secs, double mono)
    {
        if (mono < next) return false;
        next += secs;
        if (next <= mono) next = mono + secs;
        return true;
    }

    // A round normally starts every second. More than this between two (on the monotonic clock, which
    // counts through sleep) means the laptop slept or netbug was suspended: nothing was measured, so it
    // isn't an outage or lag.
    const int LoopGapSecs = 30;
    static void LoopGap(DateTime from, double gapSecs)
    {
        if (inOutage)
        {
            inOutage = false;
            Event(string.Format("OUTAGE END after {0:N0} s ({1:HH:mm:ss}-{2:HH:mm:ss}, the last sample before the gap)",
                (outageLastBadMono - outageStartMono) + 1, outageStart, outageLastBad));
        }
        inLag = false; failStreak = 0; lastTx = -1; ifDirty = true; MarkNetEvent();
        Event(string.Format("no samples for {0:N0} s ({1} to {2}): the laptop was asleep or netbug was paused",
            gapSecs, Stamp(from), Stamp(DateTime.Now)));
    }

    // The active interface: the non-VPN adapter with a default gateway that Windows routes 1.1.1.1
    // through, else a wired one with a gateway, else any up one with a gateway. VPN adapters are never
    // picked (the gateway, ARP pin and link are the physical network's); the ones that are up are
    // returned in `vpn` ("name (description)", "; "-separated). `via` is the adapter Windows routes 1.1.1.1
    // through ("" = no route, "#<index>" = an adapter not listed), `viaVpn` whether it's a VPN adapter.
    // The link state reported is that of the wired adapter last used (by adapter ID, so a pulled cable
    // shows "down"), or "absent" when there is none.
    static NetworkInterface PickInterface(out IPAddress ip, out IPAddress gw, out string name, out string ethLink, out string vpn,
        out string via, out bool viaVpn)
    {
        ip = null; gw = null; name = ""; ethLink = "absent"; via = ""; viaVpn = false;
        uint routeIdx;
        bool routed = GetBestInterface(BitConverter.ToUInt32(CfIp.GetAddressBytes(), 0), out routeIdx) == 0;
        if (routed) via = "#" + routeIdx;
        var vpns = new List<string>();
        NetworkInterface best = null; int bestScore = -1;
        foreach (var n in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (n.Id == wiredId) ethLink = n.OperationalStatus == OperationalStatus.Up ? "up" : "down";
            if (n.OperationalStatus != OperationalStatus.Up) continue;
            if (n.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
            bool isRoute = false;
            if (routed)
                try { var p4 = n.GetIPProperties().GetIPv4Properties(); isRoute = p4 != null && p4.Index == routeIdx; }
                catch { }   // adapters without IPv4 throw
            if (isRoute) via = n.Name;
            if (IsVpn(n))
            {
                vpns.Add(n.Name == n.Description ? n.Name : n.Name + " (" + n.Description + ")");
                if (isRoute) viaVpn = true;
                continue;
            }
            if (n.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;   // Windows' own IPv6 tunnels
            var props = n.GetIPProperties();
            var g = props.GatewayAddresses.Select(a => a.Address)
                .FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork && !a.Equals(IPAddress.Any));
            if (g == null) continue;
            int score = isRoute ? 3 : IsEthernet(n.NetworkInterfaceType) ? 2 : 1;
            if (score > bestScore)
            {
                bestScore = score; best = n; gw = g;
                ip = props.UnicastAddresses.Select(a => a.Address).FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork);
                name = n.Name;
            }
        }
        if (best != null && IsEthernet(best.NetworkInterfaceType) && best.Id != wiredId) { wiredId = best.Id; ethLink = "up"; }
        vpn = string.Join("; ", vpns);
        return best;
    }

    static bool IsEthernet(NetworkInterfaceType t)
    {
        return t == NetworkInterfaceType.Ethernet || t == NetworkInterfaceType.GigabitEthernet
            || t == NetworkInterfaceType.FastEthernetT || t == NetworkInterfaceType.FastEthernetFx;
    }

    // A VPN or tunnel adapter: PPP, tunnel, "proprietary virtual" (type 53: WARP, Tailscale, ExpressVPN,
    // WireGuard's wintun) or a known VPN name. Windows' own IPv6 transition tunnels (Teredo, 6to4, ISATAP,
    // IP-HTTPS) and host-only/virtual-machine adapters are not VPNs.
    static readonly string[] VpnWords = { "vpn", "warp", "tailscale", "wireguard", "wintun", "openvpn", "tap-windows",
        "zerotier", "anyconnect", "globalprotect", "fortinet", "nordlynx", "proton" };
    static readonly string[] NotVpnWords = { "teredo", "6to4", "isatap", "ip-https", "iphttps" };
    static bool IsVpn(NetworkInterface n)
    {
        string d = (n.Name + " " + n.Description).ToLowerInvariant();
        if (NotVpnWords.Any(w => d.Contains(w))) return false;
        var t = n.NetworkInterfaceType;
        if (t == NetworkInterfaceType.Ppp || t == NetworkInterfaceType.Tunnel || (int)t == 53) return true;
        return VpnWords.Any(w => d.Contains(w));
    }

    static string IfType(NetworkInterface n)
    {
        if (IsEthernet(n.NetworkInterfaceType)) return "ethernet";
        switch (n.NetworkInterfaceType)
        {
            case NetworkInterfaceType.Wireless80211: return "wifi";
            case NetworkInterfaceType.Wwanpp: case NetworkInterfaceType.Wwanpp2: return "mobile";
            default: return n.NetworkInterfaceType.ToString().ToLowerInvariant();
        }
    }

    // The Wi-Fi network (SSID) the adapter is connected to, from the WLAN API (matched by adapter GUID, so
    // it doesn't depend on the Windows language; no process started), or "" (not connected, no WLAN service,
    // or Windows hides it: since Windows 11 24H2 SSIDs need location access; see NetProfile for the fallback).
    static string Ssid(NetworkInterface ni)
    {
        Guid want;
        try { want = new Guid(ni.Id); } catch { return ""; }
        IntPtr h = IntPtr.Zero, list = IntPtr.Zero;
        try
        {
            int ver;
            if (WlanOpenHandle(2, IntPtr.Zero, out ver, out h) != 0) return "";
            if (WlanEnumInterfaces(h, IntPtr.Zero, out list) != 0) return "";
            int n = Marshal.ReadInt32(list);
            for (int i = 0; i < n; i++)
            {
                // WLAN_INTERFACE_INFO_LIST: count, index, then WLAN_INTERFACE_INFO (GUID, WCHAR[256], state) x n
                var g = (Guid)Marshal.PtrToStructure(list + 8 + i * 532, typeof(Guid));
                if (g != want) continue;
                int size; IntPtr data;
                if (WlanQueryInterface(h, ref g, 7, IntPtr.Zero, out size, out data, IntPtr.Zero) != 0) return "";   // 7 = current connection
                try
                {
                    // WLAN_CONNECTION_ATTRIBUTES: state (1 = connected), mode, profile WCHAR[256], then DOT11_SSID (length, bytes[32])
                    if (Marshal.ReadInt32(data) != 1) return "";
                    int len = Math.Min(32, Marshal.ReadInt32(data, 520));
                    var b = new byte[len];
                    Marshal.Copy(data + 524, b, 0, len);
                    return Encoding.UTF8.GetString(b);
                }
                finally { WlanFreeMemory(data); }
            }
            return "";
        }
        catch { return ""; }   // no wlanapi.dll (no WLAN support)
        finally
        {
            if (list != IntPtr.Zero) WlanFreeMemory(list);
            if (h != IntPtr.Zero) WlanCloseHandle(h, IntPtr.Zero);
        }
    }

    // The Windows network profile name of the adapter with this IPv4 interface index (MSFT_NetConnectionProfile,
    // what Get-NetConnectionProfile shows), or "" (none, or WMI failed). Windows names a Wi-Fi network after
    // its SSID when it first joins it, but the user can rename it, a second network with the same name gets
    // " 2", and a wired network can carry a Wi-Fi network's name when both sit behind the same router.
    static string NetProfile(int ifIndex)
    {
        try
        {
            var opts = new EnumerationOptions { Timeout = TimeSpan.FromSeconds(5), ReturnImmediately = true, Rewindable = false };
            using (var s = new ManagementObjectSearcher(@"root\StandardCimv2",
                "SELECT Name FROM MSFT_NetConnectionProfile WHERE InterfaceIndex = " + ifIndex, opts))
            using (var res = s.Get())
                foreach (ManagementBaseObject o in res)
                    using (o)
                    {
                        var n = o["Name"] as string;
                        if (!string.IsNullOrEmpty(n)) return n;
                    }
        }
        catch { }
        return "";
    }

    static async Task<long> PingAsync(Ping p, IPAddress target, int timeout = 800)
    {
        try
        {
            var r = await p.SendPingAsync(target, timeout);
            return r.Status == IPStatus.Success ? r.RoundtripTime : -1;
        }
        catch { return -1; }
    }

    // DNS check: the gateway first (most routers and phones answer DNS), then the adapter's own DNS servers,
    // so a network whose router doesn't do DNS isn't a permanent outage. The server that answered last is
    // asked first next time. Returns the answering server's time, -1 when none answers (at most 3 asked).
    static IPAddress dnsLastGood;   // dnsTask only (one at a time)
    static int DnsProbe(IPAddress gw, IPAddress[] others)
    {
        var order = new List<IPAddress>();
        var all = new[] { gw }.Concat(others).ToList();
        if (dnsLastGood != null && all.Contains(dnsLastGood)) order.Add(dnsLastGood);
        foreach (var s in all) if (!order.Contains(s) && order.Count < 3) order.Add(s);
        foreach (var s in order)
        {
            int ms = DnsQuery(s);
            if (ms >= 0) { dnsLastGood = s; return ms; }
        }
        return -1;
    }

    // the adapter's IPv4 DNS servers other than the gateway (at most 2)
    static IPAddress[] DnsServers(NetworkInterface ni, IPAddress gw)
    {
        if (ni == null) return new IPAddress[0];
        try
        {
            return ni.GetIPProperties().DnsAddresses
                .Where(a => a.AddressFamily == AddressFamily.InterNetwork && !a.Equals(gw) && !IPAddress.IsLoopback(a))
                .Distinct().Take(2).ToArray();
        }
        catch { return new IPAddress[0]; }
    }

    // Raw A query for a random name; any response (NXDOMAIN included) means the resolver is alive.
    static int DnsQuery(IPAddress server)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            using (var udp = new UdpClient())
            {
                udp.Client.ReceiveTimeout = 1500;
                var q = new List<byte> { (byte)RandInt(256), (byte)RandInt(256), 0x01, 0x00, 0, 1, 0, 0, 0, 0, 0, 0 };
                foreach (var label in new[] { "nb" + RandInt(100000000), "example", "com" })
                {
                    q.Add((byte)label.Length);
                    q.AddRange(Encoding.ASCII.GetBytes(label));
                }
                q.AddRange(new byte[] { 0, 0, 1, 0, 1 });
                udp.Send(q.ToArray(), q.Count, new IPEndPoint(server, 53));
                var from = new IPEndPoint(IPAddress.Any, 0);
                udp.Receive(ref from);
                return (int)sw.ElapsedMilliseconds;
            }
        }
        catch { return -1; }
    }

    // TCP connect to TcpProbeHost:443, and to 1.1.1.1:443 when that fails, so one site being down isn't an
    // outage: -1 only when both fail. Runs in the background (see Run), so a slow lookup or connect never
    // holds up a round. The address is looked up at most every 10 min (a failed lookup is retried after 10 s
    // and keeps the last address), so a DNS outage doesn't also show up as a TCP failure.
    static int TcpProbe()
    {
        double now = Mono();
        if (now - tcpProbeLookedUp >= (tcpProbeIp == null ? 10 : 600))
        {
            tcpProbeLookedUp = now;
            try { tcpProbeIp = Dns.GetHostAddresses(TcpProbeHost).First(a => a.AddressFamily == AddressFamily.InterNetwork); }
            catch { }
        }
        int ms = tcpProbeIp == null ? -1 : TcpConnect(tcpProbeIp);
        return ms >= 0 ? ms : TcpConnect(CfIp);
    }

    // Cloudflare route check, once per round. Over the last 30 rounds (~30 s), with 8.8.8.8 answering in at
    // least 27 of them: 1.1.1.1 or 162.159.192.1 (Cloudflare's anycast edge prefix) lost 20% or more of the
    // pings sent while Google answered, or its median is at least twice its usual time and 5 ms more (usual =
    // the 10th percentile of its answers over the last 30 min, refreshed every minute, learned again on every
    // new network: see CfReset) -> CLOUDFLARE ROUTE DEGRADED. Back to normal after 60 s without that.
    // The usual times stay frozen during a degradation, so a long one isn't learned as the new usual and
    // cleared by itself; after 2 h degraded they learn again (CfRelearnAfter), so a route that is now slower
    // for good becomes the usual within about 30 min more and the alert ends.
    // Returns whether the route counts as degraded now (the round's "cf_route" fail; not an outage).
    const int CfRelearnAfter = 7200;
    static bool CfRoute(long cfMs, long cfEdgeMs, long gMs, double mono)
    {
        bool learn = !cfBad || mono - cfBadStartMono >= CfRelearnAfter;
        gWin[cfWinPos] = (int)gMs;
        cfTargets[0].Add(cfWinPos, (int)cfMs, learn, mono);
        cfTargets[1].Add(cfWinPos, (int)cfEdgeMs, learn, mono);
        cfWinPos = (cfWinPos + 1) % gWin.Length;
        if (cfWinCount < gWin.Length) cfWinCount++;
        if (cfWinCount < gWin.Length) return cfBad;

        int gOk = 0;
        var gAns = new List<int>();
        for (int i = 0; i < gWin.Length; i++)
            if (gWin[i] >= 0) { gOk++; gAns.Add(gWin[i]); }

        var badList = new List<CfTarget>();
        var badMeds = new List<int>();
        var badLosses = new List<int>();
        if (gOk >= 27)
        {
            foreach (var t in cfTargets)
            {
                int lost = 0;
                var ok = new List<int>();
                for (int i = 0; i < gWin.Length; i++)
                {
                    if (gWin[i] < 0) continue;
                    if (t.Win[i] < 0) lost++; else ok.Add(t.Win[i]);
                }
                int loss = lost * 100 / gOk;
                int med = Median(ok);
                if (loss >= 20 || (t.Base >= 0 && med >= 0 && med >= 2 * t.Base && med >= t.Base + 5))
                {
                    badList.Add(t); badMeds.Add(med); badLosses.Add(loss);
                }
            }
        }

        if (badList.Count > 0)
        {
            cfBadLast = DateTime.Now; cfBadLastMono = mono; cfGoodSince = double.MinValue;
            if (!cfBad)
            {
                cfBad = true; cfBadStart = DateTime.Now; cfBadStartMono = mono;
                foreach (var t in cfTargets) { t.BadHit = false; t.WorstMed = -1; t.WorstLoss = 0; }
                var parts = new List<string>();
                for (int i = 0; i < badList.Count; i++)
                {
                    var t = badList[i];
                    t.BadHit = true; t.WorstMed = badMeds[i]; t.WorstLoss = badLosses[i];
                    parts.Add(string.Format("{0} median {1} ms (usual {2}), {3}% lost",
                        t.Name, badMeds[i] < 0 ? "-" : badMeds[i].ToString(),
                        t.Base < 0 ? "-" : t.Base + " ms", badLosses[i]));
                }
                cfBadWho = string.Join(" and ", badList.Select(t => t.Name));
                Event(string.Format("CLOUDFLARE ROUTE DEGRADED: {0} over the last 30 s, while 8.8.8.8 answers ({1} ms): Discord and other Cloudflare-hosted services suffer",
                    string.Join("; ", parts), Median(gAns)));
            }
            else
            {
                for (int i = 0; i < badList.Count; i++)
                {
                    var t = badList[i];
                    t.BadHit = true;
                    t.WorstMed = Math.Max(t.WorstMed, badMeds[i]);
                    t.WorstLoss = Math.Max(t.WorstLoss, badLosses[i]);
                }
                cfBadWho = string.Join(" and ", cfTargets.Where(t => t.BadHit).Select(t => t.Name));
            }
        }
        else if (cfBad)
        {
            if (cfGoodSince == double.MinValue) cfGoodSince = mono;
            if (mono - cfGoodSince >= 60)
            {
                cfBad = false; cfBadWho = "";
                var parts = cfTargets.Where(t => t.BadHit).Select(t => string.Format("{0} worst 30 s median {1} ms (usual {2}), worst loss {3}%",
                    t.Name, t.WorstMed < 0 ? "-" : t.WorstMed.ToString(),
                    t.Base < 0 ? "-" : t.Base + " ms", t.WorstLoss));
                Event(string.Format("Cloudflare route back to normal: degraded {0:HH:mm:ss}-{1:HH:mm:ss} ({2:N0} s), {3}",
                    cfBadStart, cfBadLast, (cfBadLastMono - cfBadStartMono) + 1, string.Join("; ", parts)));
            }
        }
        return cfBad;
    }

    // Forgets the Cloudflare route check's window, usual times and a running degradation (a new network, or
    // minimal mode starting, which stops feeding it). It learns again over the next minutes.
    static void CfReset()
    {
        cfBad = false; cfBadWho = ""; cfWinCount = 0; cfWinPos = 0;
        foreach (var t in cfTargets) t.Reset();
        cfGoodSince = double.MinValue;
    }

    static int Median(List<int> v)
    {
        if (v.Count == 0) return -1;
        v.Sort();
        return v[v.Count / 2];
    }

    static int TcpConnect(IPAddress ip)
    {
        try
        {
            var sw = Stopwatch.StartNew();
            using (var c = new TcpClient())
            {
                var conn = c.ConnectAsync(ip, 443);
                if (!conn.Wait(2000)) { conn.ContinueWith(_ => { }, TaskContinuationOptions.OnlyOnFaulted); return -1; }
                return (int)sw.ElapsedMilliseconds;
            }
        }
        catch { return -1; }
    }

    // Keeps one long-lived TLS connection open and sends a HEAD request on it every 15 s,
    // like Discord, chat and game sessions do. Logs how and when the connection dies: a clean
    // server close (FIN), a reset (RST, often a middlebox killing the flow) or a silent stall.
    // Minimal mode closes it (not logged) and opens none until it ends.
    static void PersistentTcpLoop()
    {
        const string host = "www.google.com";
        byte[] req = Encoding.ASCII.GetBytes("HEAD / HTTP/1.1\r\nHost: " + host + "\r\nConnection: keep-alive\r\n\r\n");
        while (true)
        {
            if (minimal) { Thread.Sleep(1000); continue; }   // no connection in minimal mode
            double openedMono = Mono();
            int requests = 0;
            string reason = null;   // stays null when minimal mode closed the connection
            try
            {
                using (var tcp = new TcpClient())
                {
                    tcp.ReceiveTimeout = 5000; tcp.SendTimeout = 5000;
                    var conn = tcp.ConnectAsync(host, 443);
                    if (!conn.Wait(5000)) { conn.ContinueWith(_ => { }, TaskContinuationOptions.OnlyOnFaulted); throw new TimeoutException("connect timed out"); }
                    using (var ssl = new System.Net.Security.SslStream(tcp.GetStream()))
                    {
                        ssl.ReadTimeout = 5000; ssl.WriteTimeout = 5000;
                        ssl.AuthenticateAsClient(host);
                        var buf = new byte[4096];
                        while (true)
                        {
                            var sw = Stopwatch.StartNew();
                            ssl.Write(req);
                            var head = new StringBuilder();
                            while (head.ToString().IndexOf("\r\n\r\n", StringComparison.Ordinal) < 0)
                            {
                                int n = ssl.Read(buf, 0, buf.Length);
                                if (n == 0) throw new EndOfStreamException("server closed (FIN)");
                                head.Append(Encoding.ASCII.GetString(buf, 0, n));
                                if (head.Length > 16384) throw new IOException("response headers too large");
                            }
                            requests++;
                            if (sw.ElapsedMilliseconds > 1500)
                                Event(string.Format("persistent TCP: slow reply {0} ms on a {1:N0} s old connection", sw.ElapsedMilliseconds, Mono() - openedMono));
                            if (head.ToString().IndexOf("Connection: close", StringComparison.OrdinalIgnoreCase) >= 0)
                                throw new EndOfStreamException("server asked to close");
                            for (int i = 0; i < 15 && !minimal; i++) Thread.Sleep(1000);
                            if (minimal) break;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                var se = (ex.InnerException as SocketException) ?? (ex as SocketException);
                if (se != null) reason = se.SocketErrorCode == SocketError.ConnectionReset ? "RESET (RST)" :
                                         se.SocketErrorCode == SocketError.TimedOut ? "TIMEOUT (no reply 5 s)" : "socket " + se.SocketErrorCode;
                else if (ex is IOException && ex.Message.IndexOf("timed out", StringComparison.OrdinalIgnoreCase) >= 0) reason = "TIMEOUT (no reply 5 s)";
                else reason = ex.GetType().Name + ": " + ex.Message;
            }
            if (reason == null) continue;   // closed for minimal mode, not a failure
            double life = Mono() - openedMono;
            // Repeated reconnect failures (e.g. every 5 s while the cable is out) collapse into one
            // line. Google closes old keep-alive connections itself, so a clean server close after
            // 200+ s is expected and not logged; everything else is.
            if (requests == 0 && reason == lastTcpReason) tcpRepeats++;
            else
            {
                if (tcpRepeats > 0) Event(string.Format("persistent TCP: previous failure repeated {0} more times", tcpRepeats));
                tcpRepeats = 0;
                // reason is e.g. "EndOfStreamException: server asked to close" or "...: server closed (FIN)"
                bool serverClose = reason.IndexOf(": server ", StringComparison.Ordinal) >= 0;
                if (!(serverClose && life > 200))
                    Event(string.Format("persistent TCP died after {0:N0} s, {1} requests: {2}", life, requests, reason));
            }
            lastTcpReason = reason;
            Thread.Sleep(5000);
        }
    }

    static string Arp(IPAddress target, IPAddress src)
    {
        var mac = new byte[6]; int len = 6;
        int r = SendARP(BitConverter.ToInt32(target.GetAddressBytes(), 0), BitConverter.ToInt32(src.GetAddressBytes(), 0), mac, ref len);
        return r == 0 ? BitConverter.ToString(mac, 0, len) : "arp_fail";
    }

    // Type of the gateway's entry in the IPv4 ARP table of the active interface: "static" (pinned
    // with netsh, ignores ARP replies), "dynamic" (learned, can be poisoned), "invalid", "other" or "".
    static string ArpEntryType(IPAddress gw, NetworkInterface ni)
    {
        int ifIndex;
        try { ifIndex = ni.GetIPProperties().GetIPv4Properties().Index; } catch { return ""; }
        int target = BitConverter.ToInt32(gw.GetAddressBytes(), 0);
        IntPtr buf = ReadTable((IntPtr b, ref int s) => GetIpNetTable(b, ref s, false));
        if (buf == IntPtr.Zero) return "";
        try
        {
            int n = Marshal.ReadInt32(buf);
            for (int i = 0; i < n; i++)
            {
                int row = 4 + i * 24;   // MIB_IPNETROW: index, physAddrLen, physAddr[8], addr, type
                if (Marshal.ReadInt32(buf, row) != ifIndex || Marshal.ReadInt32(buf, row + 16) != target) continue;
                switch (Marshal.ReadInt32(buf, row + 20))
                {
                    case 4: return "static";
                    case 3: return "dynamic";
                    case 2: return "invalid";
                    default: return "other";
                }
            }
            return "";
        }
        finally { Marshal.FreeHGlobal(buf); }
    }

    delegate int TableCall(IntPtr buf, ref int size);

    // Reads an IP Helper table (size query, then the read): a table that grew in between
    // (ERROR_INSUFFICIENT_BUFFER, 122) is read again, up to 3 times. Returns the buffer (the caller frees it
    // with Marshal.FreeHGlobal), or IntPtr.Zero.
    static IntPtr ReadTable(TableCall call)
    {
        int size = 0;
        call(IntPtr.Zero, ref size);
        for (int i = 0; i < 3 && size > 0; i++)
        {
            IntPtr buf = Marshal.AllocHGlobal(size);
            int r = call(buf, ref size);
            if (r == 0) return buf;
            Marshal.FreeHGlobal(buf);
            if (r != 122) break;
        }
        return IntPtr.Zero;
    }

    static void SetGwAlert(string text) { lock (watchLock) { gwAlertAtMono = Mono(); gwAlert = text; } }

    // ---------------------------------------------------------------- ARP watch
    //
    // The ring: an ARP-only pktmon capture (all NICs) runs all the time in real-time mode: one pktmon
    // process prints each frame, RingLoop reads its output line by line and keeps the ARP frames of the
    // last 15 min in memory (trimmed in batches, so up to 30 s more). No capture files, no gap. Every 5 min
    // the frames not judged yet are checked; the router check reads its 10 s from the ring too. pktmon runs one capture at a time, so a snapshot
    // (its own capture of ARP + gateway + 1.1.1.1 traffic while its probes run) pauses the ring under
    // pktmonLock and resumes it afterwards. A pause stops pktmon and waits for the rest of its output, so a
    // snapshot judges and saves the ARP from right up to the moment it started (<snapshot>.ring.txt), and
    // the router check pauses the ring for a moment to get its last seconds (pktmon may hold back a few
    // lines of output while it runs). If something else stops pktmon, RingLoop starts it again after 1 s.
    // Minimal mode stops pktmon and starts none (no ARP watch) until it ends.
    // A claim of the gateway IP by any MAC other than the trusted gateway MAC, or of this laptop's IP by
    // any MAC other than this laptop's, is ARP SPOOFING DETECTED. The second kind is aimed at the router
    // (it then sends this laptop's traffic to that MAC); the pin can't stop it, the MAC announce makes it
    // short. A fake claim sent only to the router is unicast and never reaches this laptop, so a clean
    // capture doesn't rule it out.

    static readonly object pktmonLock = new object(), ringLock = new object();
    static readonly List<ArpFrame> ring = new List<ArpFrame>();
    static readonly ManualResetEvent ringIdle = new ManualResetEvent(true);   // set while no ring capture is being read
    static volatile bool ringPaused;
    static volatile Process ringProc;   // the running real-time pktmon
    static DateTime ringCheckedTo = DateTime.MinValue;   // frames up to here were already judged
    static volatile int announceSeen = -1;   // this laptop's own ARP requests in the last judged frames
    static DateTime announceSeenAt = DateTime.MinValue, announceSeenFrom = DateTime.MinValue;   // the period they cover

    struct ArpFrame { public DateTime T; public string Line; }

    class Claim
    {
        public string Mac, First, Last; public int N;
        public override string ToString() { return string.Format("{0} x{1} ({2}-{3})", Mac, N, First, Last); }
    }

    static void RingLoop()
    {
        int fastFails = 0;
        while (true)
        {
            try
            {
                while (ringPaused || minimal) Thread.Sleep(500);   // minimal mode: no capture (see "minimal mode")
                Process p;
                double startedAt;
                lock (pktmonLock)
                {
                    if (ringPaused || minimal) continue;
                    Run("pktmon.exe", "stop"); Run("pktmon.exe", "filter remove"); Run("pktmon.exe", "filter add arp -d ARP");
                    p = Process.Start(new ProcessStartInfo("pktmon.exe", "start --capture --comp nics --pkt-size 64 -m real-time")
                        { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true });
                    ringProc = p;
                    ringIdle.Reset();
                    startedAt = Mono();
                }
                int exitCode = 0;
                using (p)
                {
                    try { p.PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }
                    RingRead(p.StandardOutput);   // until pktmon stops (a pause, or anything else stopping it)
                    if (p.WaitForExit(5000)) exitCode = p.ExitCode;
                    else { try { p.Kill(); p.WaitForExit(2000); } catch { } exitCode = -1; }
                }
                ringProc = null;
                ringIdle.Set();
                double ran = Mono() - startedAt;
                if (ran >= 10) fastFails = 0;
                if (!ringPaused && !minimal)
                {
                    if (ran < 5)
                    {
                        fastFails++;
                        int wait = Math.Min(60, 5 * (1 << Math.Min(4, fastFails - 1)));
                        if (fastFails == 1 || fastFails % 5 == 0)
                            Event(string.Format("ARP capture stopped after {0:0.0} s (exit {1}): retrying in {2} s", ran, exitCode, wait));
                        Thread.Sleep(wait * 1000);
                    }
                    else Thread.Sleep(1000);
                }
            }
            catch (Exception ex) { ringProc = null; ringIdle.Set(); Event("ARP capture error: " + ex.Message); Thread.Sleep(30000); }
        }
    }

    // Adds the ARP frames pktmon prints in real-time mode to the ring. A header line
    // ("06:30:52.825683100 PktGroupId ..., Direction Tx , ...") gives the time (today's date; just after
    // midnight, a time later than now is yesterday's) of the frame line (tab-indented) after it. pktmon logs
    // each frame at two driver components, microseconds apart: an equal frame line within 5 ms is the
    // same frame.
    static void RingRead(StreamReader output)
    {
        DateTime t = DateTime.MinValue, prevT = DateTime.MinValue;
        string prev = "";
        for (string line; (line = output.ReadLine()) != null; )
        {
            if (line.StartsWith("\t"))
            {
                if (t == DateTime.MinValue || line.IndexOf("ARP", StringComparison.Ordinal) < 0) continue;
                if (line == prev && (t - prevT).TotalMilliseconds < 5) continue;
                prev = line; prevT = t;
                var f = new ArpFrame { T = t, Line = line.Trim() };
                lock (ringLock)
                {
                    ring.Add(f);
                    // trimmed in batches (frames older than 15 min, beyond 50000) once the oldest is 30 s past
                    // the cut or 1000 frames over, not on every frame: each trim moves the whole list
                    var cut = DateTime.Now.AddMinutes(-15);
                    if (ring[0].T < cut.AddSeconds(-30) || ring.Count > 51000)
                    {
                        int old = 0;
                        while (old < ring.Count && (ring[old].T < cut || ring.Count - old > 50000)) old++;
                        if (old > 0) ring.RemoveRange(0, old);
                    }
                }
            }
            else
            {
                TimeSpan ts;
                if (line.Length >= 18 && line[2] == ':' && line[5] == ':' && TimeSpan.TryParseExact(line.Substring(0, 16), @"hh\:mm\:ss\.fffffff",
                        System.Globalization.CultureInfo.InvariantCulture, out ts))
                {
                    var now = DateTime.Now;
                    t = now.Date + ts;
                    if (t > now.AddMinutes(1)) t = t.AddDays(-1);
                }
            }
        }
    }

    // Stops the ring capture and waits until all its frames are read. The caller holds pktmonLock and
    // calls RingResume when done with pktmon.
    static void RingPause()
    {
        ringPaused = true;
        Run("pktmon.exe", "stop");
        if (!ringIdle.WaitOne(30000)) { var p = ringProc; try { if (p != null) p.Kill(); } catch { } ringIdle.WaitOne(5000); }
    }
    static void RingResume() { ringPaused = false; }

    // Minimal mode: stops the ring capture in the background (RingLoop starts none while minimal). A pktmon
    // that is still running 10 s after "pktmon stop" is killed. One at a time.
    static int ringStopping;
    static void StopRingForMinimal()
    {
        if (Interlocked.Exchange(ref ringStopping, 1) == 1) return;
        Task.Run(() =>
        {
            try
            {
                lock (pktmonLock)
                {
                    if (!minimal || ringProc == null) return;
                    Run("pktmon.exe", "stop");
                    if (!ringIdle.WaitOne(10000)) { var p = ringProc; try { if (p != null) p.Kill(); } catch { } }
                }
            }
            finally { ringStopping = 0; }
        });
    }

    // The ring frames newer than ringCheckedTo and from the last 15 min (and marks them judged).
    static List<ArpFrame> RingTake()
    {
        lock (ringLock)
        {
            var since = ringCheckedTo > DateTime.Now.AddMinutes(-15) ? ringCheckedTo : DateTime.Now.AddMinutes(-15);
            var frames = ring.Where(f => f.T > since).ToList();
            if (frames.Count > 0) ringCheckedTo = frames[frames.Count - 1].T;
            return frames;
        }
    }

    // The ring frames from the last 15 min. The ring is trimmed only when new frames arrive, so with no ARP
    // coming in (minimal mode, a quiet network) older ones stay in it: every reader goes through here.
    static List<ArpFrame> RingRecent()
    {
        var cut = DateTime.Now.AddMinutes(-15);
        lock (ringLock) return ring.Where(f => f.T >= cut).ToList();
    }

    // Runs a console tool and returns its output. A tool that hangs is killed after 30 s, so the ring
    // capture and the router check never get stuck behind it.
    static string Run(string exe, string args)
    {
        var psi = new ProcessStartInfo(exe, args) { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true };
        using (var p = Process.Start(psi))
        {
            var output = p.StandardOutput.ReadToEndAsync();
            if (!p.WaitForExit(30000)) { try { p.Kill(); } catch { } }
            return output.Wait(5000) ? output.Result : "";
        }
    }

    // Other devices reach the dashboard (and the signed diagnostics on the same port) through the
    // inbound rule netbug adds for TCP 8787. Delete-then-add keeps it a single rule; both netsh calls
    // are locale-independent and cheap, and run once per start.
    static void EnsureFirewallRule()
    {
        try
        {
            Run("netsh.exe", "advfirewall firewall delete rule name=\"netbug\"");
            Run("netsh.exe", "advfirewall firewall add rule name=\"netbug\" dir=in action=allow protocol=TCP localport=" + DashPort + " profile=any");
        }
        catch { }
    }

    const string MacRe = "((?:[0-9A-Fa-f]{2}-){5}[0-9A-Fa-f]{2})";

    // Same rules as arpwatch.ps1 (used by snapshot.ps1): a MAC claims an IP with an ARP reply
    // "<ip> is-at <mac>" or by sending an ARP request from that IP. Returns the frames that mention the
    // gateway or this laptop's IP.
    static readonly object rulesLock = new object();
    static string rulesKey = "";
    static Regex[][] rulesCache;

    static List<ArpFrame> Analyze(List<ArpFrame> frames, IPAddress gw, IPAddress me, List<Claim> gwClaims, List<Claim> meClaims)
    {
        var mentioned = new List<ArpFrame>();
        Regex[][] rules;
        lock (rulesLock)   // built once per gateway + laptop IP pair
        {
            string key = gw + " " + me;
            if (key != rulesKey)
            {
                rulesCache = new[] { gw, me }.Select(ip => Regex.Escape(ip.ToString())).Select(ip => new[] {
                    new Regex("Reply " + ip + " is-at " + MacRe), new Regex("^" + MacRe + " > .*Request who-has \\S+ (?:\\(\\S+\\) )?tell " + ip + ","),
                    new Regex("(?<![\\d.])" + ip + "(?![\\d.])") }).ToArray();
                rulesKey = key;
            }
            rules = rulesCache;
        }
        var lists = new[] { gwClaims, meClaims };
        foreach (var f in frames)
        {
            bool hit = false;
            for (int i = 0; i < 2; i++)
            {
                var m = rules[i][0].Match(f.Line);
                if (!m.Success) m = rules[i][1].Match(f.Line);
                if (m.Success)
                {
                    string mac = m.Groups[1].Value.ToUpperInvariant(), at = f.T.ToString("HH:mm:ss");
                    var c = lists[i].FirstOrDefault(x => x.Mac == mac);
                    if (c == null) lists[i].Add(c = new Claim { Mac = mac, First = at });
                    c.N++; c.Last = at;
                }
                if (rules[i][2].IsMatch(f.Line)) hit = true;
            }
            if (hit) mentioned.Add(f);
        }
        return mentioned;
    }

    static string OwnMac(NetworkInterface ni)
    {
        try { var b = ni.GetPhysicalAddress().GetAddressBytes(); return b.Length == 6 ? BitConverter.ToString(b) : ""; }
        catch { return ""; }
    }

    // Judges ring frames: logs every foreign claim. expectMac "" = no trusted gateway MAC yet (the gateway
    // claims are then not judged). Returns true when spoofing was seen. Callers hold reportLock so overlapping
    // checks never overwrite newer alerts or scramble announceSeenFrom.
    static bool ReportClaims(List<ArpFrame> frames, IPAddress gw, IPAddress me, string own, string expectMac, string where)
    {
        var g = new List<Claim>(); var m = new List<Claim>();
        Analyze(frames, gw, me, g, m);
        Func<string, string, bool> same = (a, b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        var rogueGw = expectMac == "" ? new List<Claim>() : g.Where(c => !same(c.Mac, expectMac)).ToList();
        var rogueMe = own == "" ? new List<Claim>() : m.Where(c => !same(c.Mac, own)).ToList();
        int mine = own == "" ? 0 : m.Where(c => same(c.Mac, own)).Sum(c => c.N);
        DateTime now = DateTime.Now;
        lock (watchLock)
        {
            announceSeenFrom = announceSeenAt == DateTime.MinValue ? started : announceSeenAt;   // since the previous check
            announceSeen = mine; announceSeenAt = now;
        }
        if (rogueGw.Count > 0)
        {
            string who = string.Join(", ", rogueGw.Select(c => c.ToString()));
            SetGwAlert(string.Format("ARP spoofing seen at {0:HH:mm:ss}: {1} claimed to be gateway {2}", now, who, gw));
            Event(string.Format("ARP SPOOFING DETECTED: gateway {0} claimed by {1} in {2} (trusted {3}: {4} claims, ARP entry {5})",
                gw, who, where, expectMac, g.Where(c => same(c.Mac, expectMac)).Sum(c => c.N), gwArp));
            autoKick = true;
        }
        if (rogueMe.Count > 0)
        {
            string who = string.Join(", ", rogueMe.Select(c => c.ToString()));
            SetGwAlert(string.Format("ARP spoofing seen at {0:HH:mm:ss}: {1} claimed to be this laptop ({2})", now, who, me));
            Event(string.Format("ARP SPOOFING DETECTED: this laptop's IP {0} claimed by {1} in {2} (this laptop is {3}): the router may send this laptop's traffic there",
                me, who, where, own));
        }
        bool spoof = rogueGw.Count + rogueMe.Count > 0;
        // no frames at all: the capture isn't working (any LAN has some ARP every few minutes), not "clean"
        arpWatch = spoof
            ? string.Format("spoofing seen {0:HH:mm}: {1}", now, string.Join(", ", rogueGw.Concat(rogueMe).Select(c => c.Mac)))
            : frames.Count == 0 ? string.Format("no ARP captured by {0:HH:mm}: the capture may not be running", now)
            : string.Format("clean at {0:HH:mm} ({1} ARP frames, {2} from this laptop)", now, frames.Count, mine);
        return spoof;
    }

    // Every 5 min: judge the ring frames that arrived since the last check.
    static void ArpWatchStart(IPAddress gw, IPAddress me, string ownMac, string expectMac)
    {
        Task.Run(() =>
        {
            try
            {
                bool spoof;
                lock (reportLock) spoof = ReportClaims(RingTake(), gw, me, ownMac, expectMac, "the continuous ARP capture");
                if (spoof) Snapshot("arp_spoof");
            }
            catch (Exception ex) { arpWatch = "error: " + ex.Message; }
        });
    }

    // ---------------------------------------------------------------- MAC announce
    //
    // Router-side ARP spoofing: someone tells the router that this laptop's IP belongs to their MAC, and
    // the router sends this laptop's traffic there until it learns the real MAC again. The pin can't stop
    // that: it only protects this laptop's own ARP table. So about once a second (switch "Keep router
    // updated", on by default) netbug deletes Windows' entry for a neighbor address next to the gateway
    // and resolves it again (DeleteIpNetEntry2 + ResolveIpNetEntry2: a fresh ARP request). Each request
    // is a broadcast whose sender is this laptop's IP and MAC, and routers update an existing entry from any ARP they
    // hear from that IP (RFC 826; Linux-based routers after a 1 s lock time), so a fake entry for this
    // laptop lasts about a second. Which neighbor is asked doesn't matter. When nobody has that address,
    // one call sends a request about every second for ~3 s. Nothing is sent in minimal mode or on a phone
    // tether (the phone is the router and nobody else is on that link); the switch keeps its setting.

    static volatile bool announce = true;
    static int announceSent;   // ARP resolutions started since netbug started
    static volatile string announceTarget = "", announceErr = "";

    static void AnnounceLoop()
    {
        IntPtr row = Marshal.AllocHGlobal(88);   // MIB_IPNET_ROW2
        int lastCode = 0;
        while (true)
        {
            var sw = Stopwatch.StartNew();
            try
            {
                var c = cur; NetworkInterface ni = c.Ni; IPAddress ip = c.Ip, gw = c.Gw;
                int idx = IfIndex(ni);
                IPAddress t = announce && !minimal && !IsTether(ni) && ip != null && gw != null && idx >= 0 ? AnnounceTarget(ni, ip, gw) : null;
                if (t != null)
                {
                    for (int i = 0; i < 88; i += 4) Marshal.WriteInt32(row, i, 0);
                    Marshal.WriteInt16(row, 0, 2);                          // Address: SOCKADDR_IN, AF_INET
                    Marshal.Copy(t.GetAddressBytes(), 0, row + 4, 4);       // sin_addr
                    Marshal.WriteInt32(row, 28, idx);                       // InterfaceIndex
                    DeleteIpNetEntry2(row);                                 // a cached entry would be returned without asking
                    int code = ResolveIpNetEntry2(row, IntPtr.Zero);        // returns on a reply, or after ~3 s of retries
                    Interlocked.Increment(ref announceSent);
                    announceTarget = t.ToString();
                    bool ok = code == 0 || code == 67 || code == 1168;      // answered / ERROR_BAD_NET_NAME / ERROR_NOT_FOUND: nobody has it
                    announceErr = ok ? "" : "ResolveIpNetEntry2 error " + code;
                    if (!ok && code != lastCode) Event(string.Format("MAC announce failing: ResolveIpNetEntry2 error {0} for {1} on '{2}'", code, t, ni.Name));
                    lastCode = ok ? 0 : code;
                }
            }
            catch (Exception ex) { announceErr = ex.Message; }
            int sleep = 1000 - (int)sw.ElapsedMilliseconds;
            Thread.Sleep(sleep > 0 ? sleep : 50);
        }
    }

    // A neighbor address next to the gateway in this laptop's subnet: not the gateway, not this laptop,
    // not the subnet's network or broadcast address. null if the subnet is too small.
    static IPAddress AnnounceTarget(NetworkInterface ni, IPAddress ip, IPAddress gw)
    {
        IPAddress mask = null;
        foreach (var a in ni.GetIPProperties().UnicastAddresses) if (a.Address.Equals(ip)) mask = a.IPv4Mask;
        if (mask == null) return null;
        uint m = HostOrder(mask), g = HostOrder(gw), me = HostOrder(ip);
        foreach (int d in new[] { -1, 1, -2, 2, -3, 3 })
        {
            uint t = unchecked((uint)(g + d));
            if ((t & m) != (g & m) || (t & ~m) == 0 || (t | m) == 0xFFFFFFFF || t == me) continue;
            return new IPAddress(new[] { (byte)(t >> 24), (byte)(t >> 16), (byte)(t >> 8), (byte)t });
        }
        return null;
    }

    static uint HostOrder(IPAddress a) { var b = a.GetAddressBytes(); return (uint)b[0] << 24 | (uint)b[1] << 16 | (uint)b[2] << 8 | b[3]; }

    // Counts UDP endpoints (IPv4 + IPv6) per owning process.
    static void UdpUsage(out int total, out string top)
    {
        var perPid = new Dictionary<int, int>();
        total = 0;
        foreach (var af in new[] { 2, 23 })
        {
            int rowSize = af == 2 ? 12 : 28, pidOffset = af == 2 ? 8 : 24;
            IntPtr buf = ReadTable((IntPtr b, ref int s) => GetExtendedUdpTable(b, ref s, false, af, 1, 0));
            if (buf == IntPtr.Zero) continue;
            try
            {
                int n = Marshal.ReadInt32(buf);
                total += n;
                for (int i = 0; i < n; i++)
                {
                    int pid = Marshal.ReadInt32(buf, 4 + i * rowSize + pidOffset);
                    int c; perPid.TryGetValue(pid, out c); perPid[pid] = c + 1;
                }
            }
            finally { Marshal.FreeHGlobal(buf); }
        }
        top = string.Join(" ", perPid.OrderByDescending(kv => kv.Value).Take(3)
            .Select(kv => ProcName(kv.Key) + "=" + kv.Value));
    }

    // Process names by PID, cached (a lookup makes Windows list every process); the cache is emptied every
    // 10 min so a reused PID gets its new name.
    static readonly Dictionary<int, string> procNames = new Dictionary<int, string>();
    static double procNamesAt = double.MinValue;
    static string ProcName(int pid)
    {
        if (Mono() - procNamesAt >= 600) { procNames.Clear(); procNamesAt = Mono(); }
        string name;
        if (procNames.TryGetValue(pid, out name)) return name;
        try { using (var p = Process.GetProcessById(pid)) name = p.ProcessName; }
        catch { name = pid.ToString(); }
        procNames[pid] = name;
        return name;
    }

    // The public IP, every 5 min (30 min in minimal mode) in the background (15 s timeout, no proxy). pubIpAt
    // is when it last answered: the CSV and the page show it only while that's under 15 min (45 min) old.
    static double pubIpAt = double.MinValue;
    static void RefreshPublicIp()
    {
        Task.Run(() =>
        {
            try
            {
                var req = (HttpWebRequest)WebRequest.Create("https://ipinfo.io/ip");
                req.Timeout = 15000; req.ReadWriteTimeout = 15000; req.Proxy = null;
                string s;
                using (var resp = req.GetResponse())
                using (var r = new StreamReader(resp.GetResponseStream())) s = r.ReadToEnd().Trim();
                if (s.Length > 0 && s.Length < 46) lock (pubLock) { pubIp = s; pubIpAt = Mono(); }
            }
            catch { }
        });
    }

    // Runs snapshot.ps1 in the background (called from the main loop and the ARP watch: the 60 s limit is
    // checked and set under snapLock). First the ARP ring is paused (which reads everything pktmon still
    // had buffered): its new frames are judged, and the last 15 min about the gateway or this laptop are
    // saved as <snapshot>.ring.txt. snapshot.ps1 then captures while it probes, on netbug's gateway and IP,
    // and the ring is resumed when it is done. A snapshot still running after 5 min is killed and its
    // capture stopped. In minimal mode there is no ring and snapshot.ps1 runs with -NoCapture -Minimal
    // (the laptop's own network state only, no probes), at most once per 10 min (a flaky mobile link would
    // otherwise start one every minute). While one runs (snapRunning) no router check starts.
    static volatile bool snapRunning;
    static void Snapshot(string reason)
    {
        string script = Path.Combine(baseDir, "tools", "snapshot.ps1");
        if (!File.Exists(script)) return;
        lock (fixLock)
        {
            if (fixBusy || snapRunning) return;   // a router check breaks the link on purpose
            lock (snapLock)
            {
                if (Mono() - lastSnapshot < (minimal ? 600 : 60)) return;
                lastSnapshot = Mono();
            }
            snapRunning = true;
        }
        string outFile = Path.Combine(snapDir, DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss") + "_" + reason + ".txt");
        var c = cur; IPAddress gw = c.Gw, me = c.Ip;
        string own = OwnMac(c.Ni), expect = TrustedFor(gw);
        bool lite = minimal;   // minimal mode: no capture and no network probes, only the laptop's own state
        Task.Run(() =>
        {
            bool havePktmon = !lite && Monitor.TryEnter(pktmonLock, 20000);
            try
            {
                if (havePktmon)
                {
                    RingPause();
                    if (gw != null && me != null)
                    {
                        var about = Analyze(RingRecent(), gw, me, new List<Claim>(), new List<Claim>());
                        File.WriteAllLines(Path.ChangeExtension(outFile, ".ring.txt"), about.Select(f => StampMs(f.T) + "  " + f.Line));
                        lock (reportLock) ReportClaims(RingTake(), gw, me, own, expect, "the ARP capture before the " + reason + " snapshot");
                    }
                }
                var psi = new ProcessStartInfo("powershell.exe",
                    string.Format("-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{0}\" -Out \"{1}\"{2}{3}{4}{5}", script, outFile,
                        havePktmon ? "" : " -NoCapture", gw != null && me != null ? " -Gw " + gw + " -Me " + me : "",
                        own != "" ? " -OwnMac " + own : "", lite ? " -Minimal" : ""))
                { CreateNoWindow = true, UseShellExecute = false };
                using (var p = Process.Start(psi))
                {
                    try { p.PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }
                    if (!p.WaitForExit(300000))
                    {
                        try { p.Kill(); } catch { }
                        if (havePktmon) Run("pktmon.exe", "stop");   // its capture would keep running
                        Event("snapshot " + Path.GetFileName(outFile) + " still running after 5 min: stopped");
                    }
                }
            }
            catch (Exception ex) { Event("snapshot failed: " + ex.Message); }
            finally
            {
                if (havePktmon) { RingResume(); Monitor.Exit(pktmonLock); }
                snapRunning = false;
                EnforceSizeCap();
            }
        });
    }

    // Starts the CSV of `now`'s day, and once a day deletes files older than RetentionDays (not
    // netbug.settings, which is rewritten only when a switch changes; events.log is written all the time,
    // so it stays, and its rotated parts, events-<time>.log, age out: see EnforceSizeCap).
    static void RotateIfNewDay(DateTime now)
    {
        string day = now.ToString("yyyy-MM-dd");
        if (day == currentDay) return;
        currentDay = day;
        string csv = CsvPath();
        if (File.Exists(csv) && File.ReadLines(csv).FirstOrDefault() != CsvHeader)
        {
            // columns changed (new netbug version): keep the old file under another name
            string old = Path.Combine(logDir, "netbug-" + currentDay + "-old-" + now.ToString("HHmmss") + ".csv");
            File.Move(csv, old);
        }
        if (!File.Exists(csv))
            File.WriteAllText(csv, CsvHeader + "\r\n");
        foreach (var f in Directory.GetFiles(logDir).Concat(Directory.GetFiles(snapDir)))
        {
            if (Path.GetFileName(f) == "netbug.settings") continue;
            if (File.GetLastWriteTime(f) < now.AddDays(-RetentionDays)) { try { File.Delete(f); } catch { } }
        }
        EnforceSizeCap();
    }

    // Keeps logs/ under LogCapBytes: deletes the oldest snapshot files first, then the oldest
    // CSVs and old events-*.log files (never today's CSV or events.log). First, an events.log over
    // EventsCapBytes is renamed to events-<time>.log (a new events.log starts), so it ages out like the
    // other files. One run at a time (the main loop and a finished snapshot both call it). Logged when it
    // deleted something; when it's over the cap with nothing left to delete, once until logs/ is under the cap again.
    const long EventsCapBytes = 20L * 1024 * 1024;
    static readonly object capLock = new object();
    static bool capStuckLogged;
    static void EnforceSizeCap()
    {
        lock (capLock)
            try
            {
                string events = Path.Combine(logDir, "events.log"), moved = null;
                lock (eventLock)
                {
                    var ev = new FileInfo(events);
                    if (ev.Exists && ev.Length > EventsCapBytes)
                    {
                        moved = Path.Combine(logDir, "events-" + DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss") + ".log");
                        File.Move(events, moved);
                    }
                }
                if (moved != null) Event("events.log reached " + EventsCapBytes / 1048576 + " MB: the earlier lines are in " + Path.GetFileName(moved));
                var all = new DirectoryInfo(logDir).GetFiles("*", SearchOption.AllDirectories);
                long total = all.Sum(f => f.Length);
                if (total <= LogCapBytes) { capStuckLogged = false; return; }
                var victims = all.Where(f => f.DirectoryName == snapDir).OrderBy(f => f.LastWriteTime)
                    .Concat(all.Where(f => f.DirectoryName != snapDir && f.FullName != CsvPath()
                        && (f.Extension == ".csv" || f.Name.StartsWith("events-", StringComparison.OrdinalIgnoreCase))).OrderBy(f => f.LastWriteTime));
                int deleted = 0;
                foreach (var f in victims)
                {
                    if (total <= LogCapBytes * 9 / 10) break;
                    try { long len = f.Length; f.Delete(); total -= len; deleted++; } catch { }
                }
                if (deleted > 0) Event(string.Format("log size cap: deleted {0} oldest files, logs/ now {1:N0} MB", deleted, total / 1048576.0));
                else if (!capStuckLogged) Event(string.Format("log size cap: logs/ is {0:N0} MB but nothing more can be deleted (today's CSV and events.log stay)", total / 1048576.0));
                capStuckLogged = deleted == 0 && total > LogCapBytes;
            }
            catch (Exception ex) { Event("size cap error: " + ex.Message); }
    }

    // Leak safety net: logs own RAM/handles/threads hourly, and if they ever grow past sane
    // limits, restarts netbug through its logon task (see Restart).
    const long MaxPrivateBytes = 200L * 1024 * 1024;
    const int MaxHandles = 5000, MaxThreads = 100;
    static void Health(bool logIt)
    {
        using (var p = Process.GetCurrentProcess())
        {
            long priv = p.PrivateMemorySize64; int handles = p.HandleCount, threads = p.Threads.Count;
            if (logIt) Event(string.Format("health: private {0:N1} MB, handles {1}, threads {2}, up {3:N1} h",
                priv / 1048576.0, handles, threads, (Mono() - startedMono) / 3600.0));
            // not during a router check or pin (checked again in 10 min): it must finish its netsh changes first
            if ((priv > MaxPrivateBytes || handles > MaxHandles || threads > MaxThreads) && !fixBusy && !pinBusy)
            {
                Event(string.Format("health limit exceeded (private {0:N0} MB, handles {1}, threads {2}): restarting netbug", priv / 1048576, handles, threads));
                bool paused = false;
                try
                {
                    WaitForCheck();
                    paused = Monitor.TryEnter(pktmonLock, 10000);
                    if (paused) RingPause();
                    Restart(SelfPath());
                }
                catch (Exception ex)
                {
                    if (paused) { RingResume(); Monitor.Exit(pktmonLock); }
                    lock (fixLock) exiting = false;
                    Event("health restart failed: " + ex.Message);
                }
            }
        }
    }

    // Runs on its own thread so a dead UDP path (up to 2 x 1.5 s timeouts) never slows the 1 s main loop.
    // After StunResetAfter failed probes in a row it opens a new socket (a new local port, so a new NAT
    // mapping) and resolves the servers again, so one dead mapping can't fail the probe until a restart.
    // It does that once per failure streak: a real UDP outage still shows as failing. Minimal mode closes
    // the socket and sends nothing until it ends.
    const int StunResetAfter = 3;
    static void StunLoop()
    {
        int failRun = 0;
        bool resetDone = false;
        while (true)
        {
            if (minimal)   // no UDP probe in minimal mode: the socket is closed, a new one opens afterwards
            {
                if (stunSock != null) { stunSock.Close(); stunSock = null; Interlocked.Increment(ref stunGen); }
                udpMs = NotYet; udpMap = ""; failRun = 0; resetDone = false;
                Thread.Sleep(1000);
                continue;
            }
            var sw = Stopwatch.StartNew();
            string m;
            int ms = StunProbe(out m);
            if (minimal) continue;   // minimal mode turned on while StunProbe was in flight
            udpMs = ms;
            if (ms >= 0)
            {
                if (resetDone) Event("UDP probe works again on the new socket");
                udpMap = m;
                failRun = 0; resetDone = false;
            }
            else if (++failRun >= StunResetAfter && !resetDone)
            {
                Event(string.Format("UDP probe failed {0} times in a row: opening a new socket and resolving the STUN servers again", failRun));
                if (stunSock != null) { stunSock.Close(); stunSock = null; Interlocked.Increment(ref stunGen); }
                stunReresolve = true;
                resetDone = true;
            }
            int sleep = 2000 - (int)sw.ElapsedMilliseconds;
            if (sleep > 0) Thread.Sleep(sleep);
        }
    }

    // Returns RTT in ms (or -1) and "<server tag>=<public ip:port>" as seen by that server.
    static int StunProbe(out string mapped)
    {
        mapped = "";
        bool reresolve = stunReresolve;
        stunReresolve = false;
        foreach (var server in StunServers)
        {
            try
            {
                if (stunSock == null) { stunSock = new UdpClient(0); stunSock.Client.ReceiveTimeout = 1500; }
                var parts = server.Split(':');
                IPAddress ip;
                // resolve once and cache, so a DNS outage isn't mistaken for a UDP path outage; after a
                // socket reset, resolve again but keep the cached address if that lookup fails
                bool cached = stunIps.TryGetValue(server, out ip);
                if (!cached || reresolve)
                {
                    try { ip = Dns.GetHostAddresses(parts[0]).First(a => a.AddressFamily == AddressFamily.InterNetwork); stunIps[server] = ip; }
                    catch { if (!cached) throw; }
                }
                var tid = new byte[12]; RandBytes(tid);
                var req = new byte[] { 0, 1, 0, 0, 0x21, 0x12, 0xA4, 0x42 }.Concat(tid).ToArray();
                var sw = Stopwatch.StartNew();
                stunSock.Send(req, req.Length, new IPEndPoint(ip, int.Parse(parts[1])));
                while (sw.ElapsedMilliseconds < 1500)
                {
                    var from = new IPEndPoint(IPAddress.Any, 0);
                    byte[] r = stunSock.Receive(ref from);   // throws on timeout
                    if (r.Length < 20 || r[0] != 0x01 || r[1] != 0x01 || !r.Skip(8).Take(12).SequenceEqual(tid)) continue;   // stale reply
                    mapped = (server.StartsWith("stun.cloudflare") ? "cf=" : "g=") + ParseXorMapped(r);
                    return (int)sw.ElapsedMilliseconds;
                }
            }
            catch (SocketException se)
            {
                // timeouts are expected on a dead path; anything else means the socket is broken
                if (se.SocketErrorCode != SocketError.TimedOut && stunSock != null) { stunSock.Close(); stunSock = null; Interlocked.Increment(ref stunGen); }
            }
            catch
            {
                if (stunSock != null) { try { stunSock.Close(); } catch { } stunSock = null; Interlocked.Increment(ref stunGen); }
            }
        }
        return -1;
    }

    static string ParseXorMapped(byte[] r)
    {
        int i = 20;
        while (i + 4 <= r.Length)
        {
            int type = (r[i] << 8) | r[i + 1], len = (r[i + 2] << 8) | r[i + 3];
            if (type == 0x0020 && len >= 8 && r[i + 5] == 0x01)   // XOR-MAPPED-ADDRESS, IPv4
            {
                int port = ((r[i + 6] << 8) | r[i + 7]) ^ 0x2112;
                return string.Format("{0}.{1}.{2}.{3}:{4}", r[i + 8] ^ 0x21, r[i + 9] ^ 0x12, r[i + 10] ^ 0xA4, r[i + 11] ^ 0x42, port);
            }
            i += 4 + ((len + 3) & ~3);
        }
        return "";
    }

    // Dashboard, read-only for anyone on the LAN. GET: "/" serves tools/dashboard.html (read
    // from disk on each request), /fonts/inter.woff2 the page font (cached by the browser for a
    // year), /api/state the latest sample + chart history (?since=<unix s>
    // returns only newer samples) + netbug's version, /api/events new events.log lines (?from=<byte offset>, or the
    // last 64 KB when omitted). /api/fix* is the router check and pin plus the update check/install (see
    // FixApi); POST /api/minimal the minimal mode switches (see MinimalApi). Requests run concurrently
    // (capped at 16 in flight) so a slow remote client or a netsh call never stalls other polls;
    // POST /api/export streams on its own thread too. The "+" prefix (all
    // interfaces, Tailscale included) needs admin, which netbug always has. Other devices see the page read-only:
    // only a request from this laptop gets the control token (see LocalHost), so they get no Protection
    // or System controls, and those APIs refuse them.
    static void DashboardLoop()
    {
        var listener = new HttpListener();
        try
        {
            listener.Prefixes.Add("http://+:" + DashPort + "/");
            listener.Start();
            Event("dashboard listening on port " + DashPort + " (all interfaces; controls only on this laptop)");
        }
        catch (Exception ex) { Event("dashboard failed to start: " + ex.Message); return; }
        var slots = new SemaphoreSlim(16, 16);
        while (listener.IsListening)
        {
            HttpListenerContext ctx;
            try { ctx = listener.GetContext(); }
            catch { Thread.Sleep(1000); continue; }
            if (ctx.Request.Url.AbsolutePath == "/api/export")   // can take a while: on its own thread, the page keeps polling
            {
                if (!LocalHost(ctx) || ctx.Request.HttpMethod != "POST")
                {
                    try { ctx.Response.StatusCode = 403; ctx.Response.Close(); } catch { }
                    continue;
                }
                if (Thread.VolatileRead(ref exporting) == 1)
                {
                    try { ctx.Response.StatusCode = 409; ctx.Response.Close(); } catch { }
                    continue;
                }
                var c = ctx;
                Task.Run(() =>
                {
                    try { Export(c); }
                    catch (Exception ex) { Event("log export failed: " + ex.GetType().Name + ": " + ex.Message); }
                    finally { try { c.Response.Close(); } catch { } }
                });
                continue;
            }
            if (!slots.Wait(0))
            {
                try { ctx.Response.StatusCode = 503; ctx.Response.Close(); } catch { }
                continue;
            }
            var reqCtx = ctx;
            Task.Run(() =>
            {
                try { Serve(reqCtx); }
                catch { }
                finally { try { reqCtx.Response.Close(); } catch { } slots.Release(); }
            });
        }
    }

    static void Serve(HttpListenerContext ctx)
    {
        string path = ctx.Request.Url.AbsolutePath, body, type = "application/json";
        if (path.StartsWith("/api/fix", StringComparison.Ordinal)) body = FixApi(ctx, path);
        else if (path == "/api/minimal") body = MinimalApi(ctx);
        else if (path == "/api/diag") body = DiagApi(ctx);
        else if (ctx.Request.HttpMethod != "GET") { ctx.Response.StatusCode = 405; body = "{}"; }
        else if (path == "/")
        {
            // only the person at this laptop gets the control token (and so the Protection and System tabs)
            body = File.ReadAllText(Path.Combine(baseDir, "tools", "dashboard.html")).Replace("__NETBUG_TOKEN__", LocalHost(ctx) ? token : "");
            type = "text/html; charset=utf-8";
        }
        else if (path == "/fonts/inter.woff2")
        {
            var font = File.ReadAllBytes(Path.Combine(baseDir, "tools", "fonts", "inter.woff2"));
            ctx.Response.ContentType = "font/woff2";
            ctx.Response.AddHeader("Cache-Control", "public, max-age=31536000, immutable");
            ctx.Response.ContentLength64 = font.Length;
            ctx.Response.OutputStream.Write(font, 0, font.Length);
            return;
        }
        else if (path == "/api/state")
        {
            long since; long.TryParse(ctx.Request.QueryString["since"], out since);
            var rows = new List<string>();
            lock (hist)
                for (int i = 0; i < histCount; i++)
                {
                    string h = hist[(histPos - histCount + i + hist.Length) % hist.Length];
                    if (long.Parse(h.Substring(1, h.IndexOf(',') - 1)) > since) rows.Add(h);
                }
            // reading process memory makes Windows enumerate every process, so refresh it only every 10 s
            double memMb;
            lock (memLock)
            {
                double nowMono = Mono();
                if (nowMono - dashMemAt >= 10)
                {
                    using (var p = Process.GetCurrentProcess()) dashMemMb = p.PrivateMemorySize64 / 1048576.0;
                    dashMemAt = nowMono;
                }
                memMb = dashMemMb;
            }
            body = new Jw().N("now", Unix(DateTime.Now)).N("started", Unix(started))
                .R("memMb", memMb.ToString("F1", System.Globalization.CultureInfo.InvariantCulture))
                .N("port", DashPort).S("version", Version).R("sample", sampleJson)
                .R("hist", "[" + string.Join(",", rows) + "]").ToString();
        }
        else if (path == "/api/events")
        {
            long from;
            if (!long.TryParse(ctx.Request.QueryString["from"], out from)) from = -1;
            body = EventsJson(from);
        }
        else { ctx.Response.StatusCode = 404; body = "{}"; }
        var bytes = Encoding.UTF8.GetBytes(body);
        ctx.Response.ContentType = type;
        ctx.Response.AddHeader("Cache-Control", "no-store");
        ctx.Response.ContentLength64 = bytes.Length;
        ctx.Response.OutputStream.Write(bytes, 0, bytes.Length);
    }

    // ---------------------------------------------------------------- export and updates
    //
    // Export: POST /api/export with the page's token as a form field (token=...; a form can't send the
    // X-Netbug-Token header, and other websites can't read the token), from this laptop only. It first
    // pauses the ARP ring for a moment so pktmon hands over what it held back, so the zip has ARP up to that
    // moment, then streams one zip: every file in logs/ (events.log, the CSVs, netbug.settings, snapshots)
    // under netbug-logs/, the in-memory ARP ring (arp-ring-memory.txt, the last 15 min), the latest sample
    // and Router protection status (state.json) and EXPORT_MANIFEST.txt. Nothing is redacted. Files are
    // read while netbug keeps writing them (shared read). One export at a time.
    // Updates: 2 min after start and then every 15 min (in minimal mode too), and on the System tab's "Check now", netbug reads
    // the latest GitHub release of Repo (about 12 KB; GitHub allows 60 such reads an hour per public IP
    // without an account, shared by everyone behind it). It sends the last reply's ETag, so an unchanged
    // release comes back as an empty 304. A higher tag than Version with a netbug.exe asset is an update.
    // A lone exe (the release exe, installed in %ProgramData%\netbug) installs it by itself (once no router
    // check runs) or on the System tab's "Install <version> now" (see InstallUpdate). A repo copy (tools\netbug.exe, a developer
    // build) only reports it: its page and scripts are read from tools\, so it's updated with git pull and
    // a build.

    const string Repo = "tariqaq/netbug";
    static readonly object updLock = new object();
    static volatile bool updBusy;
    static int updChecks;   // update checks running or waiting (Interlocked): the page shows "Checking…" while > 0
    static volatile string updLatest = "", updUrl = "", updSha = "", updError = "", updStep = "";
    static volatile int updPct = -1;   // install progress for the page's bar, 0-100; -1 = not known (or no install)
    static string updEtag = "", updJson = "";
    static volatile string updFailedTag = "";   // the release whose last install failed, and when (Mono)
    static double updFailedAt;
    static DateTime updCheckedAt = DateTime.MinValue;
    static int exporting;

    static void UpdateLoop()
    {
        Thread.Sleep(TimeSpan.FromMinutes(2));
        string told = "";
        while (true)
        {
            CheckUpdate();
            if (UpdateAvailable())
            {
                string latest, failedTag; double failedAt;
                lock (updLock) { latest = updLatest; failedTag = updFailedTag; failedAt = updFailedAt; }
                // a release whose install failed is retried automatically after 1 h, not every 15 min (the
                // page's button always tries at once)
                if (portable)
                {
                    if (!(latest == failedTag && Mono() - failedAt < 3600))
                    {
                        while (fixBusy || pinBusy) Thread.Sleep(5000);   // never in the middle of a router check or pin
                        InstallUpdate("automatic");
                    }
                }
                else if (told != latest)
                {
                    told = latest;
                    Event("netbug " + latest + " is out (this is " + Version + "). This copy runs from its repo: git pull and rebuild to update.");
                }
            }
            // every 15 min, in minimal mode too (an unchanged release is an empty 304 reply)
            double checkedAt = Mono();
            while (Mono() - checkedAt < 900) Thread.Sleep(60000);
        }
    }

    static bool UpdateAvailable()
    {
        string url, latest;
        lock (updLock) { url = updUrl; latest = updLatest; }
        return UpdateAvailable(url, latest);
    }

    static bool UpdateAvailable(string url, string latest)
    {
        System.Version v;
        return url != "" && System.Version.TryParse(latest, out v) && v > System.Version.Parse(Version);
    }

    // One check at a time (the 15-minute loop and the page's button share the cached reply and its ETag);
    // updChecks counts the running and waiting ones, so the first to finish doesn't end "Checking…".
    static readonly object updCheckLock = new object();
    static void CheckUpdate()
    {
        Interlocked.Increment(ref updChecks);
        try { lock (updCheckLock) CheckUpdateNow(); }
        finally { Interlocked.Decrement(ref updChecks); }
    }

    static void CheckUpdateNow()
    {
        try
        {
            var req = (HttpWebRequest)WebRequest.Create("https://api.github.com/repos/" + Repo + "/releases/latest");
            req.UserAgent = "netbug/" + Version; req.Accept = "application/vnd.github+json";
            req.Timeout = 15000; req.ReadWriteTimeout = 15000;
            if (updEtag != "" && updJson != "") req.Headers["If-None-Match"] = updEtag;
            string json;
            try
            {
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var r = new StreamReader(resp.GetResponseStream()))
                {
                    json = r.ReadToEnd();
                    updEtag = resp.Headers["ETag"] ?? "";
                    updJson = json;
                }
            }
            catch (WebException we)
            {
                var resp = we.Response as HttpWebResponse;
                if (resp == null || resp.StatusCode != HttpStatusCode.NotModified) throw;
                resp.Close();
                json = updJson;   // unchanged since the last reply
            }
            var tag = Regex.Match(json, "\"tag_name\"\\s*:\\s*\"(v?([0-9]+(?:\\.[0-9]+){1,3}))\"");
            if (!tag.Success) throw new Exception("GitHub's reply has no release version");
            string exeRe = "\"browser_download_url\"\\s*:\\s*\"(https://github\\.com/" + Regex.Escape(Repo) + "/releases/download/[^\"/]+/netbug\\.exe)\"";
            var url = Regex.Match(json, exeRe);
            // find the SHA-256 anywhere inside the enclosing asset object (independent of JSON key order or nested objects like "uploader")
            string digest = url.Success ? AssetDigest(json, url.Index) : "";
            lock (updLock)   // InstallUpdate and FixStatus read these together
            {
                updUrl = url.Success ? url.Groups[1].Value : "";
                updSha = digest;
                updLatest = tag.Groups[2].Value;
            }
            updError = updUrl == "" ? "release " + updLatest + " has no netbug.exe" : "";
        }
        catch (Exception ex) { updError = "update check failed: " + ex.Message; }
        lock (updLock) updCheckedAt = DateTime.Now;
    }

    // Extracts the sha256 digest from the JSON object enclosing `pos`, ignoring nested objects (e.g. "uploader": {...}).
    static string AssetDigest(string json, int pos)
    {
        int start = -1, end = -1, depth = 0;
        bool inStr = false, esc = false;
        for (int i = pos - 1; i >= 0; i--)
        {
            char c = json[i];
            if (c == '"')
            {
                int bs = 0;
                for (int k = i - 1; k >= 0 && json[k] == '\\'; k--) bs++;
                if ((bs & 1) == 0) inStr = !inStr;
            }
            if (inStr) continue;
            if (c == '}') depth++;
            else if (c == '{') { if (depth == 0) { start = i; break; } depth--; }
        }
        if (start < 0) return "";
        depth = 0; inStr = false; esc = false;
        for (int i = start; i < json.Length; i++)
        {
            char c = json[i];
            if (inStr) { if (esc) esc = false; else if (c == '\\') esc = true; else if (c == '"') inStr = false; continue; }
            if (c == '"') inStr = true;
            else if (c == '{') depth++;
            else if (c == '}' && --depth == 0) { end = i; break; }
        }
        if (end <= start) return "";
        var m = Regex.Match(json.Substring(start, end - start + 1), "\"digest\"\\s*:\\s*\"sha256:([0-9a-f]{64})\"");
        return m.Success ? m.Groups[1].Value : "";
    }

    // Starts installing the update found by the last check; returns an error for the page, "" when started.
    // Lone exe only. The release's netbug.exe is downloaded next to the running exe as netbug.new.exe
    // (at most 64 MB; a download shorter than its announced length fails); it must match the SHA-256 GitHub
    // lists for the asset (when GitHub lists one: it catches a corrupted or swapped download, not a release
    // made by someone controlling the GitHub account) and be an assembly named netbug of at least the
    // release's version. The running exe is renamed to netbug.old.exe (Windows allows renaming a running
    // exe; the old build stays as a fallback), netbug.new.exe takes its name, and netbug restarts through its
    // logon task (see Restart). The task's command doesn't change; the new copy unpacks its page and scripts
    // when it takes over. If the new build can't be started, netbug.old.exe goes back to netbug.exe and
    // netbug keeps running. Any failure deletes the downloaded files, is logged as "update failed" and shown
    // on the page; updStep and updPct drive the page's progress line and bar.
    static string InstallUpdate(string why)
    {
        if (!portable) return "This netbug runs from its repo (a developer build): update it with git pull and a rebuild.";
        if (Thread.VolatileRead(ref uninstalling) == 1) return "Uninstall is already running.";
        if (fixBusy || pinBusy) return "Wait for the router check to finish.";   // restarting mid-check would leave a test MAC pinned
        string tag, url, sha;
        lock (updLock)
        {
            if (updBusy) return "An update is already running.";
            if (!UpdateAvailable()) return "There is no newer release.";
            updBusy = true; tag = updLatest; url = updUrl; sha = updSha; updError = "";
        }
        Task.Run(() =>
        {
            string self = SelfPath(), dir = Path.GetDirectoryName(self);
            string part = Path.Combine(dir, "netbug.new.exe.part"), exe = Path.Combine(dir, "netbug.new.exe"), old = Path.Combine(dir, "netbug.old.exe");
            bool swapped = false, paused = false;
            try
            {
                Event("updating netbug " + Version + " -> " + tag + " (" + why + "): downloading " + url);
                if (File.Exists(exe)) File.Delete(exe);
                updPct = 0; updStep = "Connecting to GitHub";
                var req = (HttpWebRequest)WebRequest.Create(url);
                req.UserAgent = "netbug/" + Version; req.Timeout = 60000; req.ReadWriteTimeout = 60000;
                using (var resp = req.GetResponse())
                using (var s = resp.GetResponseStream())
                using (var f = File.Create(part))
                {
                    long total = resp.ContentLength, got = 0;
                    var buf = new byte[65536];
                    for (int n; (n = s.Read(buf, 0, buf.Length)) > 0; )
                    {
                        f.Write(buf, 0, n); got += n;
                        if (got > 64L << 20) throw new Exception("the download is over 64 MB, so it isn't a netbug build");
                        updStep = "Downloading netbug " + tag + ": " + Mb(got) + (total > 0 ? " of " + Mb(total) : "") + " MB";
                        updPct = total > 0 ? (int)(got * 80 / total) : -1;   // the download is the first 80% of the bar
                    }
                    if (total > 0 && got != total) throw new Exception("the download stopped at " + Mb(got) + " of " + Mb(total) + " MB");
                }
                File.Move(part, exe);
                if (sha != "")
                {
                    updPct = 85; updStep = "Checking the download against GitHub's SHA-256";
                    string got;
                    using (var h = System.Security.Cryptography.SHA256.Create())
                    using (var f = File.OpenRead(exe)) got = BitConverter.ToString(h.ComputeHash(f)).Replace("-", "").ToLowerInvariant();
                    if (got != sha) throw new Exception("the download's SHA-256 is " + got + ", GitHub lists " + sha);
                }
                updPct = 90; updStep = "Checking that it is a netbug " + tag + " build";
                System.Reflection.AssemblyName an;
                try { an = System.Reflection.AssemblyName.GetAssemblyName(exe); }
                catch { throw new Exception("the new file isn't a netbug build"); }
                if (an.Name != "netbug" || an.Version < System.Version.Parse(tag))
                    throw new Exception("the new file is " + an.Name + " " + an.Version + ", not netbug " + tag);

                updPct = 92; updStep = fixBusy ? "Waiting for the router check to finish" : "Preparing to replace netbug.exe";
                WaitForCheck();   // block new checks and let any check started during the download finish before touching disk
                updPct = 95; updStep = "Replacing netbug.exe (the current build is kept as netbug.old.exe)";
                if (File.Exists(old)) File.Delete(old);
                File.Move(self, old);
                try { File.Move(exe, self); }
                catch { File.Move(old, self); throw; }
                swapped = true;
                Event("installing netbug " + an.Version + ": " + self + " replaced (the previous build is " + old + (sha != "" ? "; SHA-256 checked" : "; GitHub listed no SHA-256") + "), restarting");
                updPct = 100; updStep = "Restarting netbug " + tag + " (the page reloads by itself)";
                paused = Monitor.TryEnter(pktmonLock, 10000);
                if (paused) RingPause();
                Restart(self);   // the path from before the rename: the running file is netbug.old.exe now
            }
            catch (Exception ex)
            {
                string undo = "";
                if (swapped)   // the new build couldn't be started: the running build takes netbug.exe back
                {
                    try { File.Delete(self); File.Move(old, self); undo = "; netbug.exe is the running build again"; }
                    catch (Exception e2) { undo = "; netbug.exe is already the new build and runs from the next restart (" + e2.Message + ")"; }
                }
                if (paused) { RingResume(); Monitor.Exit(pktmonLock); }
                lock (fixLock) exiting = false;   // netbug keeps running: router checks may start again
                updError = "update failed: " + ex.Message + undo;
                Event("update failed: " + ex.Message + undo);
                foreach (var f in new[] { part, exe }) try { File.Delete(f); } catch { }
                lock (updLock) { updFailedTag = tag; updFailedAt = Mono(); updBusy = false; }
                updPct = -1; updStep = "";
            }
        });
        return "";
    }

    static string Mb(long bytes) { return (bytes / 1048576.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture); }

    static void DeleteUpdateFiles()
    {
        string dir = Path.GetDirectoryName(SelfPath());
        foreach (var f in new[] { "netbug.new.exe", "netbug.new.exe.part" })
        {
            string p = Path.Combine(dir, f);
            if (!PathEq(p, SelfPath())) try { File.Delete(p); } catch { }
        }
    }

    static void Export(HttpListenerContext ctx)
    {
        string form = "";
        if (ctx.Request.HttpMethod == "POST")
            using (var r = new StreamReader(ctx.Request.InputStream))
            {
                var buf = new char[512];
                int n = r.ReadBlock(buf, 0, buf.Length);
                form = new string(buf, 0, n);
            }
        var tok = Regex.Match(form, "(?:^|&)token=([0-9a-f]{32})(?:&|$)");
        if (!LocalHost(ctx) || ctx.Request.HttpMethod != "POST" || !tok.Success || tok.Groups[1].Value != token) { ctx.Response.StatusCode = 403; return; }
        if (Interlocked.Exchange(ref exporting, 1) == 1) { ctx.Response.StatusCode = 409; return; }
        try
        {
            DateTime cut = DateTime.Now;
            if (!minimal && Monitor.TryEnter(pktmonLock, 15000))
                try { RingPause(); } finally { RingResume(); Monitor.Exit(pktmonLock); }
            var frames = RingRecent();

            ctx.Response.ContentType = "application/zip";
            ctx.Response.AddHeader("Content-Disposition", "attachment; filename=\"netbug-full-logs-" + cut.ToString("yyyy-MM-dd_HH-mm-ss") + ".zip\"");
            ctx.Response.AddHeader("Cache-Control", "no-store");
            ctx.Response.SendChunked = true;
            var list = new StringBuilder();
            int files = 0; long bytes = 0;
            using (var zip = new ZipArchive(new CountingStream(ctx.Response.OutputStream), ZipArchiveMode.Create, true))
            {
                foreach (var f in Directory.GetFiles(logDir, "*", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
                {
                    string rel = f.Substring(logDir.Length).TrimStart('\\');
                    try
                    {
                        using (var src = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                        {
                            var e = zip.CreateEntry("netbug-logs/" + rel.Replace('\\', '/'), CompressionLevel.Optimal);
                            e.LastWriteTime = File.GetLastWriteTime(f);
                            long n = 0;
                            using (var dst = e.Open())
                            {
                                var buf = new byte[81920];
                                for (int k; (k = src.Read(buf, 0, buf.Length)) > 0; n += k) dst.Write(buf, 0, k);
                            }
                            list.AppendFormat("{0}\t{1}\r\n", rel, n);
                            files++; bytes += n;
                        }
                    }
                    catch (Exception ex) { if (ex is IOException || ex is UnauthorizedAccessException) list.AppendFormat("{0}\tskipped: {1}\r\n", rel, ex.Message); else throw; }
                }
                var ringText = new StringBuilder();
                foreach (var fr in frames) ringText.Append(StampMs(fr.T)).Append("  ").Append(fr.Line).Append("\r\n");
                ZipText(zip, "netbug-logs/arp-ring-memory.txt", ringText.ToString());
                ZipText(zip, "netbug-logs/state.json", new Jw().S("version", Version).R("sample", sampleJson).R("routerProtection", FixStatus("")).ToString());
                ZipText(zip, "netbug-logs/EXPORT_MANIFEST.txt",
                    "netbug " + Version + " full export. Nothing is redacted: it has MAC addresses, IPs and network names.\r\n" +
                    "Export cutoff (local): " + StampMs(cut) + "\r\n" +
                    "Source: " + logDir + "\r\n" +
                    "Also: arp-ring-memory.txt (ARP frames netbug held in memory, " + frames.Count + " frames), state.json (latest sample and Router protection status)\r\n" +
                    "Files (" + files + ", " + bytes.ToString("N0") + " bytes as read):\r\n" + list);
            }
            Event(string.Format("logs exported to the browser: {0} files, {1:N1} MB before compression", files, bytes / 1048576.0));
        }
        finally { Interlocked.Exchange(ref exporting, 0); }
    }

    // .NET Framework's ZipArchive reads Position while writing, which the HTTP response stream can't
    // answer: this forward-only wrapper counts the bytes written instead.
    class CountingStream : Stream
    {
        readonly Stream inner; long pos;
        public CountingStream(Stream s) { inner = s; }
        public override bool CanRead { get { return false; } }
        public override bool CanSeek { get { return false; } }
        public override bool CanWrite { get { return true; } }
        public override long Length { get { return pos; } }
        public override long Position { get { return pos; } set { throw new NotSupportedException(); } }
        public override void Write(byte[] b, int o, int n) { inner.Write(b, o, n); pos += n; }
        public override void Flush() { inner.Flush(); }
        public override int Read(byte[] b, int o, int n) { throw new NotSupportedException(); }
        public override long Seek(long o, SeekOrigin so) { throw new NotSupportedException(); }
        public override void SetLength(long v) { throw new NotSupportedException(); }
    }

    static void ZipText(ZipArchive zip, string name, string text)
    {
        var e = zip.CreateEntry(name, CompressionLevel.Optimal);
        using (var w = new StreamWriter(e.Open(), new UTF8Encoding(false))) w.Write(text);
    }

    // ---------------------------------------------------------------- router check and pin
    //
    // Check: finds the real router MAC for the current gateway IP. Candidates are the ARP table entry, a
    // pinned entry, every MAC that answers for the gateway IP in 10 s of the ARP ring (the laptop asks for
    // the router 3 times meanwhile, unless the entry is pinned, so the real router answers too), and the
    // known routers present on this network (see below). Each
    // candidate is then set for a moment as a temporary static ARP entry (active store only) and tested:
    // it is the real router when pings to 1.1.1.1/8.8.8.8 get through it AND a TTL-1 ping comes back
    // "TTL expired" from the gateway IP itself. A blackholing impostor passes nothing; a device in the
    // middle that forwards traffic answers the TTL-1 ping with its own IP. The entry is then put back as
    // it was (pinned again, or deleted and learned again).
    // Pin: the verified MAC becomes a permanent ARP entry (netsh, persistent store), so Windows ignores
    // fake replies. Unpin removes it from both stores.
    // Test and pin (trypin?mac=): the same test for one MAC chosen on the page (a known router or typed in),
    // without the 10 s listen; it is pinned only when it passes. A failed test changes nothing.
    // Auto-detect (the page's switch, off by default) runs a check by itself: on a new gateway, every 30 min
    // and 5 min after spoofing is seen. Never in minimal mode or on a phone tether, where the check would cut
    // the phone's connection for nothing. On a tether all of router protection is off (TetherOff): Check
    // now, Test and pin, Pin and the auto-detect and announce switches are refused (the switches keep their
    // settings), and only Unpin works, so a pin made elsewhere can still be removed. Check now
    // is also refused in minimal mode (no ARP capture to listen to), and no check starts while a snapshot
    // runs. During a check the main loop tags its seconds router_check and leaves the outage state alone.
    // The gateway's original entry is noted in logs\netbug.arptest while MACs are tested (see
    // RestoreArpTest); updates, uninstall and health restarts wait for a running check (WaitForCheck).
    // Control: GET /api/fix (status, with the version and update state) and POST
    // /api/fix/{check,trypin,pin,unpin,auto,announce,update/check,update/install,uninstall}, only from this laptop
    // (loopback, Host localhost/127.0.0.1, against DNS rebinding) with the per-run token the page was
    // served (X-Netbug-Token: other websites can't read it, and the custom header can't be sent cross-site
    // without a CORS preflight, which netbug never answers).

    class Candidate { public string Mac, From = "", Hop = "", Verdict = ""; public bool Works, Random; }

    // Known routers: "<gateway ip> <MAC> [label]" lines, one per line, # for comments, in the optional
    // embedded resource netbug.routers.txt (built from the gitignored tools\routers.local.txt). A gateway IP
    // alone doesn't identify a network (another network can use the same private address), so the page
    // offers, and Check now tests, only the known routers that are present here: see KnownHere.
    class KnownRouter { public string Gw, Mac, Label; }
    static readonly List<KnownRouter> knownRouters = LoadKnownRouters();

    // The known routers for gateway gw that are on this network: the ARP entry for the gateway is that MAC
    // (arpMac), or the ARP ring saw that MAC answer for the gateway IP in the last 15 min (which still works
    // while a poisoned entry names another MAC). On any other network they stay hidden. The answer is kept
    // for 30 s (the page asks every 2 s and each answer scans the whole ring); `fresh` skips that (a check).
    static readonly object knownLock = new object();
    static string knownKey = "";
    static List<KnownRouter> knownCache = new List<KnownRouter>();
    static double knownAt = double.MinValue;
    static List<KnownRouter> KnownHere(IPAddress gw, IPAddress me, string arpMac, bool fresh = false)
    {
        if (gw == null || me == null) return new List<KnownRouter>();
        string gwIp = gw.ToString();
        var mine = knownRouters.Where(k => k.Gw == gwIp).ToList();
        if (mine.Count == 0) return mine;
        string key = gwIp + " " + me + " " + arpMac;
        lock (knownLock) if (!fresh && key == knownKey && Mono() - knownAt < 30) return knownCache.ToList();
        var claims = new List<Claim>();
        Analyze(RingRecent(), gw, me, claims, new List<Claim>());   // the same IP pair as the ARP watch: its regexes are reused
        var here = mine.Where(k => string.Equals(k.Mac, arpMac, StringComparison.OrdinalIgnoreCase)
            || claims.Any(c => string.Equals(c.Mac, k.Mac, StringComparison.OrdinalIgnoreCase))).ToList();
        lock (knownLock) { knownKey = key; knownCache = here; knownAt = Mono(); }
        return here.ToList();
    }

    static List<KnownRouter> LoadKnownRouters()
    {
        var list = new List<KnownRouter>();
        try
        {
            using (var res = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("netbug.routers.txt"))
            {
                if (res == null) return list;
                using (var r = new StreamReader(res))
                    for (string line; (line = r.ReadLine()) != null; )
                    {
                        line = line.Trim();
                        if (line == "" || line.StartsWith("#")) continue;
                        var p = line.Split(new[] { ' ', '\t' }, 3, StringSplitOptions.RemoveEmptyEntries);
                        IPAddress ip; string mac = p.Length >= 2 ? NormalizeMac(p[1]) : "";
                        if (mac != "" && IPAddress.TryParse(p[0], out ip) && ip.AddressFamily == AddressFamily.InterNetwork)
                            list.Add(new KnownRouter { Gw = ip.ToString(), Mac = mac, Label = p.Length > 2 ? p[2].Trim() : "" });
                    }
            }
        }
        catch { }
        return list;
    }

    // "aa:bb:cc:dd:ee:ff", "AA-BB-CC-DD-EE-FF" or "aabbccddeeff" -> "AA-BB-CC-DD-EE-FF"; "" when it isn't a
    // MAC a router can have (multicast/broadcast bit set, or all zeros)
    static string NormalizeMac(string s)
    {
        s = Regex.Replace((s ?? "").Trim().ToUpperInvariant(), "[:.\\-\\s]", "");
        if (!Regex.IsMatch(s, "^[0-9A-F]{12}$") || (Convert.ToInt32(s.Substring(0, 2), 16) & 1) != 0 || s == "000000000000") return "";
        return string.Join("-", Enumerable.Range(0, 6).Select(i => s.Substring(i * 2, 2)));
    }

    static volatile bool fixBusy, pinBusy, autoKick, autoDetect;
    static int uninstalling;
    static volatile string fixStep = "", fixJson = "null";
    static readonly object fixLock = new object(), pinLock = new object();
    static double lastDetect = double.MinValue;   // Mono() seconds
    static volatile string lastDetectGw = "";
    static string verifiedMac = "", verifiedGw = "";
    static int verifiedIf = -1, verifiedGen = -1;
    static string pinCache = "", pinCacheKey = "";
    static double pinCacheAt = double.MinValue;
    static readonly string token = Guid.NewGuid().ToString("N");
    static bool portable;

    static bool LocalHost(HttpListenerContext ctx)
    {
        if (!ctx.Request.IsLocal) return false;
        string raw = (ctx.Request.UserHostName ?? "").Trim();
        string host;
        if (raw.StartsWith("["))
        {
            int end = raw.IndexOf(']');
            host = end > 0 ? raw.Substring(1, end - 1) : "";
        }
        else
        {
            int colon = raw.IndexOf(':');
            host = colon >= 0 ? raw.Substring(0, colon) : raw;
        }
        return string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase) || host == "127.0.0.1" || host == "::1";
    }

    static string FixApi(HttpListenerContext ctx, string path)
    {
        if (!LocalHost(ctx) || ctx.Request.Headers["X-Netbug-Token"] != token) { ctx.Response.StatusCode = 403; return "{}"; }
        string method = ctx.Request.HttpMethod, error = "";
        if (path == "/api/fix" && method == "GET") return FixStatus("");
        if (method != "POST") { ctx.Response.StatusCode = 405; return "{}"; }
        switch (path)
        {
            case "/api/fix/check":
                if (IsTether(cur.Ni)) error = TetherOff;
                else if (minimal) error = MinimalNoCheck;
                else if (!StartDetect("manual")) error = BusyText();
                break;
            case "/api/fix/pin": error = IsTether(cur.Ni) ? TetherOff : Pin(); break;
            case "/api/fix/trypin":
            {
                string mac = NormalizeMac(ctx.Request.QueryString["mac"]);
                if (IsTether(cur.Ni)) error = TetherOff;
                else if (mac == "") error = "That isn't a router MAC address (format: AA-BB-CC-DD-EE-FF).";
                else if (!StartDetect("test and pin " + mac, mac)) error = BusyText();
                break;
            }
            case "/api/fix/unpin": error = Unpin(); break;
            case "/api/fix/auto":
                if (IsTether(cur.Ni)) { error = TetherOff; break; }
                bool autoOn;
                lock (settingsLock)
                {
                    autoOn = autoDetect = ctx.Request.QueryString["on"] == "1";
                    SaveSettings();
                }
                Event("router auto-detect " + (autoOn ? "on" : "off"));
                if (autoOn && !minimal) StartDetect("auto");   // never in minimal mode
                break;
            case "/api/fix/announce":
                if (IsTether(cur.Ni)) { error = TetherOff; break; }
                bool annOn;
                lock (settingsLock)
                {
                    annOn = announce = ctx.Request.QueryString["on"] == "1";
                    SaveSettings();
                }
                Event("MAC announce (keep router updated) " + (annOn ? "on" : "off"));
                break;
            case "/api/fix/update/check":
                if (updBusy || updChecks > 0) error = "An update check or install is already running.";
                else Task.Run(() => CheckUpdate());
                break;
            case "/api/fix/update/install": error = InstallUpdate("from the page"); break;
            case "/api/fix/uninstall":
                if (!portable) { error = "This netbug runs from its repo; run netbug.exe --uninstall instead."; break; }
                if (fixBusy || pinBusy) { error = "Wait for the router check to finish."; break; }
                if (updBusy) { error = "Wait for the update to finish."; break; }
                if (Interlocked.Exchange(ref uninstalling, 1) == 1) { error = "Uninstall is already running."; break; }
                Task.Run(() =>
                {
                    Thread.Sleep(500);   // let this reply reach the page first
                    WaitForCheck();
                    if (Monitor.TryEnter(pktmonLock, 10000)) RingPause();
                    Uninstall(Process.GetCurrentProcess().Id);
                    Environment.Exit(0);
                });
                break;
            default: ctx.Response.StatusCode = 404; return "{}";
        }
        return FixStatus(error);
    }

    // Router protection is off on a phone tether: the phone is the router and nobody else is on that link
    // to spoof it, and each test cuts the connection
    const string TetherOff = "Off on a phone tether: the phone itself is the router and nobody else is on that link, and each check cuts the connection for a few seconds.";
    // Check now is refused in minimal mode: it listens to the ARP capture, which is off then (Test and pin
    // doesn't listen, so it still works)
    const string MinimalNoCheck = "Off in minimal mode: the ARP capture is off, so the check can't hear who answers as the router. Turn minimal mode off first, or use Test and pin.";

    static string BusyText() { return snapRunning ? "A snapshot is being taken (up to a minute or two): try again then." : "A check is already running."; }

    static string FixStatus(string error)
    {
        var c = cur; var ni = c.Ni; var gw = c.Gw;
        string iface = ni == null ? "" : ni.Name, pinned = "";
        int idx = IfIndex(ni);
        if (gw != null && idx >= 0) pinned = PersistentPin(idx, gw);
        string vMac = VerifiedMacFor(gw, idx, c.Gen);
        string curGwMac = gwMac, curGwArp = gwArp;
        // the Router MAC dropdown: the known routers present on this network, then the pinned MAC and the MAC
        // the last check found, when they aren't among them
        var opts = KnownHere(gw, c.Ip, curGwMac).Select(k => new KeyValuePair<string, string>(k.Mac, k.Label)).ToList();
        if (pinned != "" && !opts.Any(o => o.Key == pinned)) opts.Add(new KeyValuePair<string, string>(pinned, "pinned now"));
        if (vMac != "" && !opts.Any(o => o.Key == vMac)) opts.Add(new KeyValuePair<string, string>(vMac, "found by the last check"));
        string known = "[" + string.Join(",", opts.Select(o => new Jw().S("mac", o.Key).S("label", o.Value).ToString())) + "]";
        DateTime seenAt, seenFrom;
        int seenCount;
        lock (watchLock) { seenCount = announceSeen; seenAt = announceSeenAt; seenFrom = announceSeenFrom; }
        string ann = new Jw().B("on", announce).S("target", announceTarget).N("sent", Thread.VolatileRead(ref announceSent)).N("seen", seenCount)
            .N("seenAt", seenAt == DateTime.MinValue ? 0 : Unix(seenAt))
            .N("seenFrom", seenFrom == DateTime.MinValue ? 0 : Unix(seenFrom)).S("error", announceErr).ToString();
        string uLatest, uUrl; DateTime uCheckedAt;
        lock (updLock) { uLatest = updLatest; uUrl = updUrl; uCheckedAt = updCheckedAt; }
        string upd = new Jw().S("latest", uLatest).B("available", UpdateAvailable(uUrl, uLatest)).N("checkedAt", uCheckedAt == DateTime.MinValue ? 0 : Unix(uCheckedAt))
            .B("checking", Thread.VolatileRead(ref updChecks) > 0).B("busy", updBusy).S("step", updStep).N("pct", updPct).S("error", updError).ToString();
        return new Jw().B("busy", fixBusy).S("step", fixStep).B("auto", autoDetect).B("portable", portable).S("iface", iface)
            .S("gw", gw == null ? "" : gw.ToString()).S("arpMac", curGwMac).S("arpType", curGwArp).S("pinned", pinned)
            .S("verified", vMac).R("result", fixJson).S("error", error).R("announce", ann).R("known", known)
            .S("version", Version).R("update", upd).B("exporting", Thread.VolatileRead(ref exporting) == 1).B("tether", IsTether(ni))
            .B("minimal", minimal).B("snapshot", snapRunning).ToString();
    }

    static int IfIndex(NetworkInterface ni)
    {
        try { return ni == null ? -1 : ni.GetIPProperties().GetIPv4Properties().Index; } catch { return -1; }
    }

    static string Netsh(string args) { return Run("netsh.exe", args); }

    // The gateway's MAC in the persistent ARP store of an interface ("" if none). Cached for 5 min (the
    // page asks every 2 s and netsh is a process start); netbug's own pin and unpin, and any change of the
    // gateway's entry type, empty the cache, so only a pin made by hand with netsh shows up late.
    static string PersistentPin(int ifIndex, IPAddress gw)
    {
        lock (pinLock)
        {
            string key = ifIndex + " " + gw;
            double nowMono = Mono();
            if (key == pinCacheKey && nowMono - pinCacheAt < 300) return pinCache;
            string mac = "";
            foreach (var line in Netsh(string.Format("interface ipv4 show neighbors interface={0} store=persistent", ifIndex)).Split('\n'))
            {
                var parts = line.Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length >= 2 && parts[0] == gw.ToString() && parts[1].Length == 17) mac = parts[1].ToUpperInvariant();
            }
            pinCache = mac; pinCacheKey = key; pinCacheAt = nowMono;
            return mac;
        }
    }

    // Replaces the gateway's entry in the active ARP store only: a static entry for `mac`, or none ("").
    static void SetActive(int ifIndex, IPAddress gw, string mac)
    {
        Netsh(string.Format("interface ipv4 delete neighbors name={0} address={1} store=active", ifIndex, gw));
        if (mac != "") Netsh(string.Format("interface ipv4 add neighbors interface={0} address={1} neighbor={2} store=active", ifIndex, gw, mac));
    }

    // ICMP echo from `src` (so it leaves through that interface) with the given TTL. Returns the IP Helper
    // status (0 = reply, 11013 = TTL expired in transit, 11010 = timed out) and who answered.
    static int PingFrom(IPAddress src, IPAddress dst, byte ttl, out IPAddress from)
    {
        from = null;
        IntPtr handle = IcmpCreateFile();
        if (handle == IntPtr.Zero || handle == new IntPtr(-1)) return Marshal.GetLastWin32Error();
        IntPtr reply = Marshal.AllocHGlobal(256);
        try
        {
            var options = new IpOptions { Ttl = ttl };
            var data = new byte[32];
            int n = IcmpSendEcho2Ex(handle, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, BitConverter.ToUInt32(src.GetAddressBytes(), 0),
                BitConverter.ToUInt32(dst.GetAddressBytes(), 0), data, (short)data.Length, ref options, reply, 256, 1500);
            if (n == 0) return Marshal.GetLastWin32Error();
            from = new IPAddress(BitConverter.GetBytes(Marshal.ReadInt32(reply, 0)));   // ICMP_ECHO_REPLY: address, status, ...
            return Marshal.ReadInt32(reply, 4);
        }
        finally { Marshal.FreeHGlobal(reply); IcmpCloseHandle(handle); }
    }

    // `only`: test just this MAC (the page's "Test and pin") and pin it when it's the real router. False when
    // a check or a snapshot is already running (a snapshot pauses the ARP capture the check listens to, and
    // its probes would measure the check's swapped entries).
    static bool StartDetect(string why, string only = null)
    {
        lock (fixLock)
        {
            if (fixBusy || pinBusy || snapRunning || exiting) return false;
            fixBusy = true;
            lastDetect = Mono();
            autoKick = false;
        }
        Task.Run(() => Detect(why, only));
        return true;
    }

    // Before netbug exits for an update, an uninstall or a health restart: no new router check starts, and a
    // running one gets (at most 2 min) to put the gateway's ARP entry back. Called before taking pktmonLock,
    // which the check needs. If it still runs, the next start puts the entry back (see RestoreArpTest).
    static volatile bool exiting;
    static void WaitForCheck()
    {
        lock (fixLock) exiting = true;
        for (int i = 0; i < 240 && (fixBusy || pinBusy); i++) Thread.Sleep(500);
    }

    // While a check tests MACs, the gateway's original entry is noted in logs\netbug.arptest. If netbug
    // dies or is killed meanwhile, the next start (or --uninstall) puts the entry back from it, so no test
    // MAC stays behind as a static entry (which would cut the internet until a reboot).
    static string ArpTestFile() { return Path.Combine(logDir, "netbug.arptest"); }

    static void RestoreArpTest(string why)
    {
        string f = ArpTestFile();
        if (!File.Exists(f)) return;
        try
        {
            var p = File.ReadAllText(f).Trim().Split(' ');
            int idx; IPAddress gw;
            if (p.Length >= 2 && int.TryParse(p[0], out idx) && IPAddress.TryParse(p[1], out gw))
            {
                string mac = p.Length >= 3 ? NormalizeMac(p[2]) : "";
                SetActive(idx, gw, mac);
                Event(string.Format("router check was interrupted ({0}): gateway {1}'s ARP entry put back{2}", why, gw,
                    mac == "" ? " (learned again)" : " (pinned to " + mac + ")"));
            }
        }
        catch (Exception ex) { Event("putting back the gateway's ARP entry after an interrupted router check failed: " + ex.Message); }
        try { File.Delete(f); } catch { }
    }

    static void Detect(string why, string only)
    {
        var cands = new List<Candidate>();
        Action<string, string> add = (mac, from) =>
        {
            if (mac == null || mac.Length != 17) return;
            mac = mac.ToUpperInvariant();
            var c = cands.FirstOrDefault(x => x.Mac == mac);
            if (c == null) cands.Add(c = new Candidate { Mac = mac, Random = (Convert.ToInt32(mac.Substring(0, 2), 16) & 2) != 0 });
            c.From += (c.From == "" ? "" : ", ") + from;
        };
        try
        {
            var net = cur; NetworkInterface ni = net.Ni; IPAddress ip = net.Ip, gw = net.Gw;
            int idx = IfIndex(ni), gen = net.Gen;
            if (ni == null || ip == null || gw == null || idx < 0)
            {
                fixJson = new Jw().N("at", Unix(DateTime.Now)).S("note", "No network with a router right now.").R("cands", "[]").ToString();
                return;
            }
            lastDetectGw = gw.ToString();
            Event(string.Format("router check ({0}) on '{1}', gateway {2}", why, ni.Name, gw));
            string pinned = PersistentPin(idx, gw), gwIp = gw.ToString();
            if (only != null) add(only, "chosen on the page");
            else
            {
                string arpType = ArpEntryType(gw, ni), arpMac = Arp(gw, ip);
                add(arpMac, "ARP table (" + (arpType == "" ? "?" : arpType) + ")");
                add(pinned, "pinned");

                // the ring captures all the time: ask for the router again so the real one answers too (a pinned
                // entry is never asked about), then pause the ring once so pktmon hands over what it buffered
                fixStep = "Listening for who answers as the router (10 s)";
                var t0 = DateTime.Now.AddSeconds(-1);
                double t0Mono = Mono();
                if (arpType != "static")
                    for (int i = 0; i < 3; i++) { SetActive(idx, gw, ""); Arp(gw, ip); Thread.Sleep(1500); }
                Thread.Sleep(Math.Max(0, 10000 - (int)((Mono() - t0Mono) * 1000)));
                lock (pktmonLock) { RingPause(); RingResume(); }
                var heard = RingRecent().Where(f => f.T >= t0).ToList();
                var claims = new List<Claim>();
                Analyze(heard, gw, ip, claims, new List<Claim>());
                foreach (var c in claims) add(c.Mac, string.Format("answered as the router {0}x", c.N));
                // after the listen, so a known router that just answered counts as present
                foreach (var k in KnownHere(gw, ip, arpMac, true)) add(k.Mac, "known router" + (k.Label == "" ? "" : " (" + k.Label + ")"));
            }

            var cf = IPAddress.Parse("1.1.1.1"); var g = IPAddress.Parse("8.8.8.8");
            try { File.WriteAllText(ArpTestFile(), idx + " " + gw + " " + pinned); } catch { }   // see RestoreArpTest
            try
            {
                foreach (var c in cands)
                {
                    fixStep = "Testing " + c.Mac;
                    SetActive(idx, gw, c.Mac);
                    Thread.Sleep(500);
                    IPAddress from;
                    c.Works = PingFrom(ip, cf, 64, out from) == 0 || PingFrom(ip, g, 64, out from) == 0 || PingFrom(ip, cf, 64, out from) == 0;
                    int st = PingFrom(ip, g, 1, out from);
                    if (st != 11013) st = PingFrom(ip, cf, 1, out from);
                    c.Hop = st == 11013 && from != null ? from.ToString() : "";
                }
            }
            finally
            {
                SetActive(idx, gw, pinned);   // as it was: pinned again, or learned again
                try { File.Delete(ArpTestFile()); } catch { }
            }

            // the laptop moved to another network or adapter meanwhile: the results say nothing about it
            var now = cur;
            if (now.Gw == null || now.Gw.ToString() != gwIp || IfIndex(now.Ni) != idx || now.Gen != gen)
            {
                fixJson = new Jw().N("at", Unix(DateTime.Now))
                    .S("note", "The network changed during the check, so nothing was picked" + (only != null ? " or pinned" : "") + ". Run it again.")
                    .R("cands", "[]").ToString();
                Event(string.Format("router check ({0}) dropped: the network changed during it", why));
                return;
            }

            foreach (var c in cands)
                c.Verdict = !c.Works ? "nothing gets through it: not the router"
                    : c.Hop == gwIp ? "the real router: traffic gets through and it answers as " + gwIp
                    : c.Hop != "" ? "passes traffic on through " + c.Hop + ": a device in the middle"
                    : "traffic gets through, but it didn't answer the hop test";
            var real = cands.Where(c => c.Works && c.Hop == gwIp).ToList();
            if (real.Count > 1 && real.Count(c => !c.Random) == 1) real = real.Where(c => !c.Random).ToList();
            string note;
            if (real.Count == 1) note = "";
            else if (real.Count > 1) note = "More than one MAC passed the test, so none was picked. Check again in a minute.";
            else
            {
                var works = cands.Where(c => c.Works && c.Hop == "").ToList();
                if (works.Count == 1 && !works[0].Random) { real = works; note = "Picked by traffic only: the router doesn't answer the hop test."; }
                else note = cands.Count == 0 ? "No MAC answered for the router." : "No MAC passed the test. The router may be down; try again later.";
            }
            // a failed single-MAC test leaves an earlier check's result alone
            if (only == null || real.Count == 1)
                lock (fixLock)
                {
                    verifiedMac = real.Count == 1 ? real[0].Mac : "";
                    verifiedGw = gwIp; verifiedIf = idx; verifiedGen = gen;
                }
            // a proven router replaces the trusted MAC, which is otherwise the first one seen (and that can be
            // an impostor already answering when netbug starts)
            if (real.Count == 1) TrustGateway(gwIp, real[0].Mac);
            bool pinnedNow = false;
            if (only != null)
            {
                if (real.Count == 1)
                {
                    string err = PinMac(ni, idx, gw, only, "after testing it from the page");
                    pinnedNow = err == "";
                    note = err == "" ? "It's the real router" + (note == "" ? "" : " (" + note.TrimEnd('.') + ")") + ", so it's pinned now." : err;
                }
                else note = "Not pinned: " + cands[0].Verdict + ". Nothing was changed. Use Check now to find the real router.";
            }
            string chosen = real.Count == 1 ? real[0].Mac : "";
            string candsJson = "[" + string.Join(",", cands.Select(c => new Jw()
                .S("mac", c.Mac).S("from", c.From).B("works", c.Works).S("hop", c.Hop).B("random", c.Random).S("verdict", c.Verdict).ToString())) + "]";
            fixJson = new Jw().N("at", Unix(DateTime.Now)).S("chosen", chosen).S("note", note).R("cands", candsJson).ToString();
            if (only != null) Event(string.Format("router test of {0}: {1}; {2}", only, cands[0].Verdict, pinnedNow ? "pinned" : "not pinned"));
            else Event(string.Format("router check: {0} ({1})", chosen != "" ? "real router is " + chosen : "no MAC picked",
                string.Join("; ", cands.Select(c => c.Mac + ": " + c.Verdict))));
        }
        catch (Exception ex)
        {
            fixJson = new Jw().N("at", Unix(DateTime.Now)).S("note", "Check failed: " + ex.Message).R("cands", "[]").ToString();
            Event("router check failed: " + ex.Message);
        }
        finally { fixStep = ""; fixBusy = false; }
    }

    // Pins the MAC the last check verified, for the gateway and interface it was checked on.
    static string Pin()
    {
        var c = cur; NetworkInterface ni = c.Ni; IPAddress gw = c.Gw;
        int idx = IfIndex(ni);
        string mac;
        lock (fixLock)
        {
            if (fixBusy || pinBusy || exiting) return "Wait for the check to finish.";
            mac = VerifiedMacUnlocked(gw, idx, c.Gen);
            if (mac == "") return "Run a check first: nothing is verified for this network yet.";
            pinBusy = true;
        }
        try { return PinMac(ni, idx, gw, mac, "from the page"); }
        finally { lock (fixLock) pinBusy = false; }
    }

    static string PinMac(NetworkInterface ni, int idx, IPAddress gw, string mac, string how)
    {
        Netsh(string.Format("interface ipv4 delete neighbors name={0} address={1}", idx, gw));
        string output = Netsh(string.Format("interface ipv4 add neighbors interface={0} address={1} neighbor={2} store=persistent", idx, gw, mac));
        lock (pinLock) pinCacheAt = double.MinValue;
        if (PersistentPin(idx, gw) != mac) return "Pinning failed: " + output.Trim();
        TrustGateway(gw.ToString(), mac);
        Event(string.Format("gateway {0} pinned to {1} on '{2}' {3}", gw, mac, ni.Name, how));
        return "";
    }

    // the MAC that gateway MAC changes and the ARP watch are judged against, for the current network
    static void TrustGateway(string gwIp, string mac)
    {
        lock (trustLock) { trustedGwMac = mac; trustedGwIp = gwIp; trustedGen = netGen; }
    }

    // the trusted MAC for this gateway IP on the current network, "" when none is trusted yet
    static string TrustedFor(IPAddress gw)
    {
        if (gw == null) return "";
        lock (trustLock) return trustedGwIp == gw.ToString() && trustedGen == netGen ? trustedGwMac : "";
    }
    static readonly object trustLock = new object();

    // the last check's verified MAC when it belongs to this gateway, interface and network generation ("" otherwise)
    static string VerifiedMacUnlocked(IPAddress gw, int idx, int gen)
    {
        return gw != null && verifiedMac != "" && verifiedGw == gw.ToString() && verifiedIf == idx && verifiedGen == gen ? verifiedMac : "";
    }
    static string VerifiedMacFor(IPAddress gw, int idx, int gen)
    {
        lock (fixLock) return VerifiedMacUnlocked(gw, idx, gen);
    }

    static string Unpin()
    {
        var c = cur; NetworkInterface ni = c.Ni; IPAddress gw = c.Gw;
        int idx = IfIndex(ni);
        if (gw == null || idx < 0) return "No network with a router right now.";
        lock (fixLock)
        {
            if (fixBusy || pinBusy || exiting) return "Wait for the check to finish.";
            pinBusy = true;
        }
        try
        {
            Netsh(string.Format("interface ipv4 delete neighbors name={0} address={1}", idx, gw));
            lock (pinLock) pinCacheAt = double.MinValue;
            if (PersistentPin(idx, gw) != "") return "Unpinning failed.";
            Event(string.Format("gateway {0} unpinned on '{1}' from the page", gw, ni.Name));
            return "";
        }
        finally { lock (fixLock) pinBusy = false; }
    }

    // ---------------------------------------------------------------- signed diagnostics
    //
    // POST /api/diag: one-shot command channel used by tools\netbugdiag.ps1. A request from any device
    // on the LAN carries a nonce, a Unix time, the shell ("ps" or "cmd"), the timeout in seconds, the
    // working folder (base64 UTF-8) and the command as the body, signed with the maintainer's RSA key.
    // The public key below verifies it; the private key stays with the maintainer, so reading this file
    // does not let anyone run commands here. A stale (over 2 min) or unsigned request is refused. One
    // command runs at a time; the child lives in a job object, so the whole tree dies on timeout or
    // when netbug exits, and its output is capped.
    const string DiagKey = "<RSAKeyValue><Modulus>w3GtimYnR5j2sa73jsM7ZxrN7FbP7TgkKTQkCTNZCRKXix+kViUd9BAevvhG2coAhrfvpYpnbtmit+QywGwgwQ5KcUGONErGrkQlOt/sxCKsr6T7QHXT6e2DUM+0Y+Vdb0NmhKsvdl7ONhvhJGlTXNRUPkcr55fi+XmWLfnxaYKyzktx8O/9XXkLGvy9fA0JsZBLIGv2Ejx04l2sML2E0tdTHzmsrLfRnkdtrwmcM3Mf3LV3hmKZ4azsXmKDk3e7uTqtNc2w85IbkUctd5HveF6AmtUEL4mj/0NrIVvKuZBNv3TYJCRKTg4aXgwCs9F01DOXKrPiplEoIhxQNNRa5Q==</Modulus><Exponent>AQAB</Exponent></RSAKeyValue>";
    const string DiagMark = "NB_CWD_9c1:";
    const int DiagMaxOut = 262144;   // characters kept from each stream
    static readonly SemaphoreSlim diagLock = new SemaphoreSlim(1, 1);

    static string DiagApi(HttpListenerContext ctx)
    {
        if (ctx.Request.HttpMethod != "POST") { ctx.Response.StatusCode = 405; return "{}"; }
        string nonce = ctx.Request.Headers["X-Netbug-Diag-Nonce"] ?? "",
               time = ctx.Request.Headers["X-Netbug-Diag-Time"] ?? "",
               shell = ctx.Request.Headers["X-Netbug-Diag-Shell"] ?? "",
               timeoutText = ctx.Request.Headers["X-Netbug-Diag-Timeout"] ?? "",
               cwd64 = ctx.Request.Headers["X-Netbug-Diag-Cwd"] ?? "",
               sig64 = ctx.Request.Headers["X-Netbug-Diag-Sig"] ?? "";
        var buf = new char[65536];
        int len = 0;
        try
        {
            using (var r = new StreamReader(ctx.Request.InputStream, Encoding.UTF8))
                for (int n; len < buf.Length && (n = r.Read(buf, len, buf.Length - len)) > 0; ) len += n;
        }
        catch { }
        string cmd = new string(buf, 0, len);
        long at;
        long now = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
        int timeout;
        if (nonce.Length < 8 || nonce.Length > 64 || !long.TryParse(time, out at) || Math.Abs(now - at) > 120
            || (shell != "ps" && shell != "cmd") || !int.TryParse(timeoutText, out timeout) || timeout < 1 || timeout > 60
            || cwd64.Length > 32768 || !DiagSigned(nonce, time, shell, timeoutText, cwd64, cmd, sig64))
        { ctx.Response.StatusCode = 403; return "{}"; }
        string cwd;
        try { cwd = Encoding.UTF8.GetString(Convert.FromBase64String(cwd64)); }
        catch { ctx.Response.StatusCode = 400; return "{}"; }
        if (!diagLock.Wait(2000)) { ctx.Response.StatusCode = 409; return "{}"; }
        try { return DiagRun(shell, cwd, cmd, timeout); }
        catch (Exception ex) { return new Jw().B("ok", false).S("err", ex.GetType().Name + ": " + ex.Message).ToString(); }
        finally { diagLock.Release(); }
    }

    static bool DiagSigned(string nonce, string time, string shell, string timeout, string cwd64, string cmd, string sig64)
    {
        try
        {
            var data = Encoding.UTF8.GetBytes(nonce + "\n" + time + "\n" + shell + "\n" + timeout + "\n" + cwd64 + "\n" + cmd);
            using (var rsa = new System.Security.Cryptography.RSACryptoServiceProvider())
            {
                rsa.PersistKeyInCsp = false;
                rsa.FromXmlString(DiagKey);
                return rsa.VerifyData(data, "SHA256", Convert.FromBase64String(sig64));
            }
        }
        catch { return false; }
    }

    static string DiagRun(string shell, string cwd, string cmd, int timeoutSec)
    {
        string script;
        if (shell == "cmd")
        {
            var sb = new StringBuilder("@echo off\r\nchcp 65001>nul\r\n");
            if (cwd != "") sb.Append("cd /d \"").Append(cwd).Append("\"\r\n");
            sb.Append(cmd).Append("\r\necho ").Append(DiagMark).Append("%CD% 1>&2\r\n");
            script = sb.ToString();
        }
        else
        {
            script = "[Console]::OutputEncoding=[Text.Encoding]::UTF8\r\n" +
                (cwd == "" ? "" : "try { Set-Location -LiteralPath '" + cwd.Replace("'", "''") + "' } catch { }\r\n") +
                "try {\r\n" + cmd + "\r\n} finally { [Console]::Error.WriteLine('" + DiagMark + "' + (Get-Location).Path) }\r\n";
        }
        // A script file, not stdin: "powershell -Command -" reads redirected input line by line, which
        // breaks blocks (try/if/foreach). UTF-8 with a BOM keeps PowerShell's parsing right; cmd gets
        // plain UTF-8 after chcp 65001. Files are removed below; any left by a crash age out here.
        string file = Path.Combine(Path.GetTempPath(), "nbx-" + Guid.NewGuid().ToString("N").Substring(0, 12) + (shell == "cmd" ? ".cmd" : ".ps1"));
        try { foreach (var f in Directory.GetFiles(Path.GetTempPath(), "nbx-*")) if (File.GetLastWriteTime(f) < DateTime.Now.AddHours(-1)) File.Delete(f); } catch { }
        File.WriteAllText(file, script, shell == "cmd" ? (Encoding)new UTF8Encoding(false) : Encoding.Unicode);
        var psi = new ProcessStartInfo(shell == "cmd" ? "cmd.exe" : "powershell.exe",
            shell == "cmd" ? "/d /q /c \"\"" + file + "\"\"" : "-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"" + file + "\"")
        {
            CreateNoWindow = true, UseShellExecute = false,
            RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = new UTF8Encoding(false), StandardErrorEncoding = new UTF8Encoding(false)
        };
        bool timedOut = false, cutOut = false, cutErr = false;
        string outp = "", errp = "", newCwd = cwd;
        int code = -1;
        IntPtr job = IntPtr.Zero;
        try
        {
            using (var p = new Process())
            {
                p.StartInfo = psi;
                p.Start();
                job = DiagJob(p);
                var o = ReadCapped(p.StandardOutput, b => cutOut = b);
                var e = ReadCapped(p.StandardError, b => cutErr = b);
                if (!p.WaitForExit(timeoutSec * 1000))
                {
                    timedOut = true;
                    if (job == IntPtr.Zero) try { p.Kill(); } catch { }
                    else CloseHandle(job);
                    job = IntPtr.Zero;
                    p.WaitForExit(2000);
                }
                if (!p.HasExited) try { p.Kill(); } catch { }
                p.WaitForExit(2000);
                try { code = p.ExitCode; } catch { }
                outp = o.Wait(3000) ? o.Result : "";
                errp = e.Wait(3000) ? e.Result : "";
            }
        }
        finally
        {
            if (job != IntPtr.Zero) CloseHandle(job);
            try { File.Delete(file); } catch { }
        }
        var keep = new List<string>();
        foreach (var line in errp.Replace("\r\n", "\n").Split('\n'))
        {
            int k = line.IndexOf(DiagMark, StringComparison.Ordinal);
            if (k >= 0) { string d = line.Substring(k + DiagMark.Length).Trim(); if (d != "") newCwd = d; }
            else keep.Add(line);
        }
        errp = string.Join("\n", keep).TrimEnd('\n');
        return new Jw().B("ok", true).N("code", code).S("out", outp).S("err", errp).S("cwd", newCwd)
            .B("timeout", timedOut).B("trunc", cutOut || cutErr).ToString();
    }

    // Puts the child in a job whose limit flag kills every process it started when the handle closes.
    // A child that has already exited is harmless; a detached one would otherwise outlive the command.
    static IntPtr DiagJob(Process p)
    {
        IntPtr job = CreateJobObject(IntPtr.Zero, null);
        if (job == IntPtr.Zero) return IntPtr.Zero;
        var info = new JOBOBJECT_EXTENDED_LIMIT_INFORMATION();
        info.BasicLimitInformation.LimitFlags = 0x2000;   // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
        int size = Marshal.SizeOf(typeof(JOBOBJECT_EXTENDED_LIMIT_INFORMATION));
        IntPtr mem = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr(info, mem, false);
            SetInformationJobObject(job, 9, mem, size);   // JobObjectExtendedLimitInformation
        }
        finally { Marshal.FreeHGlobal(mem); }
        if (!AssignProcessToJobObject(job, p.Handle)) { CloseHandle(job); return IntPtr.Zero; }
        return job;
    }

    // Reads a stream to its end, keeping at most DiagMaxOut characters. The rest is drained (so the
    // child never blocks on a full pipe) and reported as truncated.
    static Task<string> ReadCapped(StreamReader reader, Action<bool> cut)
    {
        return Task.Run(() =>
        {
            var sb = new StringBuilder();
            var buf = new char[8192];
            int total = 0;
            for (int n; (n = reader.Read(buf, 0, buf.Length)) > 0; )
            {
                if (total >= DiagMaxOut) { cut(true); continue; }
                int take = Math.Min(n, DiagMaxOut - total);
                sb.Append(buf, 0, take);
                total += take;
                if (take < n) cut(true);
            }
            return sb.ToString();
        });
    }


    static string EventsJson(long from)
    {
        string file = Path.Combine(logDir, "events.log");
        byte[] data; long len; bool tail = false;
        lock (eventLock)
        {
            if (!File.Exists(file)) return "{\"next\":0,\"reset\":false,\"lines\":[]}";
            using (var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                len = fs.Length;
                if (from == len) return new Jw().N("next", len).B("reset", false).R("lines", "[]").ToString();
                if (from < 0 || from > len) { from = Math.Max(0, len - 65536); tail = from > 0; }
                if (len - from > 262144) { from = len - 262144; tail = true; }
                data = new byte[len - from];
                fs.Position = from;
                int read = 0;
                while (read < data.Length) { int n = fs.Read(data, read, data.Length - read); if (n == 0) break; read += n; }
            }
        }
        var lines = Encoding.UTF8.GetString(data).Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries).AsEnumerable();
        if (tail) lines = lines.Skip(1);   // first line may be cut in half
        return new Jw().N("next", len).B("reset", from == 0 || tail)
            .R("lines", "[" + string.Join(",", lines.Select(J)) + "]").ToString();
    }

    static long Unix(DateTime local) { return (long)(local.ToUniversalTime() - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds; }

    static string J(string s)
    {
        var sb = new StringBuilder("\"");
        foreach (char c in s ?? "")
        {
            if (c == '"' || c == '\\') sb.Append('\\').Append(c);
            else if (c < 0x20) sb.AppendFormat("\\u{0:x4}", (int)c);
            else sb.Append(c);
        }
        return sb.Append('"').ToString();
    }

    // "cf=1.2.3.4:5678" -> "1.2.3.4:5678"
    static string MapAddr(string map) { return map.Substring(map.IndexOf('=') + 1); }

    static string CsvPath() { return Path.Combine(logDir, "netbug-" + currentDay + ".csv"); }
    static string Csv(string s) { return (s ?? "").Replace(",", ";"); }
    static void Row(string line) { try { File.AppendAllText(CsvPath(), line + "\r\n"); } catch { } }   // a full disk or a locked file loses the row, not netbug

    // every log timestamp carries the date and the UTC offset in force then ("2026-11-04 08:01:02 +08:00"),
    // so a timeline across days, laptops and time zones lines up
    static string Stamp(DateTime t) { return t.ToString("yyyy-MM-dd HH:mm:ss zzz"); }
    static string StampMs(DateTime t) { return t.ToString("yyyy-MM-dd HH:mm:ss.fff zzz"); }

    static readonly object eventLock = new object();
    // Called from every thread, often inside catch blocks: it never throws (a full disk or a locked
    // events.log loses the line, not netbug).
    static void Event(string msg)
    {
        lock (eventLock)
            try { File.AppendAllText(Path.Combine(logDir, "events.log"), Stamp(DateTime.Now) + "  " + msg + "\r\n"); }
            catch { }
    }
}
