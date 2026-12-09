using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;

namespace PcChecker.Services;

public sealed class ShellService
{
    private readonly AppLogger logger;

    public ShellService(AppLogger logger) => this.logger = logger;

    public void RevealInExplorer(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        try
        {
            if (File.Exists(path))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
                return;
            }

            if (Directory.Exists(path))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
                return;
            }

            logger.Warning($"Открытие расположения отменено, путь не существует: {path}");
        }
        catch (Win32Exception exception)
        {
            logger.Error("Не удалось открыть проводник", exception);
        }
        catch (IOException exception)
        {
            logger.Error("Не удалось открыть проводник", exception);
        }
    }

    public void CopyToClipboard(string text)
    {
        try
        {
            Clipboard.SetText(text);
        }
        catch (ExternalException exception)
        {
            logger.Error("Не удалось скопировать текст в буфер обмена", exception);
        }
    }

    public bool OpenUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return false;
        }

        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            logger.Info($"Открыта ссылка в браузере: {url}");
            return true;
        }
        catch (Win32Exception exception)
        {
            logger.Error($"Не удалось открыть ссылку {url}", exception);
            return false;
        }
    }

    public bool TryStartApplication(string executablePath)
    {
        if (string.IsNullOrWhiteSpace(executablePath) || !File.Exists(executablePath))
        {
            return false;
        }

        try
        {
            Process.Start(new ProcessStartInfo(executablePath) { UseShellExecute = true });
            logger.Info($"Запущено стороннее приложение: {executablePath}");
            return true;
        }
        catch (Win32Exception exception)
        {
            logger.Error($"Не удалось запустить {executablePath}", exception);
            return false;
        }
    }
}
