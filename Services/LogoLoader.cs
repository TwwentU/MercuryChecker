using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace PcChecker.Services;

public static class LogoLoader
{
    private static ImageSource? cached;

    public static ImageSource? TryLoad(int decodeWidth = 0)
    {
        if (decodeWidth <= 0 && cached is not null)
        {
            return cached;
        }

        var embedded = TryLoadEmbedded(decodeWidth);
        if (embedded is not null)
        {
            if (decodeWidth <= 0)
            {
                cached = embedded;
            }

            return embedded;
        }

        foreach (var path in CandidatePaths())
        {
            try
            {
                if (!File.Exists(path))
                {
                    continue;
                }

                var image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
                if (decodeWidth > 0)
                {
                    image.DecodePixelWidth = decodeWidth;
                }

                image.UriSource = new Uri(path, UriKind.Absolute);
                image.EndInit();
                image.Freeze();

                if (decodeWidth <= 0)
                {
                    cached = image;
                }

                return image;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException or UriFormatException)
            {
            }
        }

        return null;
    }

    private static ImageSource? TryLoadEmbedded(int decodeWidth)
    {
        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            if (decodeWidth > 0)
            {
                image.DecodePixelWidth = decodeWidth;
            }

            image.UriSource = new Uri("pack://application:,,,/app.ico", UriKind.Absolute);
            image.EndInit();
            image.Freeze();

            return image;
        }
        catch (Exception exception) when (exception is IOException or NotSupportedException or ArgumentException or UriFormatException or InvalidOperationException)
        {
            return null;
        }
    }

    private static IEnumerable<string> CandidatePaths()
    {
        yield return Path.Combine(AppContext.BaseDirectory, "app.ico");
        yield return Path.Combine(AppContext.BaseDirectory, "app.png");

        var directory = AppContext.BaseDirectory;
        for (var depth = 0; depth < 4 && !string.IsNullOrEmpty(directory); depth++)
        {
            yield return Path.Combine(directory, "app.ico");
            yield return Path.Combine(directory, "app.png");

            var parent = Path.GetDirectoryName(directory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            if (string.IsNullOrEmpty(parent) || string.Equals(parent, directory, StringComparison.OrdinalIgnoreCase))
            {
                break;
            }

            directory = parent;
        }
    }
}
