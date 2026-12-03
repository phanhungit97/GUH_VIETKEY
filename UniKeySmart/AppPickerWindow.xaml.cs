using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using UniKeySmart.Services;

namespace UniKeySmart;

public partial class AppPickerWindow : Window
{
    private List<RunningAppInfo> _allApps = new();

    public List<string> SelectedProcessNames { get; } = new();

    public AppPickerWindow()
    {
        InitializeComponent();
        LoadApps();
    }

    private void LoadApps()
    {
        _allApps = ProcessWatcherService.GetRunningWindowedApps();
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        string query = SearchBox.Text.Trim();
        if (string.IsNullOrEmpty(query))
        {
            AppsListBox.ItemsSource = _allApps;
            return;
        }

        AppsListBox.ItemsSource = _allApps
            .Where(a => a.ProcessName.Contains(query, StringComparison.OrdinalIgnoreCase)
                     || a.WindowTitle.Contains(query, StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        ApplyFilter();
    }

    private void RefreshButton_Click(object sender, RoutedEventArgs e)
    {
        LoadApps();
    }

    private void AddButton_Click(object sender, RoutedEventArgs e)
    {
        ConfirmSelection();
    }

    private void AppsListBox_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        ConfirmSelection();
    }

    private void ConfirmSelection()
    {
        SelectedProcessNames.Clear();
        foreach (RunningAppInfo item in AppsListBox.SelectedItems)
        {
            SelectedProcessNames.Add(item.ProcessName);
        }

        if (SelectedProcessNames.Count == 0)
        {
            System.Windows.MessageBox.Show(
                "Vui lòng chọn ít nhất một ứng dụng.",
                "UniKey Smart",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        DialogResult = true;
        Close();
    }
}
