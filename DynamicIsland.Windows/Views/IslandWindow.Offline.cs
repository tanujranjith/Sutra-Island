using System.Windows;
using System.Windows.Automation;
using System.Windows.Threading;
using DynamicIsland.Windows.Models;
using Windows.Networking.Connectivity;
using Brushes = System.Windows.Media.Brushes;

namespace DynamicIsland.Windows.Views;

public partial class IslandWindow
{
    private readonly OfflineRecovery _connection = new();
    private readonly DispatcherTimer _connectionTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private bool _monitoringConnection;
    private bool _offlineSurface;
    private bool _refreshingWeather;

    private void StartConnectionMonitor()
    {
        if (_monitoringConnection) return;
        _monitoringConnection = true;
        _connectionTimer.Tick += ConnectionTick;
        NetworkInformation.NetworkStatusChanged += ConnectionChanged;
        CheckConnection();
    }

    private void StopConnectionMonitor()
    {
        if (!_monitoringConnection) return;
        _monitoringConnection = false;
        NetworkInformation.NetworkStatusChanged -= ConnectionChanged;
        _connectionTimer.Stop();
        _connectionTimer.Tick -= ConnectionTick;
    }

    private void ConnectionChanged(object sender)
    {
        if (!Dispatcher.HasShutdownStarted) Dispatcher.InvokeAsync(CheckConnection);
    }

    private void ConnectionTick(object? sender, EventArgs args)
    {
        if (_connection.SecondsLeft(Environment.TickCount64) == 0) CheckConnection();
        else if (_offlineSurface) PaintConnection();
    }

    private void OfflineRetry_Click(object sender, RoutedEventArgs e) => CheckConnection();

    private void CheckConnection()
    {
        if (!_monitoringConnection) return;
        bool online;
        try
        {
            online = NetworkInformation.GetInternetConnectionProfile()?.GetNetworkConnectivityLevel()
                == NetworkConnectivityLevel.InternetAccess;
        }
        catch (System.Runtime.InteropServices.COMException) { return; }

        var previous = _connection.Phase;
        _connection.Observe(online, Environment.TickCount64);
        if (_connection.Phase == ConnectionPhase.Online) _connectionTimer.Stop();
        else _connectionTimer.Start();
        SyncUpdateProgressCard();
        if (previous == ConnectionPhase.Offline && online && HasWeatherLocation && !_refreshingWeather)
            _ = RefreshAfterReconnectAsync();
    }

    private bool HasWeatherLocation => _viewModel.ShowWeather &&
        !string.IsNullOrWhiteSpace(_viewModel.Settings.WeatherLocation);

    private async Task RefreshAfterReconnectAsync()
    {
        _refreshingWeather = true;
        if (_offlineSurface) PaintConnection();
        try { await _viewModel.RefreshWeatherAsync(); }
        finally
        {
            _refreshingWeather = false;
            if (_monitoringConnection && _offlineSurface) PaintConnection();
        }
    }

    // Updates and connection recovery share the same media controls and joining animation.
    private void SelectRecoverySurface()
    {
        var offline = !_installingUpdate && _connection.Phase != ConnectionPhase.Online;
        if (offline != _offlineSurface)
        {
            _offlineSurface = offline;
            CollapseUpdate();
            OfflineBody.Visibility = offline ? Visibility.Visible : Visibility.Collapsed;
            UpdateBody.Visibility = offline ? Visibility.Collapsed : Visibility.Visible;
            UpdateArc.Visibility = offline ? Visibility.Collapsed : Visibility.Visible;
            UpdateRoot.DataContext = _viewModel;
            AutomationProperties.SetName(UpdateProgressCard, offline ? "Connection status" : "Sutra Island update");
            if (offline) AutomationProperties.SetHelpText(UpdateProgressCard, "");
        }
        if (offline) PaintConnection();
    }

    private void PaintConnection()
    {
        var restored = _connection.Phase == ConnectionPhase.Restored;
        var color = restored ? Brushes.Aquamarine : Brushes.Orange;
        OfflineMinimize.Foreground = OfflineStatus.Foreground = UpdateBubbleGlyph.Foreground = color;
        OfflineMinimize.Content = UpdateBubbleGlyph.Text = restored ? "\uE73E" : "\uEB55";
        UpdateBubble.ToolTip = OfflineStatus.Text = restored ? "Back online" : "You’re offline";
        AutomationProperties.SetName(UpdateBubble, OfflineStatus.Text);
        OfflineCountdown.Text = restored ? "" : $"Auto-retry in {_connection.SecondsLeft(Environment.TickCount64)}s";
        OfflineRetry.Visibility = restored ? Visibility.Collapsed : Visibility.Visible;
        var reading = HasWeatherLocation ? _viewModel.LastWeatherReading : null;
        OfflineWeatherIcon.Text = reading.HasValue ? _viewModel.WeatherGlyph : "\uE774";
        OfflineReading.Text = reading.HasValue ? $"{_viewModel.WeatherCityText}  {_viewModel.WeatherTempText}" :
            HasWeatherLocation ? _viewModel.Settings.WeatherLocation : "Internet connection";
        OfflineTimestamp.Text = _refreshingWeather && restored ? "Refreshing weather…" :
            reading.HasValue ? $"Last updated {reading.Value.LocalDateTime:g}" :
            HasWeatherLocation ? "No cached reading" : restored ? "Connected" : "Waiting for network";
    }
}
