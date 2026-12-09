using System.ComponentModel;
using System.Windows.Input;
using PcChecker.Models;
using PcChecker.Services;

namespace PcChecker.ViewModels;

public sealed class TracesViewModel : FilterableListViewModel<TraceEntry>
{
    private readonly TraceScannerService scanner;
    private readonly AppLogger logger;
    private TraceEntry? selectedItem;
    private bool isBusy;
    private bool onlySuspicious = true;
    private string statusText = "Следы ещё не читались";

    public TracesViewModel(TraceScannerService scanner, AppLogger logger)
    {
        this.scanner = scanner;
        this.logger = logger;

        RefreshCommand = new AsyncRelayCommand(RefreshAsync, () => !isBusy);
    }

    public ICommand RefreshCommand { get; }

    public TraceEntry? SelectedItem
    {
        get => selectedItem;
        set => SetProperty(ref selectedItem, value);
    }

    public string StatusText
    {
        get => statusText;
        private set => SetProperty(ref statusText, value);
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
            var items = await Task.Run(scanner.Scan).ConfigureAwait(true);

            Items.Clear();
            foreach (var item in items)
            {
                Items.Add(item);
            }

            var suspicious = items.Count(item => item.IsSuspicious);
            StatusText = $"Записей: {items.Count} · требуют внимания: {suspicious}";
            logger.Info($"Чтение следов завершено, записей: {items.Count}.");
        }
        catch (Exception exception)
        {
            logger.Error("Не удалось прочитать удалённые файлы и журнал запусков", exception);
            StatusText = "Ошибка чтения следов";
        }
        finally
        {
            IsBusy = false;
        }
    }

    protected override bool MatchesFilter(object item)
    {
        if (item is not TraceEntry entry)
        {
            return false;
        }

        if (OnlySuspicious && !entry.IsSuspicious)
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(SearchText))
        {
            return true;
        }

        var search = SearchText.Trim();

        return ContainsText(entry.Target, search)
            || ContainsText(entry.FullPath, search)
            || ContainsText(entry.Kind, search)
            || ContainsText(entry.Marker, search);
    }
}
