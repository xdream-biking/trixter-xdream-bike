using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using Trixter.XDream.Diagnostics.Update;
using Trixter.XDream.Diagnostics.ViewModels;

namespace Trixter.XDream.Diagnostics
{
    public partial class MainWindow : Window
    {
        private readonly DiagnosticsViewModel viewModel;

        internal MainWindow(DataAccess dataAccess, UpdateManager updateManager)
        {
            InitializeComponent();
            viewModel = new DiagnosticsViewModel(dataAccess, updateManager, Dispatcher);
            viewModel.ErrorOccurred += ShowError;
            viewModel.MessageRequested += ShowMessage;
            viewModel.UpdateAvailableRequested += ShowUpdateAvailable;
            viewModel.OpenUriRequested += OpenUri;
            DataContext = viewModel;
            Loaded += (sender, args) => viewModel.RefreshPortsCommand.Execute(null);
            // Size to the Details tab once, then keep that height so other tabs fit within it.
            ContentRendered += (sender, args) => SizeToContent = SizeToContent.Manual;
            Closed += (sender, args) => viewModel.Dispose();
        }

        private void Tabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (ReferenceEquals(e.Source, Tabs) && ReferenceEquals(Tabs.SelectedItem, DriverTab) && viewModel != null)
                viewModel.RefreshPolicyCommand.Execute(null);
        }

        private void ShowError(Exception exception)
        {
            MessageBox.Show(this, exception.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }

        private void ShowMessage(string title, string message)
        {
            MessageBox.Show(this, message, title, MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void ShowUpdateAvailable(Version version, Uri uri)
        {
            if (MessageBox.Show(this, $"An update to {version} is available.\n\nOpen the releases page in a web browser?", "Update", MessageBoxButton.YesNo, MessageBoxImage.Information) == MessageBoxResult.Yes)
                OpenUri(uri);
        }

        private void OpenUri(Uri uri)
        {
            try
            {
                Process.Start(uri.AbsoluteUri);
            }
            catch (Exception exception)
            {
                ShowError(exception);
            }
        }
    }
}
