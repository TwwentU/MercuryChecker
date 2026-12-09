using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows.Data;

namespace PcChecker.ViewModels;

public abstract class FilterableListViewModel<T> : ObservableObject
{
    private string searchText = string.Empty;

    protected FilterableListViewModel()
    {
        View = CollectionViewSource.GetDefaultView(Items);
        View.Filter = MatchesFilter;
        Items.CollectionChanged += OnItemsChanged;
    }

    public ObservableCollection<T> Items { get; } = new();

    public ICollectionView View { get; }

    public string SearchText
    {
        get => searchText;
        set
        {
            if (SetProperty(ref searchText, value))
            {
                View.Refresh();
                OnPropertyChanged(nameof(CountText));
            }
        }
    }

    public string CountText => Items.Count == 0
        ? "Записей нет"
        : $"Записей: {Items.Count} · показано: {View.Cast<object>().Count()}";

    protected abstract bool MatchesFilter(object item);

    protected static bool ContainsText(string? value, string search)
        => !string.IsNullOrEmpty(value) && value.Contains(search, StringComparison.OrdinalIgnoreCase);

    public void ClearItems()
    {
        Items.Clear();
        View.Refresh();
    }

    private void OnItemsChanged(object? sender, NotifyCollectionChangedEventArgs e)
        => OnPropertyChanged(nameof(CountText));
}
