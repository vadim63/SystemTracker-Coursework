using System.IO;
using SystemTracker.Models;

namespace SystemTracker.Collectors;

public static class DiskCollector
{
    private const double Gb = 1024.0 * 1024 * 1024;

    public static List<DiskItem> Collect()
    {
        var list = new List<DiskItem>();
        foreach (var d in DriveInfo.GetDrives())
        {
            try
            {
                if (d.DriveType != DriveType.Fixed || !d.IsReady) continue;
                list.Add(new DiskItem
                {
                    MountPoint = d.Name.TrimEnd('\\'),
                    Label = d.VolumeLabel ?? "",
                    FileSystem = d.DriveFormat,
                    TotalGb = Math.Round(d.TotalSize / Gb, 2),
                    FreeGb = Math.Round(d.AvailableFreeSpace / Gb, 2),
                });
            }
            catch (Exception failure) { SystemTracker.Infrastructure.Log.Occasional("DiskCollector", failure); }
        }
        return list;
    }
}
