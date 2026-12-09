namespace PcChecker.Services;

internal static class SharedFileCopier
{
    private static readonly string[] SidecarSuffixes = { "-wal", "-shm" };
    private const int MaxAttempts = 4;

    public static string CopyToTemp(string sourcePath)
    {
        var tempDirectory = Path.Combine(Path.GetTempPath(), "MercuryChecker", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDirectory);

        var targetPath = Path.Combine(tempDirectory, Path.GetFileName(sourcePath));

        try
        {
            CopyWithRetry(sourcePath, targetPath);

            foreach (var suffix in SidecarSuffixes)
            {
                var sidecarSource = sourcePath + suffix;
                if (File.Exists(sidecarSource))
                {
                    CopyWithRetry(sidecarSource, targetPath + suffix);
                }
            }
        }
        catch
        {
            CleanUp(targetPath);
            throw;
        }

        return targetPath;
    }

    public static void CleanUp(string tempFilePath)
    {
        var directory = Path.GetDirectoryName(tempFilePath);
        if (string.IsNullOrEmpty(directory))
        {
            return;
        }

        for (var attempt = 1; attempt <= 3; attempt++)
        {
            try
            {
                if (!Directory.Exists(directory))
                {
                    return;
                }

                Directory.Delete(directory, recursive: true);
                return;
            }
            catch (IOException)
            {
                Thread.Sleep(60 * attempt);
            }
            catch (UnauthorizedAccessException)
            {
                return;
            }
        }
    }

    private static void CopyWithRetry(string sourcePath, string targetPath)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                using var source = new FileStream(
                    sourcePath,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete);
                using var target = new FileStream(targetPath, FileMode.Create, FileAccess.Write, FileShare.None);
                source.CopyTo(target);
                return;
            }
            catch (IOException) when (attempt < MaxAttempts)
            {
                Thread.Sleep(90 * attempt);
            }
        }
    }
}
