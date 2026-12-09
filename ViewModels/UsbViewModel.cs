using System.ComponentModel;
using System.Windows.Input;
using PcChecker.Models;
using PcChecker.Services;

namespace PcChecker.ViewModels;

public sealed class UsbViewModel : FilterableListViewModel<UsbDeviceEntry>
{
    private readonly UsbHistoryService service;
    private readonly AppLogger logger;
    private bool isBusy;
    private string statusText = "История USB ещё не читалась";

    public UsbViewModel(UsbHistoryService service, AppLogger logger)
    {
        this.service = service;
        this.logger = logger;

        RefreshCommand = new AsyncRelayCommand(RefreshAsync, () => !isBusy);
    }

    public ICommand RefreshCommand { get; }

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

    public async Task RefreshAsync()
    {
        if (isBusy)
        {
            return;
        }

        IsBusy = true;

        try
        {
            var items = await Task.Run(service.Scan).ConfigureAwait(true);

            Items.Clear();
            foreach (var item in items)
            {
                Items.Add(item);
            }

            var recent = items.Count(item => item.ConnectedAt is not null && item.ConnectedAt.Value > DateTime.Now.AddDays(-14));
            StatusText = $"USB-накопителей в истории: {items.Count} · подключались за 14 дней: {recent}";
            logger.Info($"История USB прочитана, устройств: {items.Count}.");
        }
        catch (Exception exception)
        {
            logger.Error("Не удалось прочитать историю USB", exception);
            StatusText = "Ошибка чтения истории USB";
        }
        finally
        {
            IsBusy = false;
        }
    }

    protected override bool MatchesFilter(object item)
    {
        if (item is not UsbDeviceEntry device)
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(SearchText))
        {
            return true;
        }

        var search = SearchText.Trim();

        return ContainsText(device.Name, search)
            || ContainsText(device.Serial, search)
            || ContainsText(device.Marker, search);
    }
}
