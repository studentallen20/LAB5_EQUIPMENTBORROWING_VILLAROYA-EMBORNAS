using System;
using System.Net.Http;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using EquipmentBorrowing.Desktop.ApiClient;
using EquipmentBorrowing.Desktop.ViewModels;
using EquipmentBorrowing.Desktop.Views;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace EquipmentBorrowing.Desktop;

public partial class App : Avalonia.Application
{
    public IServiceProvider? Services { get; private set; }

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override async void OnFrameworkInitializationCompleted()
    {
        // 1. Load API Base URL configuration (zero DB/SQL/EF references in Desktop)
        var configuration = new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json", optional: true, reloadOnChange: true)
            .Build();

        var apiBaseUrl = Environment.GetEnvironmentVariable("API_BASE_URL")
            ?? configuration["ApiSettings:BaseUrl"]
            ?? "http://localhost:5050";

        // 2. Configure Dependency Injection Composition Root
        var services = new ServiceCollection();

        services.AddSingleton(sp =>
        {
            var http = new HttpClient
            {
                BaseAddress = new Uri(apiBaseUrl.TrimEnd('/') + "/"),
                Timeout = TimeSpan.FromSeconds(15)
            };
            return new BorrowingApiClient(http);
        });

        // ViewModels
        services.AddTransient<EquipmentCatalogViewModel>();
        services.AddTransient<ActiveBorrowingsViewModel>();
        services.AddTransient<CheckoutViewModel>();
        services.AddTransient<BorrowingHistoryViewModel>();
        services.AddTransient<StudentManagementViewModel>();
        services.AddSingleton<MainWindowViewModel>();

        Services = services.BuildServiceProvider();

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var mainWindowViewModel = Services.GetRequiredService<MainWindowViewModel>();
            desktop.MainWindow = new MainWindow
            {
                DataContext = mainWindowViewModel
            };

            // 3. Check API connectivity asynchronously without blocking UI
            var apiClient = Services.GetRequiredService<BorrowingApiClient>();
            var health = await apiClient.CheckHealthAsync();
            if (health.Success)
            {
                mainWindowViewModel.UpdateDatabaseStatus(true, $"API Online ({apiBaseUrl})");
            }
            else if (health.IsConnectionError)
            {
                mainWindowViewModel.UpdateDatabaseStatus(false, $"API Unreachable (No HTTP Response) at {apiBaseUrl}");
            }
            else
            {
                mainWindowViewModel.UpdateDatabaseStatus(false, $"API Error ({health.StatusCode}): {health.Message}");
            }

            // Initial load of equipment catalog via HTTP
            await mainWindowViewModel.EquipmentCatalogViewModel.LoadEquipmentAsync();
        }

        base.OnFrameworkInitializationCompleted();
    }
}
