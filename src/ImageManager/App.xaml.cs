using System.Windows;
using System.Windows.Media;
using ImageManager.Data;
using ImageManager.Services;
using ImageManager.ViewModels;
using ImageManager.Views;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Wpf.Ui.Appearance;

namespace ImageManager;

/// <summary>
/// Interaction logic for App.xaml.
/// Configures the DI container and application startup.
/// (Requirements: 6.3, 8.3)
/// </summary>
public partial class App : Application
{
    private readonly ServiceProvider _serviceProvider;

    public App()
    {
        var services = new ServiceCollection();
        ConfigureServices(services);
        _serviceProvider = services.BuildServiceProvider();
    }

    /// <summary>
    /// Registers all services, repositories, ViewModels, and the DbContext
    /// into the DI container.
    /// </summary>
    private static void ConfigureServices(IServiceCollection services)
    {
        // EF Core DbContext - use a factory for WPF (no request scope)
        services.AddDbContextFactory<AppDbContext>(options =>
        {
            var exeDir = AppDomain.CurrentDomain.BaseDirectory;
            var dbPath = System.IO.Path.Combine(exeDir, "imagemanager.db");

            options.UseSqlite($"Data Source={dbPath}");
        });

        // Repositories (Singleton - stateless, use IDbContextFactory for short-lived DbContext)
        // Requirements: 7.1, 7.2
        services.AddSingleton<IImageRepository, ImageRepository>();
        services.AddSingleton<ICategoryRepository, CategoryRepository>();
        services.AddSingleton<ITagRepository, TagRepository>();

        // Services
        services.AddTransient<IImageImportService>(sp =>
            new ImageImportService(sp.GetRequiredService<IImageRepository>()));
        services.AddSingleton<IThumbnailService>(sp => new ThumbnailService());
        services.AddSingleton<ISearchService>(sp =>
            new SearchService(sp.GetRequiredService<IImageRepository>(), maxCacheSize: 100));
        services.AddSingleton<IFileDialogService, FileDialogService>();

        // DialogService - registered as singleton; the Window owner is set during OnStartup
        services.AddSingleton<IDialogService>(sp =>
        {
            var mainWindow = sp.GetRequiredService<MainWindow>();
            return new DialogService(mainWindow);
        });

        // ViewModels
        services.AddTransient<SidebarViewModel>(sp =>
            new SidebarViewModel(
                sp.GetRequiredService<ICategoryRepository>(),
                sp.GetRequiredService<ITagRepository>(),
                sp.GetRequiredService<IDialogService>(),
                sp.GetRequiredService<ISearchService>()));
        services.AddTransient<ThumbnailGridViewModel>(sp =>
            new ThumbnailGridViewModel(
                sp.GetRequiredService<IThumbnailService>(),
                sp.GetRequiredService<IDialogService>(),
                sp.GetRequiredService<IImageRepository>(),
                sp.GetRequiredService<ISearchService>(),
                sp.GetRequiredService<ICategoryRepository>(),
                sp.GetRequiredService<ITagRepository>()));
        services.AddTransient<ImagePreviewViewModel>(sp =>
            new ImagePreviewViewModel(
                sp.GetRequiredService<ITagRepository>(),
                sp.GetRequiredService<IImageRepository>(),
                sp.GetRequiredService<ICategoryRepository>(),
                sp.GetRequiredService<IDialogService>(),
                sp.GetRequiredService<ISearchService>()));
        services.AddTransient<MainViewModel>();

        // Views
        services.AddSingleton<MainWindow>();
    }

    /// <summary>
    /// Application startup handler. Runs database migrations and shows the main window
    /// with its DataContext set via DI.
    /// </summary>
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Set purple accent color for the entire app
        ApplicationAccentColorManager.Apply(
            Color.FromRgb(0x7B, 0x2F, 0xBE), // #7B2FBE purple
            ApplicationTheme.Light);

        // Run database migrations on startup (Requirement 6.3)
        using (var dbContext = _serviceProvider.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContext())
        {
            dbContext.Database.Migrate();
        }

        // Initialize disk cache path for thumbnails
        var thumbnailService = _serviceProvider.GetRequiredService<IThumbnailService>();
        var appBaseDir = AppDomain.CurrentDomain.BaseDirectory;
        var thumbnailCachePath = System.IO.Path.Combine(appBaseDir, "thumbnails");
        thumbnailService.SetDiskCachePath(thumbnailCachePath);

        // Create and show the main window with DI-resolved DataContext
        var mainWindow = _serviceProvider.GetRequiredService<MainWindow>();
        mainWindow.DataContext = _serviceProvider.GetRequiredService<MainViewModel>();
        mainWindow.Show();
    }

    /// <summary>
    /// Disposes the service provider when the application exits.
    /// </summary>
    protected override void OnExit(ExitEventArgs e)
    {
        _serviceProvider.Dispose();
        base.OnExit(e);
    }
}
