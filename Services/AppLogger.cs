namespace PcChecker.Services;

public sealed class AppLogger
{
    private readonly object syncRoot = new();
    private readonly string logFilePath;

    public AppLogger()
    {
        var logDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "MercuryChecker",
            "logs");

        Directory.CreateDirectory(logDirectory);
        logFilePath = Path.Combine(logDirectory, $"mercury-checker-{DateTime.Now:yyyyMMdd}.log");
    }

    public string LogFilePath => logFilePath;

    public void Info(string message) => Write("INFO", message);

    public void Warning(string message) => Write("WARN", message);

    public void Error(string message, Exception? exception = null)
        => Write("ERROR", exception is null ? message : $"{message}{Environment.NewLine}{exception}");

    private void Write(string level, string message)
    {
        var line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [{level}] {message}{Environment.NewLine}";

        lock (syncRoot)
        {
            try
            {
                File.AppendAllText(logFilePath, line);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }
}
