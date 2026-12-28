using System.Diagnostics;
using System.Net;
using System.Runtime.InteropServices;
using AetherV2.Models;

namespace AetherV2.Services;

/// <summary>
/// Inspects active TCP connections and maps each PID to its executable name/path,
/// giving ProxyBridge-style visibility into which apps are currently accessing the network.
/// </summary>
public static class ProcessMonitorService
{
    private const int AF_INET = 2;
    private const int TCP_TABLE_OWNER_PID_ALL = 5;

    [DllImport("iphlpapi.dll", SetLastError = true)]
    private static extern uint GetExtendedTcpTable(
        IntPtr pTcpTable,
        ref int pdwSize,
        bool bOrder,
        int ulAf,
        int tableClass,
        uint reserved = 0);

    [StructLayout(LayoutKind.Sequential)]
    private struct MIB_TCPROW_OWNER_PID
    {
        public uint state;
        public uint localAddr;
        public uint localPort;
        public uint remoteAddr;
        public uint remotePort;
        public int owningPid;
    }

    public static List<ActiveProcessConnection> GetActiveAppConnections(IEnumerable<AppRule> rules)
    {
        var ruleMap = rules
            .Where(r => r.Enabled && !string.IsNullOrWhiteSpace(r.ProcessName))
            .GroupBy(r => r.ProcessName.ToLowerInvariant())
            .ToDictionary(g => g.Key, g => g.First().ActionDisplay);

        var grouped = new Dictionary<string, ActiveProcessConnection>(StringComparer.OrdinalIgnoreCase);

        try
        {
            int buffSize = 0;
            GetExtendedTcpTable(IntPtr.Zero, ref buffSize, true, AF_INET, TCP_TABLE_OWNER_PID_ALL);
            var buffPtr = Marshal.AllocHGlobal(buffSize);
            try
            {
                if (GetExtendedTcpTable(buffPtr, ref buffSize, true, AF_INET, TCP_TABLE_OWNER_PID_ALL) == 0)
                {
                    int rowCount = Marshal.ReadInt32(buffPtr);
                    var rowPtr = IntPtr.Add(buffPtr, 4);
                    var rowSize = Marshal.SizeOf<MIB_TCPROW_OWNER_PID>();

                    for (int i = 0; i < rowCount; i++)
                    {
                        var row = Marshal.PtrToStructure<MIB_TCPROW_OWNER_PID>(rowPtr);
                        rowPtr = IntPtr.Add(rowPtr, rowSize);

                        if (row.owningPid <= 4) continue;

                        var remoteIp = new IPAddress(row.remoteAddr);
                        var remotePort = (ushort)IPAddress.NetworkToHostOrder((short)(row.remotePort & 0xFFFF));

                        // Skip loopback-only entries for cleaner view
                        if (IPAddress.IsLoopback(remoteIp) || remoteIp.Equals(IPAddress.Any))
                            continue;

                        string procName = $"pid-{row.owningPid}";
                        string fullPath = string.Empty;
                        try
                        {
                            using var p = Process.GetProcessById(row.owningPid);
                            procName = p.ProcessName + ".exe";
                            try { fullPath = p.MainModule?.FileName ?? ""; } catch { }
                        }
                        catch { continue; }

                        if (!grouped.TryGetValue(procName, out var entry))
                        {
                            var effective = ruleMap.TryGetValue(procName.ToLowerInvariant(), out var act) ? act : "DEFAULT";
                            entry = new ActiveProcessConnection
                            {
                                ProcessId = row.owningPid,
                                ProcessName = procName,
                                FullPath = fullPath,
                                RemoteEndpoint = $"{remoteIp}:{remotePort}",
                                Protocol = "TCP",
                                State = MapTcpState(row.state),
                                ConnectionCount = 0,
                                EffectiveRule = effective
                            };
                            grouped[procName] = entry;
                        }
                        entry.ConnectionCount++;
                    }
                }
            }
            finally
            {
                Marshal.FreeHGlobal(buffPtr);
            }
        }
        catch (Exception ex)
        {
            LogBus.Debug("MONITOR", $"TCP table inspection warning: {ex.Message}");
        }

        return grouped.Values
            .OrderByDescending(x => x.ConnectionCount)
            .ThenBy(x => x.ProcessName)
            .ToList();
    }

    public static List<(string Name, string Path)> GetRunningApps()
    {
        var list = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in Process.GetProcesses())
        {
            try
            {
                if (p.Id <= 4) continue;
                var name = p.ProcessName + ".exe";
                if (!list.ContainsKey(name))
                {
                    string path = "";
                    try { path = p.MainModule?.FileName ?? ""; } catch { }
                    list[name] = path;
                }
            }
            catch { }
            finally { p.Dispose(); }
        }

        return list
            .OrderBy(kv => kv.Key)
            .Select(kv => (kv.Key, kv.Value))
            .ToList();
    }

    private static string MapTcpState(uint state) => state switch
    {
        2 => "LISTEN",
        3 => "SYN_SENT",
        4 => "SYN_RCVD",
        5 => "ESTABLISHED",
        6 => "FIN_WAIT1",
        7 => "FIN_WAIT2",
        8 => "CLOSE_WAIT",
        11 => "TIME_WAIT",
        _ => "ACTIVE"
    };
}
