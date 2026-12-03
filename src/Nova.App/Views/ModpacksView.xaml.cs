using System.Windows;
using System.Windows.Controls;
using Nova.App.ViewModels;

namespace Nova.App.Views;

public partial class ModpacksView : UserControl
{
    public ModpacksView()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            if (DataContext is MainViewModel vm) vm.ActivateModpacks();
        };
    }

    private MainViewModel? Vm => DataContext as MainViewModel;

    private async void Loader_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton { Tag: string loader } || Vm is not { } vm) return;
        vm.ModpackLoaderFilter = loader;
        await vm.SearchModpacksAsync(append: false);
    }

    private async void Search_Click(object sender, RoutedEventArgs e)
    {
        if (Vm is { } vm) await vm.SearchModpacksAsync(append: false);
    }

    private async void Search_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != System.Windows.Input.Key.Return || Vm is not { } vm) return;
        e.Handled = true;
        await vm.SearchModpacksAsync(append: false);
    }

    private void Sort_Click(object sender, RoutedEventArgs e) => Vm?.CycleModpackSort();

    private async void Pick_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: ModpackRowVm row } && Vm is { } vm)
        {
            await vm.SelectModpackAsync(row);
            ResultsScroll.ScrollToEnd();
        }
    }

    private async void QuickInstall_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: ModpackRowVm row } && Vm is { } vm)
        {
            await vm.QuickInstallModpackAsync(row, launchAfter: true);
        }
    }

    private void Version_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: ModpackVersionVm choice } && Vm is { } vm)
            vm.PickModpackVersion(choice);
    }

    private async void InstallPlay_Click(object sender, RoutedEventArgs e)
    {
        if (Vm is { } vm) await vm.InstallModpackAsync(launchAfter: true);
    }

    private async void InstallOnly_Click(object sender, RoutedEventArgs e)
    {
        if (Vm is { } vm) await vm.InstallModpackAsync(launchAfter: false);
    }

    private void Results_ScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (e.VerticalOffset <= 0.5 || e.ExtentHeight <= 0) return;
        if (e.VerticalOffset + e.ViewportHeight < e.ExtentHeight - 600) return;
        var vm = Vm;
        if (vm is { CanLoadMoreModpacks: true }) _ = vm.LoadMoreModpacksAsync();
    }
}
