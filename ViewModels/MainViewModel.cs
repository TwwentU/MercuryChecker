using System.Collections.ObjectModel;
using System.Text;
using System.Windows.Input;
using PcChecker.Models;
using PcChecker.Services;

namespace PcChecker.ViewModels;

public sealed class MainViewModel : ObservableObject, IDisposable
{
    private readonly DialogService dialogService;
    private readonly AppLogger logger;
    private readonly GamePathLocator gamePathLocator;
    private readonly FileScannerService fileScannerService;
    private readonly ProcessScannerService processScannerService;
    private readonly ReportExportService reportExportService;
    private readonly ShellService shellService;
    private readonly SystemInventoryService systemInventoryService;

    private CancellationTokenSource? scanCancellation;
    private bool isScanning;
    private string statusText = "Готов к проверке";
    private string progressDetails = "Проверка ещё не запускалась";
    private double progressValue;
    private bool isProgressIndeterminate;
    private ScanReport? lastReport;
    private string reportPreview = "Отчёт появится после завершения проверки.";
    private string reportHashText = "Контрольная сумма появится после сохранения отчёта.";
    private string gameSessionNotice = string.Empty;
    private bool isGameRunning;
    private int filesScanned;
    private int riskScore;
    private string riskLevelText = "Нет данных";
    private string lastScanText = "Проверка ещё не запускалась";
    private bool hasReport;

    public MainViewModel(DialogService dialogService, AppLogger logger)
    {
        this.dialogService = dialogService;
        this.logger = logger;

        shellService = new ShellService(logger);
        gamePathLocator = new GamePathLocator(logger);
        fileScannerService = new FileScannerService(logger);
        processScannerService = new ProcessScannerService(logger);
        reportExportService = new ReportExportService();
        systemInventoryService = new SystemInventoryService(logger);

        var browserProfileLocator = new BrowserProfileLocator(logger);

        Files = new FilesViewModel(shellService);
        Processes = new ProcessesViewModel(processScannerService, shellService, logger);
        History = new HistoryViewModel(new BrowserHistoryService(logger), browserProfileLocator, shellService, logger);
        Bookmarks = new BookmarksViewModel(new BookmarkService(logger), browserProfileLocator, shellService, logger);
        SystemInfo = new SystemViewModel(systemInventoryService, shellService, logger);
        Injections = new InjectionViewModel(new InjectionScannerService(logger), shellService, logger);
        Traces = new TracesViewModel(new TraceScannerService(logger), logger);
        Usb = new UsbViewModel(new UsbHistoryService(logger), logger);

        StartScanCommand = new AsyncRelayCommand(StartScanAsync, () => !isScanning);
        StopScanCommand = new RelayCommand(StopScan, () => isScanning);
        AddFolderCommand = new RelayCommand(AddFolder, () => !isScanning);
        AutoDetectCommand = new RelayCommand(AutoDetectGameFolders, () => !isScanning);
        RemoveRootCommand = new RelayCommand(RemoveRoot, _ => !isScanning);
        SaveHtmlCommand = new AsyncRelayCommand(() => SaveReportAsync(true), () => hasReport);
        SaveJsonCommand = new AsyncRelayCommand(() => SaveReportAsync(false), () => hasReport);
        CopyReportCommand = new RelayCommand(CopyReport, () => hasReport);
        OpenLogFolderCommand = new RelayCommand(OpenLogFolder);
        OpenSystemInformerCommand = new RelayCommand(OpenSystemInformer);
    }

    public FilesViewModel Files { get; }

    public ProcessesViewModel Processes { get; }

    public HistoryViewModel History { get; }

    public BookmarksViewModel Bookmarks { get; }

    public SystemViewModel SystemInfo { get; }

    public InjectionViewModel Injections { get; }

    public TracesViewModel Traces { get; }

    public UsbViewModel Usb { get; }

    public ObservableCollection<string> ScanRoots { get; } = new();

    public ICommand StartScanCommand { get; }

    public ICommand StopScanCommand { get; }

    public ICommand AddFolderCommand { get; }

    public ICommand AutoDetectCommand { get; }

    public ICommand RemoveRootCommand { get; }

    public ICommand SaveHtmlCommand { get; }

    public ICommand SaveJsonCommand { get; }

    public ICommand CopyReportCommand { get; }

    public ICommand OpenLogFolderCommand { get; }

    public ICommand OpenSystemInformerCommand { get; }

    public bool IsScanning
    {
        get => isScanning;
        private set
        {
            if (SetProperty(ref isScanning, value))
            {
                CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    public string StatusText
    {
        get => statusText;
        private set => SetProperty(ref statusText, value);
    }

    public string ProgressDetails
    {
        get => progressDetails;
        private set => SetProperty(ref progressDetails, value);
    }

    public double ProgressValue
    {
        get => progressValue;
        private set => SetProperty(ref progressValue, value);
    }

    public bool IsProgressIndeterminate
    {
        get => isProgressIndeterminate;
        private set => SetProperty(ref isProgressIndeterminate, value);
    }

    public string ReportPreview
    {
        get => reportPreview;
        private set => SetProperty(ref reportPreview, value);
    }

    public string ReportHashText
    {
        get => reportHashText;
        private set => SetProperty(ref reportHashText, value);
    }

    public string GameSessionNotice
    {
        get => gameSessionNotice;
        private set => SetProperty(ref gameSessionNotice, value);
    }

    public bool IsGameRunning
    {
        get => isGameRunning;
        private set => SetProperty(ref isGameRunning, value);
    }

    public int FilesScanned
    {
        get => filesScanned;
        private set => SetProperty(ref filesScanned, value);
    }

    public int RiskScore
    {
        get => riskScore;
        private set => SetProperty(ref riskScore, value);
    }

    public string RiskLevelText
    {
        get => riskLevelText;
        private set => SetProperty(ref riskLevelText, value);
    }

    public string LastScanText
    {
        get => lastScanText;
        private set => SetProperty(ref lastScanText, value);
    }

    public bool HasReport
    {
        get => hasReport;
        private set
        {
            if (SetProperty(ref hasReport, value))
            {
                CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    public async Task InitializeAsync()
    {
        UpdateGameSessionNotice();

        if (ScanRoots.Count == 0)
        {
            AutoDetectGameFolders();
        }

        if (ScanRoots.Count == 0)
        {
            StatusText = "Папка игры не найдена, укажите её вручную кнопкой «Папка».";
        }

        await Processes.RefreshAsync().ConfigureAwait(true);
        await Injections.RefreshAsync().ConfigureAwait(true);
        await Usb.RefreshAsync().ConfigureAwait(true);
        await SystemInfo.RefreshAsync().ConfigureAwait(true);
        await History.RefreshAsync().ConfigureAwait(true);
        await Bookmarks.RefreshAsync().ConfigureAwait(true);
    }

    private void UpdateGameSessionNotice()
    {
        IsGameRunning = processScannerService.IsGameRunning();

        GameSessionNotice = IsGameRunning
            ? "Игра запущена · сканер только читает файлы"
            : "Игра не запущена";
    }

    private void AutoDetectGameFolders()
    {
        var roots = gamePathLocator.FindGameRoots();
        var added = 0;

        foreach (var root in roots)
        {
            if (ScanRoots.Any(existing => string.Equals(existing, root, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            ScanRoots.Add(root);
            added++;
        }

        if (added > 0)
        {
            StatusText = $"Добавлено папок для проверки: {added}";
            return;
        }

        StatusText = ScanRoots.Count == 0
            ? "Папки игры не найдены — добавьте вручную кнопкой «Папка»."
            : "Новые папки не найдены — список проверки не изменился.";
    }

    private void AddFolder()
    {
        var folder = dialogService.PickFolder("Выберите папку игры или папку со скриптами");
        if (folder is null)
        {
            return;
        }

        if (ScanRoots.Any(existing => string.Equals(existing, folder, StringComparison.OrdinalIgnoreCase)))
        {
            StatusText = "Эта папка уже добавлена в список проверки.";
            return;
        }

        ScanRoots.Add(folder);
        StatusText = $"Добавлена папка: {folder}";
    }

    private void RemoveRoot(object? parameter)
    {
        if (parameter is string root)
        {
            ScanRoots.Remove(root);
            StatusText = $"Папка удалена из списка: {root}";
        }
    }

    private void StopScan()
    {
        if (scanCancellation is null)
        {
            return;
        }

        StatusText = "Останавливаем проверку...";
        scanCancellation.Cancel();
    }

    private void OpenLogFolder()
    {
        var directory = Path.GetDirectoryName(logger.LogFilePath);
        if (directory is null)
        {
            return;
        }

        Directory.CreateDirectory(directory);
        shellService.RevealInExplorer(directory);
    }

    private void OpenSystemInformer()
    {
        var systemInfoPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "msinfo32.exe");

        if (shellService.TryStartApplication(systemInfoPath))
        {
            StatusText = "Открыты «Сведения о системе» Windows.";
            return;
        }

        foreach (var candidate in GetSystemInformerCandidates())
        {
            if (shellService.TryStartApplication(candidate))
            {
                StatusText = "System Informer запущен для ручной проверки процессов.";
                return;
            }
        }

        dialogService.ShowInfo(
            "Не удалось открыть «Сведения о системе» Windows." + Environment.NewLine + Environment.NewLine +
            "Можно запустить вручную: Win+R → msinfo32. Дополнительно поддерживается System Informer " +
            "(winsiderss/systeminformer), если он установлен.",
            "Сведения о системе");
    }

    private static IEnumerable<string> GetSystemInformerCandidates()
    {
        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);

        yield return Path.Combine(programFiles, "System Informer", "SystemInformer.exe");
        yield return Path.Combine(programFiles, "SystemInformer", "SystemInformer.exe");
        yield return Path.Combine(programFilesX86, "System Informer", "SystemInformer.exe");
        yield return Path.Combine(programFiles, "Process Hacker", "ProcessHacker.exe");
        yield return Path.Combine(programFilesX86, "Process Hacker", "ProcessHacker.exe");
    }

    private async Task StartScanAsync()
    {
        if (isScanning)
        {
            return;
        }

        if (ScanRoots.Count == 0)
        {
            dialogService.ShowWarning(
                "Не выбрана ни одна папка для проверки. Добавьте папку игры вручную.",
                "Проверка невозможна");
            return;
        }

        scanCancellation = new CancellationTokenSource();
        var token = scanCancellation.Token;
        var roots = ScanRoots.ToList();

        UpdateGameSessionNotice();

        IsScanning = true;
        IsProgressIndeterminate = true;
        ProgressValue = 0;
        StatusText = "Проверка файлов игры...";

        Files.ClearItems();
        FilesScanned = 0;
        RiskScore = 0;
        RiskLevelText = "Проверка...";
        HasReport = false;

        var progress = new Progress<ScanProgress>(OnScanProgress);
        var findingSink = new Progress<FileFinding>(finding => Files.Items.Add(finding));

        try
        {
            var fileSummary = await fileScannerService
                .ScanAsync(roots, progress, findingSink, token)
                .ConfigureAwait(true);

            token.ThrowIfCancellationRequested();

            StatusText = "Проверка запущенных процессов...";
            ProgressValue = 52;
            await Processes.RefreshAsync().ConfigureAwait(true);

            token.ThrowIfCancellationRequested();

            StatusText = "Проверка модулей, загруженных в игру...";
            ProgressValue = 60;
            await Injections.RefreshAsync().ConfigureAwait(true);

            token.ThrowIfCancellationRequested();

            StatusText = "Анализ удалённых файлов и журнала запусков...";
            ProgressValue = 68;
            await Traces.RefreshAsync().ConfigureAwait(true);

            token.ThrowIfCancellationRequested();

            StatusText = "Проверка истории USB-накопителей...";
            ProgressValue = 74;
            await Usb.RefreshAsync().ConfigureAwait(true);

            token.ThrowIfCancellationRequested();

            StatusText = "Чтение истории браузеров...";
            ProgressValue = 82;
            await History.RefreshAsync().ConfigureAwait(true);

            token.ThrowIfCancellationRequested();

            StatusText = "Чтение закладок...";
            ProgressValue = 90;
            await Bookmarks.RefreshAsync().ConfigureAwait(true);

            BuildReport(fileSummary, roots);

            ProgressValue = 100;
            IsProgressIndeterminate = false;
            StatusText = $"Проверка завершена: просмотрено файлов {fileSummary.FilesScanned}, найдено подозрительных {Files.Items.Count}";
        }
        catch (OperationCanceledException)
        {
            StatusText = "Проверка остановлена пользователем.";
            logger.Info("Проверка остановлена пользователем.");
        }
        catch (Exception exception)
        {
            logger.Error("Ошибка во время проверки", exception);
            StatusText = "Проверка прервана из-за ошибки, подробности в журнале.";
            dialogService.ShowError(
                $"Проверка прервана: {exception.Message}{Environment.NewLine}{Environment.NewLine}Журнал: {logger.LogFilePath}",
                "Ошибка проверки");
        }
        finally
        {
            IsScanning = false;
            scanCancellation?.Dispose();
            scanCancellation = null;
        }
    }

    private void OnScanProgress(ScanProgress progress)
    {
        FilesScanned = progress.FilesScanned;
        ProgressDetails = $"{progress.Stage} · файлов: {progress.FilesScanned} · найдено: {progress.Findings}";
    }

    private void BuildReport(FileScanSummary fileSummary, IReadOnlyList<string> roots)
    {
        lastReport = new ScanReport
        {
            GeneratedAt = DateTime.Now,
            MachineName = Environment.MachineName,
            UserName = Environment.UserName,
            ApplicationVersion = typeof(MainViewModel).Assembly.GetName().Version?.ToString() ?? "1.0.0",
            ScannedRoots = roots,
            Files = fileSummary.Findings,
            Processes = Processes.Items.ToList(),
            HistoryMatches = History.Items.Where(visit => visit.IsSuspicious).ToList(),
            BookmarkMatches = Bookmarks.Items.Where(bookmark => bookmark.IsSuspicious).ToList(),
            Injections = Injections.Items.Where(item => item.IsSuspicious).ToList(),
            Traces = Traces.Items.Where(item => item.IsSuspicious).ToList(),
            UsbDevices = Usb.Items.ToList()
        };

        ReportPreview = BuildPreview(lastReport);
        ReportHashText = "Контрольная сумма появится после сохранения отчёта.";

        var criticalCount = lastReport.Files.Count(finding => finding.Severity == FindingSeverity.Critical);
        var suspiciousCount = lastReport.Files.Count(finding => finding.Severity == FindingSeverity.Suspicious);
        var processHits = lastReport.Processes.Count(finding => finding.IsSuspicious);
        var browserHits = lastReport.HistoryMatches.Count + lastReport.BookmarkMatches.Count;
        var injectionHits = lastReport.Injections.Count;
        var traceHits = lastReport.Traces.Count;

        RiskScore = Math.Clamp(
            criticalCount * 26 + suspiciousCount * 9 + processHits * 18 + browserHits * 6 + injectionHits * 22 + traceHits * 8,
            0,
            100);

        RiskLevelText = RiskScore >= 70 ? "Высокий" : RiskScore >= 35 ? "Средний" : RiskScore > 0 ? "Низкий" : "Чисто";
        LastScanText = lastReport.GeneratedAt.ToString("dd.MM.yyyy HH:mm");
        HasReport = true;

        logger.Info("Отчёт сформирован.");
    }

    private static string BuildPreview(ScanReport report)
    {
        var builder = new StringBuilder();
        var criticalCount = report.Files.Count(finding => finding.Severity == FindingSeverity.Critical);

        builder.AppendLine($"Проверка выполнена: {report.GeneratedAt:dd.MM.yyyy HH:mm}");
        builder.AppendLine($"Компьютер: {report.MachineName} · пользователь: {report.UserName}");
        builder.AppendLine($"Версия программы: {report.ApplicationVersion}");
        builder.AppendLine();
        builder.AppendLine($"Папок проверено: {report.ScannedRoots.Count}");

        foreach (var root in report.ScannedRoots)
        {
            builder.AppendLine($"  • {root}");
        }

        builder.AppendLine();
        builder.AppendLine($"Подозрительных файлов: {report.Files.Count} (критичных: {criticalCount})");
        builder.AppendLine($"Подозрительных процессов: {report.Processes.Count}");
        builder.AppendLine($"Подозрительных модулей в процессе игры: {report.Injections.Count}");
        builder.AppendLine($"Удалённых файлов и запусков, требующих внимания: {report.Traces.Count}");
        builder.AppendLine($"USB-накопителей в истории: {report.UsbDevices.Count}");
        builder.AppendLine($"Совпадений в истории браузеров: {report.HistoryMatches.Count}");
        builder.AppendLine($"Совпадений в закладках: {report.BookmarkMatches.Count}");
        builder.AppendLine();
        builder.AppendLine("Данные не покидали компьютер. Отправка отчёта возможна только вручную.");

        return builder.ToString();
    }

    private async Task SaveReportAsync(bool asHtml)
    {
        if (lastReport is null)
        {
            dialogService.ShowWarning("Отчёт ещё не сформирован. Сначала выполните проверку.", "Нет данных");
            return;
        }

        var extension = asHtml ? ".html" : ".json";
        var filter = asHtml ? "HTML-отчёт (*.html)|*.html" : "JSON-отчёт (*.json)|*.json";
        var defaultName = $"mercury-checker-{DateTime.Now:yyyy-MM-dd-HHmm}{extension}";

        var filePath = dialogService.PickSaveFile("Сохранить отчёт", filter, defaultName);
        if (filePath is null)
        {
            return;
        }

        try
        {
            var content = asHtml ? reportExportService.BuildHtml(lastReport) : reportExportService.BuildJson(lastReport);
            var hash = await reportExportService.SaveAsync(filePath, content, CancellationToken.None).ConfigureAwait(true);

            ReportHashText = $"SHA-256 отчёта: {hash}";
            StatusText = $"Отчёт сохранён: {filePath}";
            logger.Info($"Отчёт сохранён: {filePath}, SHA-256 {hash}.");

            dialogService.ShowInfo(
                $"Отчёт сохранён:{Environment.NewLine}{filePath}{Environment.NewLine}{Environment.NewLine}" +
                $"SHA-256: {hash}{Environment.NewLine}{Environment.NewLine}" +
                "Рядом создан файл с контрольной суммой (.sha256).",
                "Готово");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger.Error("Не удалось сохранить отчёт", exception);
            dialogService.ShowError($"Не удалось сохранить отчёт: {exception.Message}", "Ошибка сохранения");
        }
    }

    private void CopyReport()
    {
        if (lastReport is null)
        {
            dialogService.ShowWarning("Отчёт ещё не сформирован. Сначала выполните проверку.", "Нет данных");
            return;
        }

        shellService.CopyToClipboard(reportExportService.BuildJson(lastReport));
        StatusText = "Отчёт скопирован в буфер обмена.";
    }

    public void Dispose()
    {
        scanCancellation?.Cancel();
        scanCancellation?.Dispose();
        scanCancellation = null;
    }
}
