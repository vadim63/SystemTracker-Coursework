using System.Management;
using SystemTracker.Infrastructure;
using SystemTracker.Models;

namespace SystemTracker.Collectors;

public static class SystemInfoCollector
{
    public static ComputerInfo Collect()
    {
        string osName = "Windows", osVersion = Environment.OSVersion.Version.ToString();
        string cpu = "Неизвестный процессор";
        int cores = Environment.ProcessorCount, mhz = 1000;

        try
        {
            using var os = new ManagementObjectSearcher("SELECT Caption, Version FROM Win32_OperatingSystem");
            foreach (var o in os.Get())
            {
                osName = (o["Caption"]?.ToString() ?? osName).Trim();
                osVersion = o["Version"]?.ToString() ?? osVersion;
                break;
            }

            using var pr = new ManagementObjectSearcher("SELECT Name, NumberOfCores, MaxClockSpeed FROM Win32_Processor");
            foreach (var p in pr.Get())
            {
                cpu = (p["Name"]?.ToString() ?? cpu).Trim();
                cores = Convert.ToInt32(p["NumberOfCores"] ?? cores);
                mhz = Convert.ToInt32(p["MaxClockSpeed"] ?? mhz);
                break;
            }
        }
        catch (Exception failure) { SystemTracker.Infrastructure.Log.Occasional("SystemInfoCollector", failure); }

        var ram = (int)(WinApi.GetMemoryStatus().TotalPhys / (1024 * 1024));
        return new ComputerInfo
        {
            HostName = Environment.MachineName,
            OsName = osName,
            OsVersion = osVersion,
            OsArchitecture = Environment.Is64BitOperatingSystem ? "64-bit" : "32-bit",
            CpuModel = cpu,
            CpuCores = Math.Max(1, cores),
            CpuMaxMhz = Math.Max(1, mhz),
            RamTotalMb = Math.Max(1, ram),
        };
    }
}
