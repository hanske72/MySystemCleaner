using System.IO;
using System.Runtime.InteropServices;
using MySystemCleaner.Models;

namespace MySystemCleaner.Services;

public class CleanupService
{
    public List<CleanupCategory> GetCategories()
    {
        string tempUser = Path.GetTempPath();
        string windir = Environment.GetEnvironmentVariable("WINDIR") ?? @"C:\Windows";
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

        return
        [
            new CleanupCategory
            {
                Name = "Midlertidige filer (bruker)",
                Description = "Innhold i %TEMP%",
                Paths = [tempUser]
            },
            new CleanupCategory
            {
                Name = "Midlertidige filer (Windows)",
                Description = "Innhold i C:\\Windows\\Temp (krever admin for full effekt)",
                Paths = [Path.Combine(windir, "Temp")]
            },
            new CleanupCategory
            {
                Name = "Prefetch",
                Description = "Windows Prefetch-cache (krever admin for full effekt)",
                Paths = [Path.Combine(windir, "Prefetch")]
            },
            new CleanupCategory
            {
                Name = "Miniatyrbilde-cache",
                Description = "Explorer sin thumbnail-cache",
                Paths = [Path.Combine(localAppData, "Microsoft", "Windows", "Explorer")]
            },
            new CleanupCategory
            {
                Name = "Edge-nettleser-cache",
                Description = "Microsoft Edge sin cache",
                Paths = [Path.Combine(localAppData, "Microsoft", "Edge", "User Data", "Default", "Cache")]
            },
            new CleanupCategory
            {
                Name = "Chrome-nettleser-cache",
                Description = "Google Chrome sin cache",
                Paths = [Path.Combine(localAppData, "Google", "Chrome", "User Data", "Default", "Cache")]
            },
            new CleanupCategory
            {
                Name = "Papirkurv",
                Description = "Tømmer papirkurven for alle stasjoner",
                Paths = [],
                IsRecycleBin = true
            },
        ];
    }

    public async Task ScanAsync(IEnumerable<CleanupCategory> categories, CancellationToken token = default)
    {
        foreach (var category in categories)
        {
            token.ThrowIfCancellationRequested();
            if (category.IsRecycleBin)
            {
                category.SizeBytes = GetRecycleBinSize();
                category.Status = "Klar";
                continue;
            }

            long total = 0;
            foreach (var path in category.Paths)
            {
                total += await Task.Run(() => GetDirectorySize(path), token);
            }
            category.SizeBytes = total;
            category.Status = "Klar";
        }
    }

    public async Task<(int filesDeleted, long bytesFreed)> CleanAsync(IEnumerable<CleanupCategory> categories, CancellationToken token = default)
    {
        int totalFiles = 0;
        long totalBytes = 0;

        foreach (var category in categories.Where(c => c.IsSelected))
        {
            token.ThrowIfCancellationRequested();
            category.Status = "Rydder...";

            if (category.IsRecycleBin)
            {
                long before = GetRecycleBinSize();
                EmptyRecycleBin();
                totalBytes += before;
                category.Status = "Tømt";
                category.SizeBytes = 0;
                continue;
            }

            var (files, bytes) = await Task.Run(() =>
            {
                int fileCount = 0;
                long byteCount = 0;
                foreach (var path in category.Paths)
                {
                    (int f, long b) = DeleteDirectoryContents(path);
                    fileCount += f;
                    byteCount += b;
                }
                return (fileCount, byteCount);
            }, token);

            totalFiles += files;
            totalBytes += bytes;
            category.SizeBytes = await Task.Run(() => category.Paths.Sum(GetDirectorySize), token);
            category.Status = "Ryddet";
        }

        return (totalFiles, totalBytes);
    }

    private static long GetDirectorySize(string path)
    {
        if (!Directory.Exists(path))
            return 0;

        long size = 0;
        foreach (var file in EnumerateFilesSafe(path))
        {
            try { size += new FileInfo(file).Length; }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        return size;
    }

    private static (int filesDeleted, long bytesFreed) DeleteDirectoryContents(string path)
    {
        int deleted = 0;
        long bytes = 0;

        if (!Directory.Exists(path))
            return (0, 0);

        foreach (var file in EnumerateFilesSafe(path))
        {
            try
            {
                var info = new FileInfo(file);
                long len = info.Length;
                info.Delete();
                deleted++;
                bytes += len;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        // Remove now-empty subdirectories, deepest first.
        try
        {
            var dirs = Directory.GetDirectories(path, "*", SearchOption.AllDirectories)
                .OrderByDescending(d => d.Length);
            foreach (var dir in dirs)
            {
                try
                {
                    if (!Directory.EnumerateFileSystemEntries(dir).Any())
                        Directory.Delete(dir);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }

        return (deleted, bytes);
    }

    private static IEnumerable<string> EnumerateFilesSafe(string path)
    {
        IEnumerable<string> files;
        try
        {
            files = Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories);
        }
        catch (IOException) { yield break; }
        catch (UnauthorizedAccessException) { yield break; }

        using var enumerator = files.GetEnumerator();
        while (true)
        {
            string current;
            try
            {
                if (!enumerator.MoveNext())
                    yield break;
                current = enumerator.Current;
            }
            catch (IOException) { yield break; }
            catch (UnauthorizedAccessException) { yield break; }

            yield return current;
        }
    }

    private static long GetRecycleBinSize()
    {
        try
        {
            var shqi = new SHQUERYRBINFO { cbSize = Marshal.SizeOf<SHQUERYRBINFO>() };
            int hr = SHQueryRecycleBin(null, ref shqi);
            return hr == 0 ? shqi.i64Size : 0;
        }
        catch
        {
            return 0;
        }
    }

    private static void EmptyRecycleBin()
    {
        const uint SHERB_NOCONFIRMATION = 0x00000001;
        const uint SHERB_NOPROGRESSUI = 0x00000002;
        const uint SHERB_NOSOUND = 0x00000004;
        SHEmptyRecycleBin(IntPtr.Zero, null, SHERB_NOCONFIRMATION | SHERB_NOPROGRESSUI | SHERB_NOSOUND);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SHQUERYRBINFO
    {
        public int cbSize;
        public long i64Size;
        public long i64NumItems;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHQueryRecycleBin(string? pszRootPath, ref SHQUERYRBINFO pSHQueryRBInfo);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHEmptyRecycleBin(IntPtr hwnd, string? pszRootPath, uint dwFlags);
}
