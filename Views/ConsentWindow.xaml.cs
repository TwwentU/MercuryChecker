using System.Windows;
using PcChecker.Services;

namespace PcChecker.Views;

public partial class ConsentWindow : Window
{
    public ConsentWindow()
    {
        InitializeComponent();

        var logo = LogoLoader.TryLoad(128);
        if (logo is not null)
        {
            ConsentLogo.Source = logo;
            ConsentLogo.Visibility = Visibility.Visible;
            ConsentFallback.Visibility = Visibility.Collapsed;
        }
    }

    private void OnAcceptClick(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }
}
