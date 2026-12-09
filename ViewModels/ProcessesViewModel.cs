using System.ComponentModel;
using System.Windows.Input;
using PcChecker.Models;
using PcChecker.Services;

namespace PcChecker.ViewModels;

public sealed class ProcessesViewModel : FilterableListViewModel<ProcessFinding>
{
    private readonly ProcessScannerService processScannerService;
    private readonly ShellService shellService;
    private readonly AppLogger logger;
    private ProcessFinding? selectedProcess;
    private bool isBusy;
    private bool onlySuspicious;

    public ProcessesViewModel(ProcessScannerService processScannerService, ShellService shellService, AppLogger logger)
    {
        this.processScannerService = processScannerService;
        this.shellService = shellService;
        this.logger = logger;

        RefreshCommand = new AsyncRelayCommand(RefreshAsync, () => !isBusy);
        RevealCommand = new RelayCommand(
            () => shellService.RevealInExplorer(selectedProcess?.ExecutablePath),
            () => selectedProcess is not null);
    }

    public ICommand RefreshCommand { get; }

    public ICommand RevealCommand { get; }

    public ProcessFinding? SelectedProcess
    {
        get => selectedProcess;
        set => SetProperty(ref selectedProcess, value);
    }

    public bool IsBusy
    {
        get => isBusy;
        private set
        {
            if (SetProperty(ref isBusy, value))
            {
                CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    public bool OnlySuspicious
    {
        get => onlySuspicious;
        set
        {
            if (SetProperty(ref onlySuspicious, value))
            {
                View.Refresh();
                OnPropertyChanged(nameof(CountText));
            }
        }
    }

    public async Task RefreshAsync()
    {
        if (isBusy)
        {
            return;
        }

        IsBusy = true;

        try
        {
            var findings = await Task.Run(processScannerService.Scan).ConfigureAwait(true);

            Items.Clear();
            foreach (var finding in findings)
            {
                Items.Add(finding);
            }

            logger.Info($"Проверка процессов завершена, подозрительных: {findings.Count}.");
        }
        catch (Exception exception)
        {
            logger.Error("Не удалось получить список процессов", exception);
        }
        finally
        {
            IsBusy = false;
        }
    }

    protected override bool MatchesFilter(object item)
    {
        if (item is not ProcessFinding finding)
        {
            return false;
        }

        if (OnlySuspicious && !finding.IsSuspicious)
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(SearchText))
        {
            return true;
        }

        var search = SearchText.Trim();
        return ContainsText(finding.Name, search)
            || ContainsText(finding.ExecutablePath, search)
            || ContainsText(finding.Reason, search);
    }
}
